using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using HabitShare.Core.Localization;

namespace HabitShare.Core;

/// <summary>Habits shared by one accepted friend, kept read-only on this device.</summary>
public sealed class FriendSharedHabits
{
    public string PublicKey { get; set; } = string.Empty;
    public string NostrPublicKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public long LastEventAt { get; set; }
    public DateTimeOffset LastReceivedAt { get; set; }
    public List<Habit> Habits { get; set; } = [];

    [JsonIgnore]
    public int SharedHabitCount => Habits.Count(habit => habit.DeletedAt is null);
}

public sealed record HabitSyncReport(
    bool RelayReached,
    int Published,
    int Received,
    string Message);

/// <summary>
/// Encrypted, offline-first habit synchronization over public Nostr relays.
/// Each accepted friend receives a NIP-44 encrypted snapshot signed with the
/// sender's Ed25519 identity. Relays only see opaque, signed events.
/// </summary>
public sealed class HabitSyncService
{
    public const int SyncEventKind = 31415;
    private const int MaximumSnapshotHabits = 500;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan FirstSyncWindow = TimeSpan.FromDays(30);
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(10);
    private readonly LocalIdentityStore _identityStore;
    private readonly FriendInvitationService _invitations;
    private readonly NostrRelayPool _relays;
    private readonly string _statePath;
    private readonly LocalIdentity _identity;

    public HabitSyncService(
        LocalIdentityStore identityStore,
        FriendInvitationService invitations,
        NostrRelayPool? relays = null)
    {
        _identityStore = identityStore;
        _invitations = invitations;
        _identity = identityStore.GetOrCreate();
        _relays = relays ?? new NostrRelayPool();
        _statePath = Path.Combine(identityStore.DataDirectory, $"friend-habits-{_identity.UserId}.json");
    }

    public IReadOnlyList<FriendSharedHabits> GetFriendHabits()
        => ReadState().Friends
            .OrderBy(friend => friend.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Publishes the local snapshot to every accepted friend and pulls their
    /// latest encrypted snapshots. Safe to call repeatedly: merges are
    /// idempotent and deletions travel as tombstones.
    /// </summary>
    public async Task<HabitSyncReport> SynchronizeAsync(
        IReadOnlyList<Habit> ownHabits,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownHabits);
        var contacts = _invitations.GetAcceptedContacts();
        if (contacts.Count == 0)
        {
            return new HabitSyncReport(false, 0, 0, "Add a friend with an invitation link before syncing.");
        }

        var state = ReadState();
        var failures = new List<string>();
        var published = 0;
        var publishTargets = contacts
            .Where(contact => contact.SharesHabits && !string.IsNullOrWhiteSpace(contact.NostrPublicKey))
            .ToArray();

        if (publishTargets.Length > 0)
        {
            var payload = new SharePayload
            {
                Version = 1,
                SenderPublicKey = _identity.PublicKey,
                SenderNostrPublicKey = _identity.NostrPublicKey,
                SenderDisplayName = _identity.DisplayName,
                GeneratedAt = DateTimeOffset.UtcNow,
                Habits = ownHabits.Take(MaximumSnapshotHabits).Select(ToSharedHabit).ToList()
            };
            var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
            var envelopeBytes = JsonSerializer.SerializeToUtf8Bytes(new ShareEnvelope
            {
                Payload = Convert.ToBase64String(payloadBytes),
                Signature = Convert.ToBase64String(_identityStore.SignIdentityData(payloadBytes))
            }, JsonOptions);
            var envelopeText = Encoding.UTF8.GetString(envelopeBytes);

            foreach (var contact in publishTargets)
            {
                try
                {
                    var content = Nip44V2.Encrypt(_identityStore, contact.NostrPublicKey, envelopeText);
                    // Kind 31415 is parameterized replaceable. Key the replacement by
                    // recipient so publishing to one friend does not overwrite the
                    // event waiting for another friend (d = sender would collide).
                    var nostrEvent = NostrEventCodec.CreateSigned(
                        _identityStore,
                        SyncEventKind,
                        [["p", contact.NostrPublicKey], ["d", contact.NostrPublicKey]],
                        content);
                    await _relays.PublishAsync(nostrEvent, cancellationToken).ConfigureAwait(false);
                    published++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failures.Add($"{contact.DisplayName}: {exception.Message}");
                }
            }
        }

        var since = state.LastFetchedAt > 0
            ? Math.Max(0, state.LastFetchedAt - (long)ReplayWindow.TotalSeconds)
            : DateTimeOffset.UtcNow.Subtract(FirstSyncWindow).ToUnixTimeSeconds();
        var received = 0;
        var relayReached = false;

        try
        {
            var fetch = await _relays.FetchEventsAsync(
                "p",
                _identity.NostrPublicKey,
                [SyncEventKind],
                since,
                200,
                cancellationToken).ConfigureAwait(false);
            relayReached = fetch.Relays.Any(result => result.Accepted);

            foreach (var nostrEvent in fetch.Events)
            {
                if (nostrEvent.PubKey == _identity.NostrPublicKey)
                {
                    continue;
                }

                var contact = contacts.FirstOrDefault(item => item.NostrPublicKey == nostrEvent.PubKey);
                if (contact is null)
                {
                    // Ignore data from identities the user has not accepted.
                    continue;
                }

                try
                {
                    var plaintext = Nip44V2.Decrypt(_identityStore, nostrEvent);
                    var envelope = JsonSerializer.Deserialize<ShareEnvelope>(plaintext, JsonOptions)
                        ?? throw new InvalidDataException("The friend snapshot is empty.");
                    var payloadBytes = Convert.FromBase64String(envelope.Payload);
                    var signature = Convert.FromBase64String(envelope.Signature);
                    if (!LocalIdentityStore.VerifyIdentitySignature(contact.PublicKey, payloadBytes, signature))
                    {
                        failures.Add($"{contact.DisplayName}: {Localizer.Instance.T("SyncSignatureRejected")}");
                        continue;
                    }

                    var payload = JsonSerializer.Deserialize<SharePayload>(payloadBytes, JsonOptions)
                        ?? throw new InvalidDataException("The friend snapshot payload is empty.");
                    if (payload.Version != 1
                        || payload.SenderPublicKey != contact.PublicKey
                        || payload.SenderNostrPublicKey != contact.NostrPublicKey
                        || payload.Habits.Count > MaximumSnapshotHabits
                        || payload.GeneratedAt > DateTimeOffset.UtcNow.AddMinutes(10))
                    {
                        failures.Add($"{contact.DisplayName}: {Localizer.Instance.T("SyncIdentityRejected")}");
                        continue;
                    }

                    MergeFriend(state, contact, payload, nostrEvent.CreatedAt);
                    received++;
                    if (nostrEvent.CreatedAt > state.LastFetchedAt)
                    {
                        state.LastFetchedAt = nostrEvent.CreatedAt;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failures.Add($"{contact.DisplayName}: {exception.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            failures.Add(Localizer.Instance.T("SyncRelayError", exception.Message));
        }

        SaveState(state);
        var message = BuildStatusMessage(contacts.Count, published, received, relayReached, failures);
        return new HabitSyncReport(relayReached, published, received, message);
    }

    private static void MergeFriend(
        SyncState state,
        LocalFriendContact contact,
        SharePayload payload,
        long eventCreatedAt)
    {
        var friend = state.Friends.FirstOrDefault(item => item.PublicKey == contact.PublicKey);
        if (friend is null)
        {
            friend = new FriendSharedHabits
            {
                PublicKey = contact.PublicKey,
                NostrPublicKey = contact.NostrPublicKey,
                DisplayName = contact.DisplayName
            };
            state.Friends.Add(friend);
        }

        friend.NostrPublicKey = contact.NostrPublicKey;
        friend.DisplayName = contact.DisplayName;
        friend.LastEventAt = Math.Max(friend.LastEventAt, eventCreatedAt);
        friend.LastReceivedAt = DateTimeOffset.UtcNow;
        friend.Habits = MergeHabits(friend.Habits, payload.Habits);
    }

    private static List<Habit> MergeHabits(IEnumerable<Habit> existing, IEnumerable<Habit> incoming)
    {
        var merged = new Dictionary<string, Habit>(StringComparer.Ordinal);
        foreach (var habit in existing)
        {
            if (!string.IsNullOrWhiteSpace(habit.Id))
            {
                merged[habit.Id] = CloneHabit(habit);
            }
        }

        foreach (var habit in incoming)
        {
            if (string.IsNullOrWhiteSpace(habit.Id) || habit.Name is null)
            {
                continue;
            }

            var sanitized = CloneHabit(habit);
            HabitService.EnsureDefaults(sanitized);
            if (!merged.TryGetValue(sanitized.Id, out var current))
            {
                merged[sanitized.Id] = sanitized;
                continue;
            }

            merged[sanitized.Id] = MergeHabit(current, sanitized);
        }

        return merged.Values
            .OrderBy(habit => habit.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static Habit MergeHabit(Habit current, Habit incoming)
    {
        var incomingIsNewer = incoming.UpdatedAt >= current.UpdatedAt;
        var newer = incomingIsNewer ? incoming : current;
        var older = incomingIsNewer ? current : incoming;
        var result = CloneHabit(newer);

        result.CompletedDates = new HashSet<string>(
            current.CompletedDates.Concat(incoming.CompletedDates),
            StringComparer.Ordinal);
        result.Notes = new Dictionary<string, string>(older.Notes, StringComparer.Ordinal);
        foreach (var (key, value) in newer.Notes)
        {
            result.Notes[key] = value;
        }

        // A newer non-deleted copy resurrects a habit that was hidden or deleted.
        // A tombstone only wins when it is at least as new as the live copy.
        if (newer.DeletedAt is not null)
        {
            result.DeletedAt = newer.DeletedAt;
        }
        else if (older.DeletedAt is not null && older.UpdatedAt >= newer.UpdatedAt)
        {
            result.DeletedAt = older.DeletedAt;
        }
        else
        {
            result.DeletedAt = null;
        }

        return result;
    }

    private static Habit ToSharedHabit(Habit habit)
    {
        if (habit.ShareWithFriends || habit.DeletedAt is not null)
        {
            return CloneHabit(habit);
        }

        // Keep the habit locally, but tell friends only that it is gone. The
        // name, reason, notes and check-ins are never sent. Re-sharing later
        // sends a newer full copy, which resurrects it for them.
        var hiddenAt = DateTimeOffset.UtcNow;
        return new Habit
        {
            Id = habit.Id,
            ShareWithFriends = false,
            CreatedDate = habit.CreatedDate,
            DeletedAt = hiddenAt,
            UpdatedAt = hiddenAt
        };
    }

    private static Habit CloneHabit(Habit habit)
        => new()
        {
            Id = habit.Id,
            Name = habit.Name,
            Reason = habit.Reason,
            ScheduleMask = habit.ScheduleMask,
            ReminderTime = habit.ReminderTime,
            ReminderTimes = [.. habit.ReminderTimes],
            IsArchived = habit.IsArchived,
            ShareWithFriends = habit.ShareWithFriends,
            CreatedDate = habit.CreatedDate,
            DeletedAt = habit.DeletedAt,
            UpdatedAt = habit.UpdatedAt,
            CompletedDates = new HashSet<string>(habit.CompletedDates, StringComparer.Ordinal),
            Notes = new Dictionary<string, string>(habit.Notes, StringComparer.Ordinal)
        };

    private static string BuildStatusMessage(
        int contactCount,
        int published,
        int received,
        bool relayReached,
        IReadOnlyCollection<string> failures)
    {
        var parts = new List<string>();
        if (published > 0)
        {
            parts.Add(Localizer.Instance.T("SyncShared", published, contactCount));
        }

        if (received > 0)
        {
            parts.Add(Localizer.Instance.T("SyncReceived", received));
        }

        if (parts.Count == 0)
        {
            parts.Add(Localizer.Instance.T(relayReached
                ? "SyncNoUpdates"
                : "SyncNoRelay"));
        }

        if (failures.Count > 0)
        {
            parts.Add($"({string.Join("; ", failures.Take(2))})");
        }

        var message = char.ToUpperInvariant(parts[0][0]) + parts[0][1..];
        return string.Join(" · ", new[] { message }.Concat(parts.Skip(1))) + ".";
    }

    private SyncState ReadState()
    {
        if (!File.Exists(_statePath))
        {
            return new SyncState();
        }

        try
        {
            var state = JsonSerializer.Deserialize<SyncState>(File.ReadAllText(_statePath), JsonOptions)
                ?? throw new InvalidDataException("The friend habit file is empty.");
            state.Friends ??= [];
            foreach (var friend in state.Friends)
            {
                friend.Habits ??= [];
            }

            return state;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The friend habit file is invalid.", exception);
        }
    }

    private void SaveState(SyncState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)
            ?? throw new InvalidOperationException("Could not determine the friend habit directory."));
        var temporaryPath = _statePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(temporaryPath, _statePath, overwrite: true);
    }

    private sealed class SyncState
    {
        public long LastFetchedAt { get; set; }
        public List<FriendSharedHabits> Friends { get; set; } = [];
    }

    private sealed class ShareEnvelope
    {
        public string Payload { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;
    }

    private sealed class SharePayload
    {
        public int Version { get; set; }
        public string SenderPublicKey { get; set; } = string.Empty;
        public string SenderNostrPublicKey { get; set; } = string.Empty;
        public string SenderDisplayName { get; set; } = string.Empty;
        public DateTimeOffset GeneratedAt { get; set; }
        public List<Habit> Habits { get; set; } = [];
    }
}
