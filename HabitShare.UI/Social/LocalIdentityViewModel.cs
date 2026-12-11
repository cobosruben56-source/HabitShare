using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;
using HabitShare.Core.Localization;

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
                Status = Localizer.Instance.T("IdentityNoServerPrompt");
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
            Status = Localizer.Instance.T("IdentityLoadFailed", exception.Message);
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
            Status = Localizer.Instance.T("IdentityCreated");
            IdentityCreated?.Invoke();
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("IdentityCreateFailed", exception.Message);
        }
    }

    [RelayCommand]
    private void SaveDisplayName()
    {
        if (!HasIdentity)
        {
            Status = Localizer.Instance.T("IdentityNeedsCreate");
            return;
        }

        try
        {
            var identity = _identityStore.UpdateDisplayName(DisplayName);
            ApplyIdentity(identity);
            Status = Localizer.Instance.T("DisplayNameSaved");
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("DisplayNameSaveFailed", exception.Message);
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
            Status = Localizer.Instance.T("InviteCreated");
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("InviteCreateFailed", exception.Message);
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
            Status = Localizer.Instance.T("InviteVerified");
            _ = SyncAsync();
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("InviteVerifyFailed", exception.Message);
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
            Status = Localizer.Instance.T("AcceptanceAdded", contact.DisplayName);
            _ = SyncAsync();
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("AcceptanceVerifyFailed", exception.Message);
        }
    }

    [RelayCommand]
    private void ExportBackup()
    {
        if (!HasIdentity)
        {
            Status = Localizer.Instance.T("IdentityNeedsCreate");
            return;
        }

        try
        {
            BackupExport = _identityStore.CreateEncryptedBackup(BackupPassword);
            BackupPassword = string.Empty;
            Status = Localizer.Instance.T("BackupCreated");
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("BackupCreateFailed", exception.Message);
        }
    }

    [RelayCommand]
    private void ConfirmRecoveryPhraseSaved()
    {
        RecoveryPhrase = string.Empty;
        IsRecoveryPhraseVisible = false;
        RequiresRecoveryPhraseConfirmation = false;
        IsSetupVisible = false;
        Status = Localizer.Instance.T("PhraseConfirmed");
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
            Status = Localizer.Instance.T("PhraseRestored");
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("PhraseRestoreFailed", exception.Message);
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
            Status = Localizer.Instance.T("BackupRestored");
        }
        catch (Exception exception)
        {
            Status = Localizer.Instance.T("BackupRestoreFailed", exception.Message);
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
            Status = Localizer.Instance.T("QrNotFound");
            return;
        }

        ScannedLink = link;
        HandleInvitationLink(link);
    }

    public async Task SyncAsync()
    {
        if (!HasIdentity)
        {
            Status = Localizer.Instance.T("IdentityNeedsCreate");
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
                SyncStatus = Localizer.Instance.T("InviteNeeded");
                Status = SyncStatus;
                return;
            }

            _syncService ??= new HabitSyncService(_identityStore, _invitationService);
            IsSyncing = true;
            SyncStatus = Localizer.Instance.T("Syncing");
            var report = await _syncService.SynchronizeAsync(_habitProvider?.Invoke() ?? []);
            RefreshFriendHabits();
            SyncStatus = report.Message;
            Status = report.Message;
        }
        catch (Exception exception)
        {
            SyncStatus = Localizer.Instance.T("SyncFailed", exception.Message);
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
            Status = Localizer.Instance.T("IdentityNeedsCreate");
            IsSetupVisible = true;
            return false;
        }

        if (RequiresRecoveryPhraseConfirmation)
        {
            Status = Localizer.Instance.T("RecoveryNotConfirmed");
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
                    Localizer.Instance.T("FriendMeta", completion, HabitService.GetTotalCheckIns(habit)),
                    completion,
                    Localizer.Instance.T("FriendStreak", HabitService.GetStreak(habit)),
                    habit.IsArchived ? Localizer.Instance.T("ArchivedBadge") : Localizer.Instance.T("SharedAt", friend.LastReceivedAt.ToLocalTime())));
            }
        }

        HasFriendHabits = FriendHabitItems.Count > 0;
    }

    private void HandleInvitationLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, "habitshare", StringComparison.OrdinalIgnoreCase))
        {
            Status = Localizer.Instance.T("InvalidInviteLink");
            return;
        }

        if (string.Equals(uri.Host, "invite", StringComparison.OrdinalIgnoreCase))
        {
            InvitationToAccept = link;
            Status = HasIdentity
                ? Localizer.Instance.T("InviteOpened")
                : Localizer.Instance.T("InviteSavedNoIdentity");
        }
        else if (string.Equals(uri.Host, "accept", StringComparison.OrdinalIgnoreCase))
        {
            AcceptanceToVerify = link;
            Status = HasIdentity
                ? Localizer.Instance.T("AcceptanceOpened")
                : Localizer.Instance.T("AcceptanceSavedNoIdentity");
        }
        else
        {
            Status = Localizer.Instance.T("UnsupportedLink");
        }

        IsScannerOpen = false;
    }
}
