using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;
using HabitShare.UI.Social;

namespace HabitShare.UI.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private static DateOnly Today => HabitService.Today;

    private readonly IHabitStore _store;
    private readonly List<Habit> _habits;
    private Habit? _editingHabit;
    private Habit? _pendingDelete;
    private DateOnly _selectedDate = Today;
    private int _statusVersion;
    private readonly SupabaseSettingsStore _socialSettingsStore = new();
    private readonly SupabaseSessionStore _socialSessionStore = new();
    private readonly SemaphoreSlim _socialSyncGate = new(1, 1);
    private SupabaseSocialClient? _socialClient;

    public ObservableCollection<HabitItemViewModel> Habits { get; } = [];

    public ObservableCollection<HabitItemViewModel> ArchivedHabits { get; } = [];

    public ObservableCollection<WeekdayOption> WeekdayOptions { get; } = [];

    public ObservableCollection<ReminderOption> ReminderOptions { get; } = [];

    public ObservableCollection<HeatmapWeek> HeatmapWeeks { get; } = [];

    public ObservableCollection<SocialConnectionViewModel> SocialConnections { get; } = [];

    [ObservableProperty] private string todayLabel = string.Empty;
    [ObservableProperty] private string quote = string.Empty;
    [ObservableProperty] private int totalHabits;
    [ObservableProperty] private int dueToday;
    [ObservableProperty] private int checkedInToday;
    [ObservableProperty] private int bestStreak;
    [ObservableProperty] private int totalCheckIns;
    [ObservableProperty] private string weeklyLabel = string.Empty;
    [ObservableProperty] private bool hasNoHabits;
    [ObservableProperty] private bool hasArchived;
    [ObservableProperty] private bool hasNoArchived;
    [ObservableProperty] private string archivedButtonLabel = "Archived";
    [ObservableProperty] private bool hasStatus;
    [ObservableProperty] private string statusMessage = string.Empty;

    [ObservableProperty] private bool isFormOpen;
    [ObservableProperty] private bool isEditMode;
    [ObservableProperty] private string formTitle = "New habit";
    [ObservableProperty] private string formSubtitle = "What do you want to show up for?";
    [ObservableProperty] private string newHabitName = string.Empty;
    [ObservableProperty] private string newHabitReason = string.Empty;
    [ObservableProperty] private bool shareHabitWithFriends;
    [ObservableProperty] private string formScheduleSummary = "Every day";
    [ObservableProperty] private ReminderOption? selectedReminder1;
    [ObservableProperty] private ReminderOption? selectedReminder2;
    [ObservableProperty] private ReminderOption? selectedReminder3;
    [ObservableProperty] private string? formMessage;

    [ObservableProperty] private bool isShareCardOpen;
    [ObservableProperty] private string shareCardText = string.Empty;
    [ObservableProperty] private string shareStatus = string.Empty;

    [ObservableProperty] private bool isFriendsOpen;
    [ObservableProperty] private string supabaseUrl = string.Empty;
    [ObservableProperty] private string supabaseAnonKey = string.Empty;
    [ObservableProperty] private string socialEmail = string.Empty;
    [ObservableProperty] private string socialPassword = string.Empty;
    [ObservableProperty] private string socialUsername = string.Empty;
    [ObservableProperty] private string friendUsername = string.Empty;
    [ObservableProperty] private string socialStatus = string.Empty;
    [ObservableProperty] private string socialIdentityLabel = string.Empty;
    [ObservableProperty] private string lastSyncLabel = "Not synced yet";
    [ObservableProperty] private bool isSocialConfigured;
    [ObservableProperty] private bool isSocialSignedIn;

    public bool IsSocialSignedOut => !IsSocialSignedIn;

    public bool HasSocialConnections => SocialConnections.Count > 0;

    public bool HasNoSocialConnections => SocialConnections.Count == 0;

    public bool HasSocialStatus => !string.IsNullOrWhiteSpace(SocialStatus);

    [ObservableProperty] private bool isDetailOpen;
    [ObservableProperty] private HabitItemViewModel? selectedHabit;
    [ObservableProperty] private string selectedDayLabel = string.Empty;
    [ObservableProperty] private string selectedDayStatus = string.Empty;
    [ObservableProperty] private string selectedDayActionLabel = "Mark done";
    [ObservableProperty] private bool canToggleSelectedDay;
    [ObservableProperty] private string selectedDayNote = string.Empty;
    [ObservableProperty] private string? detailMessage;

    [ObservableProperty] private bool isArchiveListOpen;

    [ObservableProperty] private bool isDeleteConfirmOpen;
    [ObservableProperty] private string deleteTargetName = string.Empty;

    public MainViewModel(IHabitStore? store = null)
    {
        _store = store ?? new HabitStore();
        _habits = [.. _store.Load()];
        var socialSettings = _socialSettingsStore.Load();
        SupabaseUrl = socialSettings.Url;
        SupabaseAnonKey = socialSettings.AnonKey;
        IsSocialConfigured = socialSettings.IsConfigured;
        _ = RestoreSocialSessionAsync();
        TodayLabel = Today.ToString("dddd, MMMM d");
        Quote = HabitService.GetDailyQuote();

        BuildWeekdayOptions();
        BuildReminderOptions();
        ResetReminderSlots();

        RebuildHabits();
        Refresh();
    }

    private void BuildWeekdayOptions()
    {
        for (var index = 0; index < 7; index++)
        {
            var option = new WeekdayOption(index);
            option.PropertyChanged += (_, _) => UpdateFormScheduleSummary();
            WeekdayOptions.Add(option);
        }
    }

    private void BuildReminderOptions()
    {
        ReminderOptions.Add(new ReminderOption("No reminder", null));
        for (var hour = 6; hour <= 22; hour++)
        {
            var value = $"{hour:00}:00";
            ReminderOptions.Add(new ReminderOption(
                DateTime.Today.AddHours(hour).ToString("h:mm tt"),
                value));
        }
    }

    private void RebuildHabits()
    {
        Habits.Clear();
        foreach (var habit in _habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null))
        {
            Habits.Add(new HabitItemViewModel(
                habit,
                OnToggleToday,
                OnOpenDetails,
                onShareSelectionChanged: RefreshShareCard));
        }

        ArchivedHabits.Clear();
        foreach (var habit in _habits.Where(habit => habit.IsArchived && habit.DeletedAt is null))
        {
            ArchivedHabits.Add(new HabitItemViewModel(
                habit,
                OnToggleToday,
                OnOpenDetails,
                OnRestoreHabit,
                OnRequestDeleteHabit));
        }
    }

    private void Refresh()
    {
        foreach (var habit in Habits)
        {
            habit.Refresh();
        }

        foreach (var habit in ArchivedHabits)
        {
            habit.Refresh();
        }

        var active = _habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null).ToList();
        TotalHabits = active.Count;
        DueToday = active.Count(HabitService.IsDueToday);
        CheckedInToday = active.Count(HabitService.IsCompletedToday);
        BestStreak = active.Count == 0 ? 0 : active.Max(habit => HabitService.GetStreak(habit));
        TotalCheckIns = active.Sum(HabitService.GetTotalCheckIns);
        HasNoHabits = active.Count == 0;

        var weekDone = 0;
        var weekTarget = 0;
        foreach (var habit in active)
        {
            var (done, target) = HabitService.GetWeekProgress(habit);
            weekDone += done;
            weekTarget += target;
        }

        WeeklyLabel = weekTarget == 0
            ? "Nothing scheduled this week yet."
            : $"{weekDone} of {weekTarget} check-ins this week";

        var archivedCount = _habits.Count(habit => habit.IsArchived && habit.DeletedAt is null);
        HasArchived = archivedCount > 0;
        HasNoArchived = archivedCount == 0;
        ArchivedButtonLabel = $"Archived ({archivedCount})";

        if (SelectedHabit is not null)
        {
            if (SelectedHabit.Habit.DeletedAt is not null)
            {
                SelectedHabit = null;
                IsDetailOpen = false;
            }
            else
            {
                SelectedHabit.Refresh();
                RebuildHeatmap();
            }
        }

        RefreshShareCard();
    }

    private void RefreshShareCard()
    {
        ShareCardText = HabitService.BuildShareCard(
            Habits.Where(habit => habit.IsSelectedForShare).Select(habit => habit.Habit));
        ShareStatus = string.Empty;
    }

    private void OnToggleToday(HabitItemViewModel item)
    {
        var habit = item.Habit;
        if (HabitService.IsCompletedToday(habit))
        {
            HabitService.UndoCheckIn(habit);
            PersistAndRefresh();
            ShowStatus($"Removed today's check-in for {habit.Name}.");
            return;
        }

        HabitService.CheckIn(habit);
        PersistAndRefresh();
        var streak = HabitService.GetStreak(habit);
        ShowStatus(HabitService.IsScheduledOn(habit, Today)
            ? $"Nice work! {habit.Name} is at a {streak}-day streak."
            : $"Logged a rest-day check-in for {habit.Name}.");
    }

    private void OnOpenDetails(HabitItemViewModel item)
    {
        SelectedHabit = item;
        _selectedDate = Today;
        DetailMessage = null;
        IsDetailOpen = true;
        IsArchiveListOpen = false;
        RebuildHeatmap();
        RefreshSelectedDay();
    }

    private void SelectDay(DateOnly date)
    {
        _selectedDate = date > Today ? Today : date;
        DetailMessage = null;
        RebuildHeatmap();
        RefreshSelectedDay();
    }

    private static bool IsBeforeStart(Habit habit, DateOnly date)
        => HabitService.TryParseDate(habit.CreatedDate, out var created) && date < created;

    private void RefreshSelectedDay(bool reloadNote = true)
    {
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        var scheduled = HabitService.IsScheduledOn(habit, _selectedDate);
        var done = HabitService.IsCompletedOn(habit, _selectedDate);
        var beforeStart = IsBeforeStart(habit, _selectedDate);

        SelectedDayLabel = _selectedDate == Today
            ? $"Today · {_selectedDate:dddd, MMM d}"
            : _selectedDate.ToString("dddd, MMM d");
        SelectedDayStatus = beforeStart
            ? "Before the habit started"
            : done
                ? scheduled ? "Scheduled day · done" : "Rest day · logged"
                : scheduled ? "Scheduled day · not done" : "Rest day";
        SelectedDayActionLabel = done ? "Undo this day" : "Mark done";
        CanToggleSelectedDay = _selectedDate <= Today && !beforeStart;

        if (reloadNote)
        {
            SelectedDayNote = HabitService.GetNote(habit, _selectedDate) ?? string.Empty;
        }
    }

    private void RebuildHeatmap()
    {
        HeatmapWeeks.Clear();
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        var firstMonday = Today.AddDays(-HabitService.DayIndex(Today)).AddDays(-7 * 7);
        var created = HabitService.TryParseDate(habit.CreatedDate, out var parsedCreated)
            ? parsedCreated
            : DateOnly.MinValue;

        for (var weekIndex = 0; weekIndex < 8; weekIndex++)
        {
            var weekStart = firstMonday.AddDays(weekIndex * 7);
            var week = new HeatmapWeek(weekStart.ToString("MMM d"));

            for (var dayIndex = 0; dayIndex < 7; dayIndex++)
            {
                var date = weekStart.AddDays(dayIndex);
                var scheduled = HabitService.IsScheduledOn(habit, date);
                var done = HabitService.IsCompletedOn(habit, date);
                var future = date > Today;
                var beforeStart = date < created;

                string fill;
                string text;
                if (future)
                {
                    fill = "#0F172A";
                    text = "#475569";
                }
                else if (beforeStart)
                {
                    fill = "#111827";
                    text = "#334155";
                }
                else if (done)
                {
                    fill = scheduled ? "#34D399" : "#0F766E";
                    text = scheduled ? "#052E16" : "#CCFBF1";
                }
                else if (!scheduled)
                {
                    fill = "#1F2937";
                    text = "#64748B";
                }
                else
                {
                    fill = "#7F1D1D";
                    text = "#FECACA";
                }

                var border = "#1E293B";
                var thickness = 1.0;
                if (date == _selectedDate)
                {
                    border = "#FBBF24";
                    thickness = 2;
                }
                else if (date == Today)
                {
                    border = "#E2E8F0";
                    thickness = 1.5;
                }

                var state = future
                    ? "future"
                    : beforeStart
                        ? "before start"
                        : done ? "done" : scheduled ? "missed" : "rest day";
                week.Days.Add(new HeatmapDay(
                    date,
                    date == _selectedDate,
                    fill,
                    border,
                    thickness,
                    text,
                    $"{date:ddd, MMM d} · {state}",
                    SelectDay));
            }

            HeatmapWeeks.Add(week);
        }
    }

    private void PersistAndRefresh()
    {
        PersistHabits();
        Refresh();
    }

    private void PersistHabits()
    {
        _store.Save(_habits);
        if (_socialClient?.IsSignedIn == true)
        {
            _ = SyncSharedHabitsInBackgroundAsync();
        }
    }

    private async Task SyncSharedHabitsInBackgroundAsync()
    {
        await _socialSyncGate.WaitAsync();
        try
        {
            if (_socialClient?.IsSignedIn == true)
            {
                await _socialClient.SyncHabitsAsync(_habits.ToList());
                SaveSocialSession();
            }
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not sync habits: {exception.Message}";
        }
        finally
        {
            _socialSyncGate.Release();
        }
    }

    private void UpdateFormScheduleSummary()
    {
        var mask = 0;
        foreach (var option in WeekdayOptions.Where(option => option.IsSelected))
        {
            mask |= option.Bit;
        }

        FormScheduleSummary = mask == 0
            ? "Pick at least one day"
            : HabitService.GetScheduleLabel(mask);
    }

    private void SetScheduleMask(int mask)
    {
        foreach (var option in WeekdayOptions)
        {
            option.IsSelected = (mask & option.Bit) != 0;
        }
    }

    private void ResetForm()
    {
        NewHabitName = string.Empty;
        NewHabitReason = string.Empty;
        ShareHabitWithFriends = true;
        FormMessage = null;
        SetScheduleMask(HabitService.EveryDayMask);
        ResetReminderSlots();
    }

    private void ResetReminderSlots()
    {
        SelectedReminder1 = ReminderOptions[0];
        SelectedReminder2 = ReminderOptions[0];
        SelectedReminder3 = ReminderOptions[0];
    }

    private void SetReminderSlots(IReadOnlyList<string> values)
    {
        ResetReminderSlots();

        for (var index = 0; index < values.Count && index < HabitService.MaxReminders; index++)
        {
            var option = FindOrAddReminderOption(values[index]);
            switch (index)
            {
                case 0:
                    SelectedReminder1 = option;
                    break;
                case 1:
                    SelectedReminder2 = option;
                    break;
                default:
                    SelectedReminder3 = option;
                    break;
            }
        }
    }

    private ReminderOption FindOrAddReminderOption(string value)
    {
        var existing = ReminderOptions.FirstOrDefault(option => option.Value == value);
        if (existing is not null)
        {
            return existing;
        }

        if (HabitService.TryParseReminder(value, out _))
        {
            var custom = new ReminderOption(HabitService.FormatReminder(value), value);
            ReminderOptions.Add(custom);
            return custom;
        }

        return ReminderOptions[0];
    }

    private bool TryCollectReminders(out List<string> reminders)
    {
        var values = new[] { SelectedReminder1, SelectedReminder2, SelectedReminder3 }
            .Select(option => option?.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .ToList();

        if (values.Count != values.Distinct(StringComparer.Ordinal).Count())
        {
            FormMessage = "Choose a different time for each reminder.";
            reminders = [];
            return false;
        }

        reminders = values;
        return true;
    }

    [RelayCommand]
    private void OpenAddHabit()
    {
        _editingHabit = null;
        IsEditMode = false;
        FormTitle = "New habit";
        FormSubtitle = "What do you want to show up for?";
        ResetForm();

        IsShareCardOpen = false;
        IsDetailOpen = false;
        IsArchiveListOpen = false;
        IsFormOpen = true;
    }

    [RelayCommand]
    private void OpenEditHabit()
    {
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        _editingHabit = habit;
        IsEditMode = true;
        FormTitle = "Edit habit";
        FormSubtitle = "Adjust the plan, not the ambition.";
        NewHabitName = habit.Name;
        NewHabitReason = habit.Reason;
        ShareHabitWithFriends = habit.ShareWithFriends;
        FormMessage = null;
        SetScheduleMask(habit.ScheduleMask);
        SetReminderSlots(HabitService.GetReminderTimes(habit));

        IsDetailOpen = false;
        IsFormOpen = true;
    }

    [RelayCommand]
    private void CloseForm() => IsFormOpen = false;

    [RelayCommand]
    private void EveryDayPreset() => SetScheduleMask(HabitService.EveryDayMask);

    [RelayCommand]
    private void WeekdaysPreset() => SetScheduleMask(HabitService.WeekdaysMask);

    [RelayCommand]
    private void WeekendsPreset() => SetScheduleMask(HabitService.WeekendsMask);

    [RelayCommand]
    private void SaveHabit()
    {
        var name = NewHabitName.Trim();
        if (string.IsNullOrEmpty(name))
        {
            FormMessage = "Give your habit a name.";
            return;
        }

        var mask = 0;
        foreach (var option in WeekdayOptions.Where(option => option.IsSelected))
        {
            mask |= option.Bit;
        }

        if (mask == 0)
        {
            FormMessage = "Pick at least one day to repeat.";
            return;
        }

        if (!TryCollectReminders(out var reminders))
        {
            return;
        }

        var reason = NewHabitReason.Trim();

        if (_editingHabit is null)
        {
            var habit = new Habit
            {
                Name = name,
                Reason = reason,
                ScheduleMask = mask,
                ReminderTimes = reminders,
                ShareWithFriends = ShareHabitWithFriends,
                CreatedDate = HabitService.FormatDate(Today),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            HabitService.EnsureDefaults(habit);
            _habits.Add(habit);
            PersistHabits();

            IsFormOpen = false;
            RebuildHabits();
            Refresh();
            ShowStatus($"Added “{name}”. Small steps count!");
            return;
        }

        var edited = _editingHabit;
        edited.Name = name;
        edited.Reason = reason;
        edited.ScheduleMask = mask;
        edited.ReminderTimes = reminders;
        edited.ReminderTime = null;
        edited.ShareWithFriends = ShareHabitWithFriends;
        edited.UpdatedAt = DateTimeOffset.UtcNow;
        PersistHabits();

        _editingHabit = null;
        IsFormOpen = false;
        RebuildHabits();
        Refresh();

        var item = Habits.FirstOrDefault(habit => habit.Habit == edited);
        if (item is not null)
        {
            SelectedHabit = item;
            _selectedDate = Today;
            IsDetailOpen = true;
            RebuildHeatmap();
            RefreshSelectedDay();
        }

        ShowStatus("Habit updated.");
    }

    [RelayCommand]
    private void ToggleSelectedDay()
    {
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        if (IsBeforeStart(habit, _selectedDate))
        {
            DetailMessage = "This day is before the habit started.";
            return;
        }

        if (_selectedDate > Today)
        {
            DetailMessage = "Future days can't be checked in yet.";
            return;
        }
        var wasDone = HabitService.IsCompletedOn(habit, _selectedDate);
        if (wasDone)
        {
            HabitService.UndoCheckIn(habit, _selectedDate);
        }
        else
        {
            HabitService.CheckIn(habit, _selectedDate);
        }

        PersistHabits();
        Refresh();
        RefreshSelectedDay(reloadNote: false);
        DetailMessage = wasDone ? "Removed that check-in." : "Check-in saved.";
    }

    [RelayCommand]
    private void SaveNote()
    {
        if (SelectedHabit is null)
        {
            return;
        }

        if (IsBeforeStart(SelectedHabit.Habit, _selectedDate))
        {
            DetailMessage = "This day is before the habit started.";
            return;
        }

        if (_selectedDate > Today)
        {
            DetailMessage = "Notes are for days that already happened.";
            return;
        }

        HabitService.SetNote(SelectedHabit.Habit, _selectedDate, SelectedDayNote);
        PersistHabits();
        SelectedDayNote = HabitService.GetNote(SelectedHabit.Habit, _selectedDate) ?? string.Empty;
        DetailMessage = string.IsNullOrWhiteSpace(SelectedDayNote) ? "Note cleared." : "Note saved.";
    }

    [RelayCommand]
    private void ArchiveSelected()
    {
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        habit.IsArchived = true;
        habit.UpdatedAt = DateTimeOffset.UtcNow;
        PersistHabits();

        IsDetailOpen = false;
        SelectedHabit = null;
        RebuildHabits();
        Refresh();
        ShowStatus($"Archived {habit.Name}. You can restore it any time.");
    }

    private void OnRestoreHabit(HabitItemViewModel item)
    {
        item.Habit.IsArchived = false;
        item.Habit.UpdatedAt = DateTimeOffset.UtcNow;
        PersistHabits();
        RebuildHabits();
        Refresh();
        ShowStatus($"{item.Habit.Name} is back in your list.");
    }

    private void OnRequestDeleteHabit(HabitItemViewModel item) => RequestDelete(item.Habit);

    [RelayCommand]
    private void RequestDeleteSelected()
    {
        if (SelectedHabit is not null)
        {
            RequestDelete(SelectedHabit.Habit);
        }
    }

    private void RequestDelete(Habit habit)
    {
        _pendingDelete = habit;
        DeleteTargetName = habit.Name;
        IsDeleteConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        _pendingDelete = null;
        IsDeleteConfirmOpen = false;
    }

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_pendingDelete is null)
        {
            return;
        }

        var habit = _pendingDelete;
        var now = DateTimeOffset.UtcNow;
        habit.DeletedAt = now;
        habit.UpdatedAt = now;
        PersistHabits();

        if (SelectedHabit?.Habit == habit)
        {
            SelectedHabit = null;
            IsDetailOpen = false;
        }

        _pendingDelete = null;
        IsDeleteConfirmOpen = false;
        RebuildHabits();
        Refresh();
        ShowStatus($"Deleted “{habit.Name}”.");
    }

    [RelayCommand]
    private void OpenArchiveList() => IsArchiveListOpen = true;

    [RelayCommand]
    private void CloseArchiveList() => IsArchiveListOpen = false;

    [RelayCommand]
    private async Task OpenFriendsAsync()
    {
        IsFriendsOpen = true;
        IsFormOpen = false;
        IsShareCardOpen = false;
        IsDetailOpen = false;
        IsArchiveListOpen = false;
        if (_socialClient?.IsSignedIn == true)
        {
            try
            {
                await SyncAndRefreshFriendsAsync();
            }
            catch (Exception exception)
            {
                SocialStatus = $"Could not sync: {exception.Message}";
            }
        }
    }

    [RelayCommand]
    private void CloseFriends() => IsFriendsOpen = false;

    /// <summary>Returns the desktop shell to the Today page and closes any sheet.</summary>
    [RelayCommand]
    private void ShowToday()
    {
        IsFriendsOpen = false;
        IsFormOpen = false;
        IsDetailOpen = false;
        IsArchiveListOpen = false;
        IsShareCardOpen = false;
    }

    [RelayCommand]
    private void SaveSocialSettings()
    {
        var settings = new SupabaseSettings(SupabaseUrl.Trim(), SupabaseAnonKey.Trim());
        if (!settings.IsConfigured)
        {
            SocialStatus = "Enter a valid HTTPS Supabase project URL and its public anon key.";
            IsSocialConfigured = false;
            return;
        }

        try
        {
            _socialSettingsStore.Save(settings);
            _socialSessionStore.Clear();
            _socialClient?.Dispose();
            _socialClient = CreateSocialClient(settings);
            IsSocialConfigured = true;
            IsSocialSignedIn = false;
            SocialIdentityLabel = string.Empty;
            LastSyncLabel = "Not synced yet";
            SocialConnections.Clear();
            NotifySocialConnectionsChanged();
            SocialStatus = "Project settings saved. Create an account or sign in.";
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not save project settings: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task SignUpAsync()
    {
        if (!EnsureSocialClient())
        {
            return;
        }

        var email = SocialEmail.Trim();
        var username = SocialUsername.Trim();
        if (username.Length is < 3 or > 24
            || !username.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            SocialStatus = "Usernames must be 3-24 letters, numbers, or underscores.";
            return;
        }

        if (SocialPassword.Length < 8)
        {
            SocialStatus = "Use a password with at least 8 characters.";
            return;
        }

        try
        {
            var signedIn = await _socialClient!.SignUpAsync(email, SocialPassword, username);
            SocialPassword = string.Empty;
            if (signedIn)
            {
                SetSocialSignedIn(email);
                SaveSocialSession();
                await SyncAndRefreshFriendsAsync();
            }
            else
            {
                SocialStatus = "Account created. Confirm your email, then sign in.";
            }
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not create account: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (!EnsureSocialClient())
        {
            return;
        }

        try
        {
            await _socialClient!.SignInAsync(SocialEmail.Trim(), SocialPassword);
            SocialPassword = string.Empty;
            SetSocialSignedIn(SocialEmail.Trim());
            SaveSocialSession();
            await SyncAndRefreshFriendsAsync();
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not sign in: {exception.Message}";
        }
    }

    [RelayCommand]
    private void SignOut()
    {
        _socialClient?.SignOut();
        _socialSessionStore.Clear();
        IsSocialSignedIn = false;
        SocialIdentityLabel = string.Empty;
        LastSyncLabel = "Not synced yet";
        SocialConnections.Clear();
        NotifySocialConnectionsChanged();
        SocialStatus = "Signed out. Your local habits are unchanged.";
    }

    [RelayCommand]
    private async Task AddFriendAsync()
    {
        if (_socialClient?.IsSignedIn != true)
        {
            SocialStatus = "Sign in before adding friends.";
            return;
        }

        var username = FriendUsername.Trim();
        if (username.Length is < 3 or > 24
            || !username.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            SocialStatus = "Enter a username (3-24 letters, numbers, or underscores).";
            return;
        }

        try
        {
            await _socialClient.SendFriendRequestAsync(username);
            FriendUsername = string.Empty;
            SocialStatus = $"Friend request sent to {username}.";
            await RefreshFriendsAsync();
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not add friend: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task SyncFriendsAsync()
    {
        if (_socialClient?.IsSignedIn != true)
        {
            SocialStatus = "Sign in to sync your habits with friends.";
            return;
        }

        try
        {
            await SyncAndRefreshFriendsAsync();
            SocialStatus = "Your shared habits and friends are up to date.";
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not sync: {exception.Message}";
        }
    }

    private SupabaseSocialClient CreateSocialClient(SupabaseSettings settings)
    {
        var client = new SupabaseSocialClient(settings);
        client.SessionChanged += (_, _) => SaveSocialSession();
        return client;
    }

    private bool EnsureSocialClient()
    {
        if (_socialClient?.IsSignedIn == true)
        {
            return true;
        }

        var settings = new SupabaseSettings(SupabaseUrl.Trim(), SupabaseAnonKey.Trim());
        if (!settings.IsConfigured)
        {
            SocialStatus = "Save a valid Supabase project URL and public anon key first.";
            return false;
        }

        if (_socialClient is null || !IsSocialConfigured)
        {
            try
            {
                _socialSettingsStore.Save(settings);
                _socialClient?.Dispose();
                _socialClient = CreateSocialClient(settings);
                IsSocialConfigured = true;
            }
            catch (Exception exception)
            {
                SocialStatus = $"Could not configure Supabase: {exception.Message}";
                return false;
            }
        }

        return true;
    }

    private async Task RestoreSocialSessionAsync()
    {
        if (!IsSocialConfigured)
        {
            return;
        }

        var session = _socialSessionStore.Load();
        if (session is null)
        {
            return;
        }

        try
        {
            var settings = new SupabaseSettings(SupabaseUrl.Trim(), SupabaseAnonKey.Trim());
            _socialClient?.Dispose();
            _socialClient = CreateSocialClient(settings);

            if (!await _socialClient.RestoreSessionAsync(session))
            {
                _socialSessionStore.Clear();
                SocialStatus = "The saved session expired. Sign in again to keep syncing.";
                return;
            }

            SetSocialSignedIn(session.Email);
            SaveSocialSession();
            await SyncAndRefreshFriendsAsync();
            SocialStatus = "Signed in with your saved session. Shared habits are up to date.";
        }
        catch (Exception exception)
        {
            _socialSessionStore.Clear();
            SignOut();
            SocialStatus = $"Could not restore the saved session: {exception.Message}";
        }
    }

    private void SaveSocialSession()
    {
        if (_socialClient?.Session is { } session)
        {
            _socialSessionStore.Save(session);
        }
    }

    private void NotifySocialConnectionsChanged()
    {
        OnPropertyChanged(nameof(HasSocialConnections));
        OnPropertyChanged(nameof(HasNoSocialConnections));
    }

    private void SetSocialSignedIn(string email)
    {
        IsSocialSignedIn = true;
        SocialIdentityLabel = string.IsNullOrWhiteSpace(email)
            ? "Signed in"
            : $"Signed in as {email}";
    }

    partial void OnIsSocialSignedInChanged(bool value)
        => OnPropertyChanged(nameof(IsSocialSignedOut));

    partial void OnSocialStatusChanged(string value)
        => OnPropertyChanged(nameof(HasSocialStatus));

    private async Task SyncAndRefreshFriendsAsync()
    {
        var localChanged = false;
        await _socialSyncGate.WaitAsync();
        try
        {
            // Pull first so a fresh PC restores the habits from the phone, then
            // push the merged result. Check-in dates are additive; metadata uses
            // the newest UpdatedAt value.
            var remote = await _socialClient!.GetMyHabitsAsync();
            localChanged = MergeRemoteHabits(remote);
            if (localChanged)
            {
                _store.Save(_habits);
            }

            await _socialClient.SyncHabitsAsync(_habits.ToList());
            SaveSocialSession();
        }
        finally
        {
            _socialSyncGate.Release();
        }

        if (localChanged)
        {
            RebuildHabits();
            Refresh();
        }

        await RefreshFriendsAsync();
        LastSyncLabel = $"Synced {DateTime.Now:t}";
    }

    /// <summary>
    /// Merges the signed-in user's cloud habits into the local list. Returns
    /// true when the UI needs to be rebuilt.
    /// </summary>
    private bool MergeRemoteHabits(IReadOnlyList<SharedHabitRecord> remote)
    {
        var changed = false;

        foreach (var record in remote)
        {
            if (string.IsNullOrWhiteSpace(record.LocalId))
            {
                continue;
            }

            var local = _habits.FirstOrDefault(habit => habit.Id == record.LocalId);
            if (local is null)
            {
                var habit = new Habit
                {
                    Id = record.LocalId,
                    Name = record.Name,
                    Reason = record.Reason,
                    ScheduleMask = record.ScheduleMask,
                    CreatedDate = record.CreatedDate,
                    CompletedDates = record.CompletedDates?
                        .Where(value => HabitService.TryParseDate(value, out _))
                        .Select(value =>
                        {
                            HabitService.TryParseDate(value, out var parsed);
                            return HabitService.FormatDate(parsed);
                        })
                        .ToHashSet(StringComparer.Ordinal) ?? [],
                    ShareWithFriends = record.IsShared,
                    IsArchived = record.IsArchived,
                    DeletedAt = record.DeletedAt,
                    UpdatedAt = record.UpdatedAt
                };
                HabitService.EnsureDefaults(habit);
                _habits.Add(habit);
                changed = true;
                continue;
            }

            if (record.DeletedAt is not null && local.DeletedAt is null)
            {
                local.DeletedAt = record.DeletedAt;
                changed = true;
            }

            if (record.UpdatedAt > local.UpdatedAt)
            {
                local.Name = record.Name;
                local.Reason = record.Reason;
                local.ScheduleMask = HabitService.NormalizeMask(record.ScheduleMask);
                if (!string.IsNullOrWhiteSpace(record.CreatedDate))
                {
                    local.CreatedDate = record.CreatedDate;
                }

                local.ShareWithFriends = record.IsShared;
                local.IsArchived = record.IsArchived;
                local.UpdatedAt = record.UpdatedAt;
                changed = true;
            }

            var addedCheckIns = false;
            foreach (var value in record.CompletedDates ?? [])
            {
                if (HabitService.TryParseDate(value, out var parsed)
                    && local.CompletedDates.Add(HabitService.FormatDate(parsed)))
                {
                    addedCheckIns = true;
                }
            }

            if (addedCheckIns)
            {
                changed = true;
                if (record.UpdatedAt > local.UpdatedAt)
                {
                    local.UpdatedAt = record.UpdatedAt;
                }
            }
        }

        return changed;
    }

    private async Task RefreshFriendsAsync()
    {
        if (_socialClient?.IsSignedIn != true)
        {
            return;
        }

        var connections = await _socialClient.GetConnectionsAsync();
        var items = connections
            .Select(connection => new SocialConnectionViewModel(connection, RespondToFriendRequestAsync))
            .ToList();
        var acceptedIds = connections
            .Where(connection => connection.Status == "accepted")
            .Select(connection => connection.UserId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var sharedHabits = await _socialClient.GetSharedHabitsAsync(acceptedIds);
        foreach (var item in items.Where(item => item.IsAccepted))
        {
            foreach (var record in sharedHabits.Where(record => record.UserId == item.Connection.UserId))
            {
                item.AddHabit(new SocialHabitViewModel(record));
            }
        }

        SocialConnections.Clear();
        foreach (var item in items)
        {
            SocialConnections.Add(item);
        }

        NotifySocialConnectionsChanged();
    }

    private async Task RespondToFriendRequestAsync(SocialConnectionViewModel item, bool accept)
    {
        try
        {
            await _socialClient!.RespondToFriendRequestAsync(item.Connection.RequestId, accept);
            SocialStatus = accept
                ? $"You and {item.Username} are now friends."
                : $"Declined {item.Username}'s friend request.";
            await RefreshFriendsAsync();
        }
        catch (Exception exception)
        {
            SocialStatus = $"Could not update friend request: {exception.Message}";
        }
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        SelectedHabit = null;
    }

    [RelayCommand]
    private void OpenShareCard()
    {
        RefreshShareCard();
        IsFormOpen = false;
        IsArchiveListOpen = false;
        IsShareCardOpen = true;
    }

    [RelayCommand]
    private void CloseShareCard() => IsShareCardOpen = false;

    public void NotifyCopied() => ShareStatus = "Copied! Paste it wherever you like.";

    private async void ShowStatus(string message)
    {
        var version = ++_statusVersion;
        StatusMessage = message;
        HasStatus = true;

        await Task.Delay(4000);

        if (version != _statusVersion)
        {
            return;
        }

        HasStatus = false;
        StatusMessage = string.Empty;
    }
}
