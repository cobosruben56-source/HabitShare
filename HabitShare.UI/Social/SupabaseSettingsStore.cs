using System.Text.Json;

namespace HabitShare.UI.Social;

public sealed record SupabaseSettings(string Url, string AnonKey)
{
    public bool IsConfigured
    {
        get
        {
            if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps
                    && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp))
                || string.IsNullOrWhiteSpace(AnonKey))
            {
                return false;
            }

            return IsPublicKey(AnonKey.Trim());
        }
    }

    private static bool IsPublicKey(string key)
    {
        if (key.StartsWith("sb_publishable_", StringComparison.Ordinal))
        {
            return true;
        }

        var parts = key.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload += new string('=', (4 - payload.Length % 4) % 4);
            using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
            return document.RootElement.TryGetProperty("role", out var role)
                && string.Equals(role.GetString(), "anon", StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed class SupabaseSettingsStore
{
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HabitShare",
        "social-settings.json");

    public SupabaseSettings Load()
    {
        var stored = LoadFromFile();
        return ApplyEnvironmentOverride(stored);
    }

    private SupabaseSettings LoadFromFile()
    {
        if (!File.Exists(_filePath))
        {
            return new SupabaseSettings(string.Empty, string.Empty);
        }

        return JsonSerializer.Deserialize<SupabaseSettings>(File.ReadAllText(_filePath))
            ?? new SupabaseSettings(string.Empty, string.Empty);
    }

    /// <summary>
    /// Desktop deployments can provide the project through environment variables
    /// instead of the settings screen. The app-specific names win over the
    /// generic ones so several Supabase tools can coexist on one machine.
    /// </summary>
    private static SupabaseSettings ApplyEnvironmentOverride(SupabaseSettings stored)
    {
        var url = FirstNonEmpty(
            Environment.GetEnvironmentVariable("HABITSHARE_SUPABASE_URL"),
            Environment.GetEnvironmentVariable("SUPABASE_URL"));
        var anonKey = FirstNonEmpty(
            Environment.GetEnvironmentVariable("HABITSHARE_SUPABASE_ANON_KEY"),
            Environment.GetEnvironmentVariable("SUPABASE_ANON_KEY"));

        return url is not null && anonKey is not null
            ? new SupabaseSettings(url, anonKey)
            : stored;
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    public void Save(SupabaseSettings settings)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Could not determine the settings directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(settings));
    }
}
