using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HabitShare.Core;

public sealed record NostrEvent(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("pubkey")] string PubKey,
    [property: JsonPropertyName("created_at")] long CreatedAt,
    [property: JsonPropertyName("kind")] int Kind,
    [property: JsonPropertyName("tags")] string[][] Tags,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("sig")] string Signature);

public static class NostrEventCodec
{
    private const int MaximumCanonicalEventBytes = 1_600_000;
    private const int MaximumTotalTagBytes = 65_536;
    private static readonly JsonSerializerOptions CanonicalJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static NostrEvent CreateSigned(
        LocalIdentityStore identityStore,
        int kind,
        string[][] tags,
        string content)
    {
        ArgumentNullException.ThrowIfNull(identityStore);
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(content);
        ValidateEventFields(kind, tags, content);

        var identity = identityStore.GetOrCreate();
        var createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var canonicalJson = SerializeCanonical(identity.NostrPublicKey, createdAt, kind, tags, content);
        if (canonicalJson.Length > MaximumCanonicalEventBytes)
        {
            throw new InvalidDataException("The serialized Nostr event exceeds the supported size.");
        }

        var id = SHA256.HashData(canonicalJson);
        var signature = identityStore.SignNostrData(canonicalJson);
        return new NostrEvent(
            Convert.ToHexString(id).ToLowerInvariant(),
            identity.NostrPublicKey,
            createdAt,
            kind,
            tags,
            content,
            Convert.ToHexString(signature).ToLowerInvariant());
    }

    public static bool Verify(NostrEvent nostrEvent)
    {
        if (nostrEvent is null)
        {
            return false;
        }

        try
        {
            ValidateEventFields(nostrEvent.Kind, nostrEvent.Tags, nostrEvent.Content);
            if (nostrEvent.CreatedAt < 0
                || !IsHexLength(nostrEvent.Id, 32)
                || !IsHexLength(nostrEvent.Signature, 64))
            {
                return false;
            }

            LocalIdentityStore.ValidateNostrPublicKey(nostrEvent.PubKey);
            var canonicalJson = SerializeCanonical(
                nostrEvent.PubKey,
                nostrEvent.CreatedAt,
                nostrEvent.Kind,
                nostrEvent.Tags,
                nostrEvent.Content);
            if (canonicalJson.Length > MaximumCanonicalEventBytes)
            {
                return false;
            }

            var expectedId = SHA256.HashData(canonicalJson);
            var suppliedId = Convert.FromHexString(nostrEvent.Id);
            var signature = Convert.FromHexString(nostrEvent.Signature);
            return CryptographicOperations.FixedTimeEquals(expectedId, suppliedId)
                && LocalIdentityStore.VerifyNostrSignature(nostrEvent.PubKey, canonicalJson, signature);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidDataException)
        {
            return false;
        }
    }

    public static byte[] Serialize(NostrEvent nostrEvent)
    {
        ArgumentNullException.ThrowIfNull(nostrEvent);
        var serialized = JsonSerializer.SerializeToUtf8Bytes(nostrEvent);
        if (serialized.Length > MaximumCanonicalEventBytes)
        {
            throw new InvalidDataException("The serialized Nostr event exceeds the supported size.");
        }

        return serialized;
    }

    private static byte[] SerializeCanonical(string pubKey, long createdAt, int kind, string[][] tags, string content)
        => JsonSerializer.SerializeToUtf8Bytes<object?[]>(
            [0, pubKey, createdAt, kind, tags, content],
            CanonicalJsonOptions);

    private static bool IsHexLength(string value, int expectedLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length != expectedLength * 2)
        {
            return false;
        }

        try
        {
            return Convert.FromHexString(value).Length == expectedLength;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void ValidateEventFields(int kind, string[][]? tags, string? content)
    {
        if (kind < 0 || tags is null || tags.Length > 1_000 || content is null
            || Encoding.UTF8.GetByteCount(content) > 1_500_000)
        {
            throw new InvalidDataException("The Nostr event fields exceed supported limits.");
        }

        var totalTagBytes = 0;
        if (tags.Any(tag => tag is null
            || tag.Length is < 1 or > 16
            || tag.Any(value => value is null || value.Length > 4_096)))
        {
            throw new InvalidDataException("The Nostr event contains an invalid tag.");
        }

        foreach (var tag in tags)
        {
            foreach (var value in tag)
            {
                totalTagBytes += Encoding.UTF8.GetByteCount(value);
                if (totalTagBytes > MaximumTotalTagBytes)
                {
                    throw new InvalidDataException("The Nostr event tags exceed the supported size.");
                }
            }
        }
    }
}
