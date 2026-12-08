using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;

namespace HabitShare.UI.Social;

public sealed partial class LocalIdentityViewModel : ObservableObject
{
    private readonly LocalIdentityStore _identityStore = new();
    private readonly Func<IReadOnlyList<Habit>>? _habitProvider;
    private FriendInvitationService? _invitationService;
    private HabitSyncService? _syncService;

    public event Action? IdentityCreated;

    public ObservableCollection<LocalFriendContact> Contacts { get; } = [];

    public ObservableCollection<FriendHabitItem> FriendHabitItems { get; } = [];

    [ObservableProperty] private bool hasIdentity;
    [ObservableProperty] private bool isSetupVisible;
    [ObservableProperty] private bool isRecoveryPhraseVisible;
    [ObservableProperty] private bool requiresRecoveryPhraseConfirmation;
    [ObservableProperty] private bool isScannerOpen;
    [ObservableProperty] private bool isSyncing;
    [ObservableProperty] private bool hasFriendHabits;
    [ObservableProperty] private string displayName = string.Empty;
    [ObservableProperty] private string userId = string.Empty;
    [ObservableProperty] private string publicKey = string.Empty;
    [ObservableProperty] private string nostrPublicKey = string.Empty;
    [ObservableProperty] private string status = string.Empty;
    [ObservableProperty] private string syncStatus = string.Empty;
    [ObservableProperty] private string recoveryPhrase = string.Empty;
    [ObservableProperty] private string recoveryPhraseInput = string.Empty;
    [ObservableProperty] private string invitationLink = string.Empty;
    [ObservableProperty] private string invitationToAccept = string.Empty;
    [ObservableProperty] private string acceptancePackage = string.Empty;
    [ObservableProperty] private string acceptanceToVerify = string.Empty;
    [ObservableProperty] private string scannedLink = string.Empty;
    [ObservableProperty] private string backupPassword = string.Empty;
    [ObservableProperty] private string backupExport = string.Empty;
    [ObservableProperty] private string backupToRestore = string.Empty;
    [ObservableProperty] private string restorePassword = string.Empty;
    [ObservableProperty] private Bitmap? invitationQr;
    [ObservableProperty] private Bitmap? acceptanceQr;

    public bool HasContacts => Contacts.Count > 0;

    public LocalIdentityViewModel(Func<IReadOnlyList<Habit>>? habitProvider = null)
    {
        _habitProvider = habitProvider;
        InvitationLaunchStore.LinkReceived += HandleInvitationLink;
        try
        {
            if (!_identityStore.HasIdentity)
            {
                HasIdentity = false;
                IsSetupVisible = true;
                Status = "Create your local identity to begin. No account server is involved.";
                if (InvitationLaunchStore.TakePending() is { } pendingBeforeSetup)
                {
                    HandleInvitationLink(pendingBeforeSetup);
                }

                return;
            }

            RefreshIdentity();
            if (InvitationLaunchStore.TakePending() is { } pendingLink)
            {
                HandleInvitationLink(pendingLink);
            }
        }
        catch (Exception exception)
        {
            Status = $"Could not load the local identity: {exception.Message}";
        }
    }

    [RelayCommand]
    private void CreateIdentity()
    {
        try
        {
            var identity = _identityStore.CreateNew(DisplayName);
            ApplyIdentity(identity);
            RecoveryPhrase = identity.RecoveryPhrase ?? string.Empty;
            IsRecoveryPhraseVisible = true;
            RequiresRecoveryPhraseConfirmation = true;
            IsSetupVisible = true;
            HasIdentity = true;
            Status = "Identity created. Write down the recovery phrase, then confirm it.";
            IdentityCreated?.Invoke();
        }
        catch (Exception exception)
        {
            Status = $"Could not create the local identity: {exception.Message}";
        }
    }

    [RelayCommand]
    private void SaveDisplayName()
    {
        if (!HasIdentity)
        {
            Status = "Create your local identity first.";
            return;
        }

        try
        {
            var identity = _identityStore.UpdateDisplayName(DisplayName);
            ApplyIdentity(identity);
            Status = "Local display name saved.";
        }
        catch (Exception exception)
        {
            Status = $"Could not save the display name: {exception.Message}";
        }
    }

    [RelayCommand]
    private void CreateInvitation()
    {
        if (!EnsureReadyForSharing())
        {
            return;
        }

        try
        {
            _invitationService = EnsureInvitationService();
            InvitationLink = _invitationService.CreateInvitationLink(DisplayName);
            InvitationQr = QrCodeImage.Create(InvitationLink);
            Status = "Signed invitation created. Share the link or QR code with your friend.";
        }
        catch (Exception exception)
        {
            Status = $"Could not create an invitation: {exception.Message}";
        }
    }

    [RelayCommand]
    private void AcceptInvitation()
    {
        if (!EnsureReadyForSharing())
        {
            return;
        }

        try
        {
            _invitationService = EnsureInvitationService();
            AcceptancePackage = _invitationService.CreateAcceptancePackage(InvitationToAccept, DisplayName);
            AcceptanceQr = QrCodeImage.Create(AcceptancePackage);
            RefreshContacts();
            Status = "Invitation verified. Send the signed acceptance back to finish pairing.";
            _ = SyncAsync();
        }
        catch (Exception exception)
        {
            Status = $"Could not accept the invitation: {exception.Message}";
        }
    }

    [RelayCommand]
    private void VerifyAcceptance()
    {
        if (!EnsureReadyForSharing())
        {
            return;
        }

        try
        {
            _invitationService = EnsureInvitationService();
            var contact = _invitationService.VerifyAcceptancePackage(AcceptanceToVerify);
            RefreshContacts();
            Status = $"Verified and added {contact.DisplayName} as a friend.";
            _ = SyncAsync();
        }
        catch (Exception exception)
        {
            Status = $"Could not verify the acceptance: {exception.Message}";
        }
    }

    [RelayCommand]
    private void ExportBackup()
    {
        if (!HasIdentity)
        {
            Status = "Create your local identity first.";
            return;
        }

        try
        {
            BackupExport = _identityStore.CreateEncryptedBackup(BackupPassword);
            BackupPassword = string.Empty;
            Status = "Encrypted backup created. Store it safely; the password cannot be recovered.";
        }
        catch (Exception exception)
        {
            Status = $"Could not export the identity backup: {exception.Message}";
        }
    }

    [RelayCommand]
    private void ConfirmRecoveryPhraseSaved()
    {
        RecoveryPhrase = string.Empty;
        IsRecoveryPhraseVisible = false;
        RequiresRecoveryPhraseConfirmation = false;
        IsSetupVisible = false;
        Status = "Recovery phrase confirmed. Keep it somewhere secure and offline.";
    }

    [RelayCommand]
    private void RestoreFromRecoveryPhrase()
    {
        try
        {
            var identity = _identityStore.RestoreFromRecoveryPhrase(RecoveryPhraseInput, DisplayName);
            RecoveryPhraseInput = string.Empty;
            RecoveryPhrase = string.Empty;
            IsRecoveryPhraseVisible = false;
            RequiresRecoveryPhraseConfirmation = false;
            IsSetupVisible = false;
            ApplyIdentity(identity);
            RefreshIdentity();
            Status = "Ed25519 identity restored from the recovery phrase.";
        }
        catch (Exception exception)
        {
            Status = $"Could not restore the identity from the recovery phrase: {exception.Message}";
        }
    }

    [RelayCommand]
    private void RestoreBackup()
    {
        try
        {
            _identityStore.RestoreEncryptedBackup(BackupToRestore, RestorePassword);
            RestorePassword = string.Empty;
            BackupToRestore = string.Empty;
            InvitationLink = string.Empty;
            InvitationQr = null;
            AcceptancePackage = string.Empty;
            AcceptanceQr = null;
            BackupExport = string.Empty;
            RecoveryPhrase = string.Empty;
            IsRecoveryPhraseVisible = false;
            RequiresRecoveryPhraseConfirmation = false;
            IsSetupVisible = false;
            RefreshIdentity();
            Status = "Identity restored. This replaces the identity on this device.";
        }
        catch (Exception exception)
        {
            Status = $"Could not restore the identity backup: {exception.Message}";
        }
    }

    [RelayCommand]
    private void OpenScanner() => IsScannerOpen = true;

    [RelayCommand]
    private void CloseScanner()
    {
        IsScannerOpen = false;
        ScannedLink = string.Empty;
    }

    [RelayCommand]
    private void UseScannedLink() => HandleScannedLink(ScannedLink);

    [RelayCommand]
    private async Task SyncNow()
    {
        await SyncAsync();
    }

    public void HandleScannedLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            Status = "No HabitShare QR code was found in that image. Try a clearer screenshot.";
            return;
        }

        ScannedLink = link;
        HandleInvitationLink(link);
    }

    public async Task SyncAsync()
    {
        if (!HasIdentity)
        {
            Status = "Create your local identity first.";
            return;
        }

        if (IsSyncing)
        {
            return;
        }

        try
        {
            _invitationService ??= EnsureInvitationService();
            if (_invitationService.GetAcceptedContacts().Count == 0)
            {
                SyncStatus = "Add a friend with an invitation link before syncing.";
                Status = SyncStatus;
                return;
            }

            _syncService ??= new HabitSyncService(_identityStore, _invitationService);
            IsSyncing = true;
            SyncStatus = "Syncing encrypted habit snapshots...";
            var report = await _syncService.SynchronizeAsync(_habitProvider?.Invoke() ?? []);
            RefreshFriendHabits();
            SyncStatus = report.Message;
            Status = report.Message;
        }
        catch (Exception exception)
        {
            SyncStatus = $"Sync failed: {exception.Message}";
            Status = SyncStatus;
        }
        finally
        {
            IsSyncing = false;
        }
    }

    private bool EnsureReadyForSharing()
    {
        if (!HasIdentity)
        {
            Status = "Create your local identity first.";
            IsSetupVisible = true;
            return false;
        }

        if (RequiresRecoveryPhraseConfirmation)
        {
            Status = "Write down and confirm the recovery phrase before sharing.";
            IsSetupVisible = true;
            return false;
        }

        return true;
    }

    private FriendInvitationService EnsureInvitationService()
        => _invitationService ??= new FriendInvitationService(_identityStore);

    private void RefreshIdentity()
    {
        if (!_identityStore.HasIdentity)
        {
            HasIdentity = false;
            IsSetupVisible = true;
            return;
        }

        var identity = _identityStore.GetOrCreate();
        ApplyIdentity(identity);
        RecoveryPhrase = identity.RecoveryPhrase ?? string.Empty;
        IsRecoveryPhraseVisible = identity.RecoveryPhrase is not null;
        RequiresRecoveryPhraseConfirmation = IsRecoveryPhraseVisible;
        IsSetupVisible = IsRecoveryPhraseVisible;
        HasIdentity = true;
        RefreshContacts();
        RefreshFriendHabits();
        if (_invitationService?.GetAcceptedContacts().Count > 0)
        {
            _ = SyncAsync();
        }
    }

    private void ApplyIdentity(LocalIdentity identity)
    {
        DisplayName = identity.DisplayName;
        UserId = identity.UserId;
        PublicKey = identity.PublicKey;
        NostrPublicKey = identity.NostrPublicKey;
        HasIdentity = true;
        _invitationService = new FriendInvitationService(_identityStore);
        _syncService = new HabitSyncService(_identityStore, _invitationService);
        RefreshContacts();
    }

    private void RefreshContacts()
    {
        Contacts.Clear();
        if (_invitationService is not null)
        {
            foreach (var contact in _invitationService.GetContacts())
            {
                Contacts.Add(contact);
            }
        }

        OnPropertyChanged(nameof(HasContacts));
    }

    private void RefreshFriendHabits()
    {
        FriendHabitItems.Clear();
        if (_syncService is null)
        {
            HasFriendHabits = false;
            return;
        }

        foreach (var friend in _syncService.GetFriendHabits())
        {
            foreach (var habit in friend.Habits.Where(habit => habit.DeletedAt is null))
            {
                var completion = HabitService.GetCompletionRate(habit);
                FriendHabitItems.Add(new FriendHabitItem(
                    friend.DisplayName,
                    habit.Name,
                    habit.Reason,
                    HabitService.GetScheduleLabel(habit),
                    $"{completion}% · {HabitService.GetTotalCheckIns(habit)} check-ins",
                    completion,
                    $"{HabitService.GetStreak(habit)}-day streak",
                    habit.IsArchived ? "Archived" : $"Shared {friend.LastReceivedAt.ToLocalTime():MMM d, HH:mm}"));
            }
        }

        HasFriendHabits = FriendHabitItems.Count > 0;
    }

    private void HandleInvitationLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, "habitshare", StringComparison.OrdinalIgnoreCase))
        {
            Status = "The opened link is not a valid HabitShare invitation.";
            return;
        }

        if (string.Equals(uri.Host, "invite", StringComparison.OrdinalIgnoreCase))
        {
            InvitationToAccept = link;
            Status = HasIdentity
                ? "Invitation link opened. Verify it before accepting."
                : "Invitation saved. Create your local identity first.";
        }
        else if (string.Equals(uri.Host, "accept", StringComparison.OrdinalIgnoreCase))
        {
            AcceptanceToVerify = link;
            Status = HasIdentity
                ? "Friend acceptance link opened. Verify it to finish pairing."
                : "Acceptance saved. Create your local identity first.";
        }
        else
        {
            Status = "The opened HabitShare link has an unsupported type.";
        }

        IsScannerOpen = false;
    }
}
