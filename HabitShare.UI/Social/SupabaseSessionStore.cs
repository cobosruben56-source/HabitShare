using System.Text.Json;

namespace HabitShare.UI.Social;

/// <summary>
/// A Supabase session persisted between runs so the PC app stays signed in and
/// can keep syncing with the same account used on the phone.
/// </summary>
public sealed record SupabaseSession(
    string AccessToken,
    string RefreshToken,
    string UserId,
    string Email,
    DateTimeOffset ExpiresAtUtc)
{
    public bool CanRefresh => !string.IsNullOrWhiteSpace(RefreshToken)
        && !string.IsNullOrWhiteSpace(UserId);
}

/// <summary>Stores the last Supabase session in the app's private data folder.</summary>
public sealed class SupabaseSessionStore
{
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HabitShare",
        "social-session.json");

    public SupabaseSession? Load()
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            var session = JsonSerializer.Deserialize<SupabaseSession>(File.ReadAllText(_filePath));
            return session?.CanRefresh == true ? session : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(SupabaseSession session)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Could not determine the session directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(session));
        File.Move(temporaryPath, _filePath, overwrite: true);

        // Keep the refresh token readable only by the current user on Linux/macOS.
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(
                    _filePath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (UnauthorizedAccessException)
            {
                // Some mounted file systems (for example /mnt/c) do not support modes.
            }
            catch (IOException)
            {
                // Best effort only; the app still works without the stricter mode.
            }
            catch (PlatformNotSupportedException)
            {
                // Android and some file systems do not expose Unix file modes to .NET.
            }
        }
    }

    public void Clear()
    {
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }
    }
}
