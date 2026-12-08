using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HabitShare.Core;

/// <summary>A contact kept on this device with the keys needed for encrypted sync.</summary>
public sealed record LocalFriendContact(
    string Fingerprint,
    string PublicKey,
    string NostrPublicKey,
    string DisplayName,
    DateTimeOffset AddedAt,
    bool IsAccepted,
    bool SharesHabits)
{
    [JsonIgnore]
    public string StatusLabel => IsAccepted
        ? SharesHabits ? "Friend · habit sharing on" : "Friend"
        : "Pending confirmation";
}

/// <summary>
/// Creates and verifies signed invitation/acceptance links. One invitation link
/// carries the inviter's Ed25519 identity, Nostr transport key, display name and
/// habit-sharing choice, so a single link is enough to start sharing habits.
/// </summary>
public sealed class FriendInvitationService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(30);
    private const int MaximumPackageLength = 16_384;
    private readonly LocalIdentityStore _identityStore;
    private readonly LocalIdentity _identity;
    private readonly string _statePath;

    public FriendInvitationService(LocalIdentityStore identityStore)
    {
        _identityStore = identityStore;
        _identity = identityStore.GetOrCreate();
        _statePath = Path.Combine(identityStore.DataDirectory, $"friends-{_identity.UserId}.json");
    }

    public LocalIdentity Identity => _identity;

    public IReadOnlyList<LocalFriendContact> GetContacts()
        => ReadState().Contacts.OrderBy(contact => contact.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyList<LocalFriendContact> GetAcceptedContacts()
        => GetContacts().Where(contact => contact.IsAccepted).ToArray();

    /// <summary>
    /// Creates the single link that shares this user's profile and habits. The
    /// payload is signed with the Ed25519 identity key.
    /// </summary>
    public string CreateInvitationLink(string displayName)
    {
        var payload = new InvitationPayload
        {
            Version = 2,
            PublicKey = _identity.PublicKey,
            NostrPublicKey = _identity.NostrPublicKey,
            DisplayName = LocalIdentityStore.ValidateDisplayName(displayName),
            Token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)),
            ShareHabits = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var envelope = new InvitationEnvelope
        {
            Payload = payload,
            Signature = Convert.ToBase64String(_identityStore.SignIdentityData(Serialize(payload)))
        };
        var state = ReadState();
        state.IssuedInvitations.Add(new IssuedInvitation { Token = payload.Token, CreatedAt = payload.CreatedAt });
        SaveState(state);
        return CreateLink("invite", envelope);
    }

    /// <summary>
    /// Verifies the inviter's signed link and creates a signed acceptance. The
    /// inviter is added immediately because the invitation itself is authentic,
    /// which lets this device start pulling the inviter's habits right away.
    /// </summary>
    public string CreateAcceptancePackage(string invitationText, string displayName)
    {
        var invitation = ParseLink<InvitationEnvelope>(invitationText, "invite");
        ValidateInvitation(invitation);
        var inviterFingerprint = LocalIdentityStore.GetFingerprint(invitation.Payload.PublicKey);
        if (inviterFingerprint == _identity.UserId)
        {
            throw new InvalidDataException("You cannot accept your own invitation.");
        }

        var state = ReadState();
        if (state.AcceptedInvitationTokens.Contains(invitation.Payload.Token, StringComparer.Ordinal))
        {
            throw new InvalidDataException("This invitation has already been accepted.");
        }

        var payload = new AcceptancePayload
        {
            Version = 3,
            InviterPublicKey = invitation.Payload.PublicKey,
            InvitationToken = invitation.Payload.Token,
            AccepterPublicKey = _identity.PublicKey,
            AccepterNostrPublicKey = _identity.NostrPublicKey,
            AccepterDisplayName = LocalIdentityStore.ValidateDisplayName(displayName),
            ShareHabits = true,
            AcceptedAt = DateTimeOffset.UtcNow
        };
        var response = new AcceptanceEnvelope
        {
            Payload = payload,
            Signature = Convert.ToBase64String(_identityStore.SignIdentityData(Serialize(payload)))
        };
        AddOrUpdateContact(
            invitation.Payload.PublicKey,
            invitation.Payload.NostrPublicKey,
            invitation.Payload.DisplayName,
            invitation.Payload.ShareHabits,
            isAccepted: true,
            state: state);
        state.AcceptedInvitationTokens.Add(invitation.Payload.Token);
        SaveState(state);
        return CreateLink("accept", response);
    }

    /// <summary>Verifies the friend's signed acceptance and completes pairing.</summary>
    public LocalFriendContact VerifyAcceptancePackage(string acceptanceText)
    {
        var response = ParseLink<AcceptanceEnvelope>(acceptanceText, "accept");
        ValidateAcceptance(response);

        var token = response.Payload.InvitationToken;
        var state = ReadState();
        var issued = state.IssuedInvitations.SingleOrDefault(item => item.Token == token);
        if (issued is null || issued.Consumed)
        {
            throw new InvalidDataException("This invitation is unknown or has already been used.");
        }

        if (DateTimeOffset.UtcNow - issued.CreatedAt > InvitationLifetime
            || response.Payload.AcceptedAt < issued.CreatedAt
            || response.Payload.AcceptedAt > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new InvalidDataException("This invitation has expired or its acceptance timestamp is invalid.");
        }

        if (response.Payload.InviterPublicKey != _identity.PublicKey)
        {
            throw new InvalidDataException("The acceptance was not addressed to this identity.");
        }

        issued.Consumed = true;
        var contact = AddOrUpdateContact(
            response.Payload.AccepterPublicKey,
            response.Payload.AccepterNostrPublicKey,
            response.Payload.AccepterDisplayName,
            response.Payload.ShareHabits,
            isAccepted: true,
            state: state);
        SaveState(state);
        return contact;
    }

    private static void ValidateInvitation(InvitationEnvelope? invitation)
    {
        if (invitation?.Payload is null || string.IsNullOrWhiteSpace(invitation.Signature))
        {
            throw new InvalidDataException("The invitation package is incomplete.");
        }

        var payload = invitation.Payload;
        if (payload.Version != 2
            || string.IsNullOrWhiteSpace(payload.Token)
            || payload.Token.Length != 24
            || string.IsNullOrWhiteSpace(payload.PublicKey)
            || string.IsNullOrWhiteSpace(payload.NostrPublicKey)
            || string.IsNullOrWhiteSpace(payload.DisplayName)
            || payload.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(5)
            || DateTimeOffset.UtcNow - payload.CreatedAt > InvitationLifetime
            || !LocalIdentityStore.VerifyIdentitySignature(
                payload.PublicKey,
                Serialize(payload),
                ConvertSignature(invitation.Signature)))
        {
            throw new InvalidDataException("The invitation is invalid, expired, or has an invalid signature.");
        }

        try
        {
            _ = LocalIdentityStore.GetFingerprint(payload.PublicKey);
            LocalIdentityStore.ValidateNostrPublicKey(payload.NostrPublicKey);
            _ = LocalIdentityStore.ValidateDisplayName(payload.DisplayName);
            _ = Convert.FromBase64String(payload.Token);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or CryptographicException)
        {
            throw new InvalidDataException("The invitation contains invalid identity data.", exception);
        }
    }

    private static void ValidateAcceptance(AcceptanceEnvelope? response)
    {
        if (response?.Payload is null
            || string.IsNullOrWhiteSpace(response.Signature)
            || string.IsNullOrWhiteSpace(response.Payload.InviterPublicKey)
            || string.IsNullOrWhiteSpace(response.Payload.InvitationToken)
            || string.IsNullOrWhiteSpace(response.Payload.AccepterPublicKey)
            || string.IsNullOrWhiteSpace(response.Payload.AccepterNostrPublicKey)
            || string.IsNullOrWhiteSpace(response.Payload.AccepterDisplayName))
        {
            throw new InvalidDataException("The acceptance package is incomplete.");
        }

        var payload = response.Payload;
        if (payload.Version != 3
            || payload.InvitationToken.Length != 24
            || payload.AcceptedAt > DateTimeOffset.UtcNow.AddMinutes(5)
            || !LocalIdentityStore.VerifyIdentitySignature(
                payload.AccepterPublicKey,
                Serialize(payload),
                ConvertSignature(response.Signature)))
        {
            throw new InvalidDataException("The acceptance package is invalid or has an invalid signature.");
        }

        try
        {
            _ = LocalIdentityStore.GetFingerprint(payload.InviterPublicKey);
            _ = LocalIdentityStore.GetFingerprint(payload.AccepterPublicKey);
            LocalIdentityStore.ValidateNostrPublicKey(payload.AccepterNostrPublicKey);
            _ = LocalIdentityStore.ValidateDisplayName(payload.AccepterDisplayName);
            _ = Convert.FromBase64String(payload.InvitationToken);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or CryptographicException)
        {
            throw new InvalidDataException("The acceptance contains invalid identity data.", exception);
        }

        if (LocalIdentityStore.GetFingerprint(payload.AccepterPublicKey)
            == LocalIdentityStore.GetFingerprint(payload.InviterPublicKey))
        {
            throw new InvalidDataException("An identity cannot accept its own invitation.");
        }
    }

    private LocalFriendContact AddOrUpdateContact(
        string publicKey,
        string nostrPublicKey,
        string displayName,
        bool sharesHabits,
        bool isAccepted,
        FriendState? state = null)
    {
        state ??= ReadState();
        var fingerprint = LocalIdentityStore.GetFingerprint(publicKey);
        var existing = state.Contacts.SingleOrDefault(contact => contact.Fingerprint == fingerprint);
        var contact = new LocalFriendContact(
            fingerprint,
            publicKey,
            nostrPublicKey,
            LocalIdentityStore.ValidateDisplayName(displayName),
            existing?.AddedAt ?? DateTimeOffset.UtcNow,
            isAccepted || existing?.IsAccepted == true,
            sharesHabits);
        if (existing is not null)
        {
            state.Contacts.Remove(existing);
        }

        state.Contacts.Add(contact);
        return contact;
    }

    private FriendState ReadState()
    {
        if (!File.Exists(_statePath))
        {
            return new FriendState();
        }

        try
        {
            var state = JsonSerializer.Deserialize<FriendState>(File.ReadAllText(_statePath), JsonOptions)
                ?? throw new InvalidDataException("The local friends file is empty.");
            if (state.Contacts is null
                || state.IssuedInvitations is null
                || state.AcceptedInvitationTokens is null)
            {
                throw new InvalidDataException("The local friends file has an invalid structure.");
            }

            return state;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The local friends file is invalid.", exception);
        }
    }

    private void SaveState(FriendState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)
            ?? throw new InvalidOperationException("Could not determine the friends data directory."));
        var temporaryPath = _statePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(temporaryPath, _statePath, overwrite: true);
    }

    private static string CreateLink<T>(string host, T value)
    {
        var data = Convert.ToBase64String(Serialize(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return $"habitshare://{host}?data={data}";
    }

    private static T ParseLink<T>(string value, string expectedHost)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaximumPackageLength)
        {
            throw new InvalidDataException("The invitation package is empty or too large.");
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, "habitshare", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.Host, expectedHost, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Paste a valid HabitShare {expectedHost} link.");
        }

        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        var data = query.Select(part => part.Split('=', 2))
            .FirstOrDefault(parts => parts.Length == 2 && parts[0] == "data")?[1];
        if (string.IsNullOrWhiteSpace(data))
        {
            throw new InvalidDataException("The link does not contain a signed data package.");
        }

        try
        {
            var base64 = Uri.UnescapeDataString(data).Replace('-', '+').Replace('_', '/');
            base64 += new string('=', (4 - base64.Length % 4) % 4);
            var bytes = Convert.FromBase64String(base64);
            return JsonSerializer.Deserialize<T>(bytes, JsonOptions)
                ?? throw new InvalidDataException("The signed data package is empty.");
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The signed data package is malformed.", exception);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The signed data package is malformed.", exception);
        }
    }

    private static byte[] ConvertSignature(string signature)
    {
        try
        {
            return Convert.FromBase64String(signature);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The digital signature is malformed.", exception);
        }
    }

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);

    private sealed class InvitationPayload
    {
        public int Version { get; set; }
        public string PublicKey { get; set; } = string.Empty;
        public string NostrPublicKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public bool ShareHabits { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    private sealed class InvitationEnvelope
    {
        public InvitationPayload Payload { get; set; } = new();
        public string Signature { get; set; } = string.Empty;
    }

    private sealed class AcceptancePayload
    {
        public int Version { get; set; }
        public string InviterPublicKey { get; set; } = string.Empty;
        public string InvitationToken { get; set; } = string.Empty;
        public string AccepterPublicKey { get; set; } = string.Empty;
        public string AccepterNostrPublicKey { get; set; } = string.Empty;
        public string AccepterDisplayName { get; set; } = string.Empty;
        public bool ShareHabits { get; set; }
        public DateTimeOffset AcceptedAt { get; set; }
    }

    private sealed class AcceptanceEnvelope
    {
        public AcceptancePayload Payload { get; set; } = new();
        public string Signature { get; set; } = string.Empty;
    }

    private sealed class FriendState
    {
        public List<LocalFriendContact> Contacts { get; set; } = [];
        public List<IssuedInvitation> IssuedInvitations { get; set; } = [];
        public List<string> AcceptedInvitationTokens { get; set; } = [];
    }

    private sealed class IssuedInvitation
    {
        public string Token { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public bool Consumed { get; set; }
    }
}
