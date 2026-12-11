using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;
using HabitShare.Core.Localization;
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

    public ObservableCollection<HabitItemViewModel> Habits { get; } = [];

    public ObservableCollection<HabitItemViewModel> ArchivedHabits { get; } = [];

    public ObservableCollection<WeekdayOption> WeekdayOptions { get; } = [];

    public ObservableCollection<ReminderOption> ReminderOptions { get; } = [];

    public ObservableCollection<HeatmapWeek> HeatmapWeeks { get; } = [];

    public ObservableCollection<MonthlySuccessItem> MonthlyRates { get; } = [];

    public LocalIdentityViewModel LocalIdentity { get; }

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
    [ObservableProperty] private string archivedButtonLabel = Localizer.Instance.T("ArchivedButton", 0);
    [ObservableProperty] private bool hasStatus;
    [ObservableProperty] private string statusMessage = string.Empty;

    [ObservableProperty] private bool isFormOpen;
    [ObservableProperty] private bool isEditMode;
    [ObservableProperty] private string formTitle = Localizer.Instance.T("NewHabitTitle");
    [ObservableProperty] private string formSubtitle = Localizer.Instance.T("NewHabitPrompt");
    [ObservableProperty] private string newHabitName = string.Empty;
    [ObservableProperty] private string newHabitReason = string.Empty;
    [ObservableProperty] private bool newHabitShared = true;
    [ObservableProperty] private string formScheduleSummary = Localizer.Instance.T("EveryDay");
    [ObservableProperty] private ReminderOption? selectedReminder1;
    [ObservableProperty] private ReminderOption? selectedReminder2;
    [ObservableProperty] private ReminderOption? selectedReminder3;
    [ObservableProperty] private string? formMessage;

    [ObservableProperty] private bool isShareCardOpen;
    [ObservableProperty] private string shareCardText = string.Empty;
    [ObservableProperty] private string shareStatus = string.Empty;

    [ObservableProperty] private bool isFriendsOpen;

    [ObservableProperty] private bool isDetailOpen;
    [ObservableProperty] private HabitItemViewModel? selectedHabit;
    [ObservableProperty] private string selectedDayLabel = string.Empty;
    [ObservableProperty] private string selectedDayStatus = string.Empty;
    [ObservableProperty] private string selectedDayActionLabel = Localizer.Instance.T("MarkDone");
    [ObservableProperty] private bool canToggleSelectedDay;
    [ObservableProperty] private bool canCheckSelectedDay;
    [ObservableProperty] private bool hasMonthlyRates;
    [ObservableProperty] private bool hasNoMonthlyRates = true;
    [ObservableProperty] private string selectedDayNote = string.Empty;
    [ObservableProperty] private string? detailMessage;

    [ObservableProperty] private bool isArchiveListOpen;

    [ObservableProperty] private bool isDeleteConfirmOpen;
    [ObservableProperty] private string deleteTargetName = string.Empty;

    public bool IsEnglish => !Localizer.Instance.IsSpanish;

    public bool IsSpanish => Localizer.Instance.IsSpanish;

    public string EnglishBackground => IsEnglish ? "#FBBF24" : "#1E293B";

    public string EnglishForeground => IsEnglish ? "#1F2937" : "#E2E8F0";

    public string SpanishBackground => IsSpanish ? "#FBBF24" : "#1E293B";

    public string SpanishForeground => IsSpanish ? "#1F2937" : "#E2E8F0";

    [RelayCommand]
    private void SetLanguage(string? code)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            Localizer.Instance.SetLanguage(code);
        }
    }

    public MainViewModel(IHabitStore? store = null)
    {
        _store = store ?? new HabitStore();
        _habits = [.. _store.Load()];
        LocalIdentity = new LocalIdentityViewModel(() => _habits);
        InvitationLaunchStore.LinkReceived += OnInvitationLinkReceived;
        if (!string.IsNullOrWhiteSpace(LocalIdentity.InvitationToAccept)
            || !string.IsNullOrWhiteSpace(LocalIdentity.AcceptanceToVerify))
        {
            OpenFriends();
        }

        TodayLabel = Today.ToString(Localizer.Instance.LongDatePattern, Localizer.Instance.Culture);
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
        ReminderOptions.Add(new ReminderOption(Localizer.Instance.T("NoReminder"), null));
        for (var hour = 6; hour <= 22; hour++)
        {
            var value = $"{hour:00}:00";
            ReminderOptions.Add(new ReminderOption(
                DateTime.Today.AddHours(hour).ToString("t", Localizer.Instance.Culture),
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
            ? Localizer.Instance.T("NothingScheduledWeek")
            : Localizer.Instance.T("WeekCheckIns", weekDone, weekTarget);

        var archivedCount = _habits.Count(habit => habit.IsArchived && habit.DeletedAt is null);
        HasArchived = archivedCount > 0;
        HasNoArchived = archivedCount == 0;
        ArchivedButtonLabel = Localizer.Instance.T("ArchivedButton", archivedCount);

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
                RebuildMonthlyRates();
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
            ShowStatus(Localizer.Instance.T("StatusRemovedToday", habit.Name));
            return;
        }

        if (!HabitService.IsScheduledOn(habit, Today))
        {
            ShowStatus(Localizer.Instance.T("StatusNotScheduledToday", habit.Name));
            return;
        }

        HabitService.CheckIn(habit);
        PersistAndRefresh();
        var streak = HabitService.GetStreak(habit);
        ShowStatus(Localizer.Instance.T("StatusNiceWork", habit.Name, streak));
    }

    private void OnOpenDetails(HabitItemViewModel item)
    {
        SelectedHabit = item;
        _selectedDate = Today;
        DetailMessage = null;
        IsDetailOpen = true;
        IsArchiveListOpen = false;
        RebuildHeatmap();
        RebuildMonthlyRates();
        RefreshSelectedDay();
    }

    private void SelectDay(DateOnly date)
    {
        _selectedDate = date > Today ? Today : date;
        DetailMessage = null;
        RebuildHeatmap();
        RebuildMonthlyRates();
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
            ? Localizer.Instance.T("TodayDot", _selectedDate.ToString(Localizer.Instance.LongShortDatePattern, Localizer.Instance.Culture))
            : _selectedDate.ToString(Localizer.Instance.LongShortDatePattern, Localizer.Instance.Culture);
        SelectedDayStatus = Localizer.Instance.T(beforeStart
            ? "BeforeStart"
            : done
                ? scheduled ? "ScheduledDone" : "RestLogged"
                : scheduled ? "ScheduledNotDone" : "RestNotScheduled");
        SelectedDayActionLabel = Localizer.Instance.T(done ? "UndoDay" : "MarkDone");
        CanToggleSelectedDay = _selectedDate <= Today && !beforeStart;
        CanCheckSelectedDay = CanToggleSelectedDay && (scheduled || done);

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
            var week = new HeatmapWeek(weekStart.ToString(Localizer.Instance.MonthDayPattern, Localizer.Instance.Culture));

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

                var state = Localizer.Instance.T(future
                    ? "StateFuture"
                    : beforeStart
                        ? "StateBeforeStart"
                        : done ? "StateDone" : scheduled ? "StateMissed" : "StateRest");
                week.Days.Add(new HeatmapDay(
                    date,
                    date == _selectedDate,
                    fill,
                    border,
                    thickness,
                    text,
                    $"{Localizer.Instance.WeekdayDate(date)} · {state}",
                    SelectDay));
            }

            HeatmapWeeks.Add(week);
        }
    }

    private void RebuildMonthlyRates()
    {
        MonthlyRates.Clear();
        if (SelectedHabit is null)
        {
            HasMonthlyRates = false;
            HasNoMonthlyRates = true;
            return;
        }

        var currentMonth = new DateOnly(Today.Year, Today.Month, 1);
        foreach (var month in HabitService.GetMonthlySuccessRates(SelectedHabit.Habit))
        {
            MonthlyRates.Add(new MonthlySuccessItem(month, month.MonthStart == currentMonth));
        }

        HasMonthlyRates = MonthlyRates.Count > 0;
        HasNoMonthlyRates = !HasMonthlyRates;
    }

    private void PersistAndRefresh()
    {
        PersistHabits();
        Refresh();
    }

    private void PersistHabits()
    {
        _store.Save(_habits);
    }

    private void UpdateFormScheduleSummary()
    {
        var mask = 0;
        foreach (var option in WeekdayOptions.Where(option => option.IsSelected))
        {
            mask |= option.Bit;
        }

        FormScheduleSummary = mask == 0
            ? Localizer.Instance.T("PickDay")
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
        NewHabitShared = true;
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
            FormMessage = Localizer.Instance.T("ReminderUnique");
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
        FormTitle = Localizer.Instance.T("NewHabitTitle");
        FormSubtitle = Localizer.Instance.T("NewHabitPrompt");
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
        FormTitle = Localizer.Instance.T("EditHabitTitle");
        FormSubtitle = Localizer.Instance.T("EditHabitPrompt");
        NewHabitName = habit.Name;
        NewHabitReason = habit.Reason;
        NewHabitShared = habit.ShareWithFriends;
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
            FormMessage = Localizer.Instance.T("StatusHabitName");
            return;
        }

        var mask = 0;
        foreach (var option in WeekdayOptions.Where(option => option.IsSelected))
        {
            mask |= option.Bit;
        }

        if (mask == 0)
        {
            FormMessage = Localizer.Instance.T("StatusPickDay");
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
                ShareWithFriends = NewHabitShared,
                CreatedDate = HabitService.FormatDate(Today),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            HabitService.EnsureDefaults(habit);
            _habits.Add(habit);
            PersistHabits();

            IsFormOpen = false;
            RebuildHabits();
            Refresh();
            ShowStatus(Localizer.Instance.T("StatusAdded", name));
            return;
        }

        var edited = _editingHabit;
        edited.Name = name;
        edited.Reason = reason;
        edited.ScheduleMask = mask;
        edited.ReminderTimes = reminders;
        edited.ReminderTime = null;
        edited.ShareWithFriends = NewHabitShared;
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
            RebuildMonthlyRates();
            RefreshSelectedDay();
        }

        ShowStatus(Localizer.Instance.T("StatusUpdated"));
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
            DetailMessage = Localizer.Instance.T("StatusBeforeStart");
            return;
        }

        if (_selectedDate > Today)
        {
            DetailMessage = Localizer.Instance.T("StatusFuture");
            return;
        }
        var wasDone = HabitService.IsCompletedOn(habit, _selectedDate);
        if (!wasDone && !HabitService.IsScheduledOn(habit, _selectedDate))
        {
            DetailMessage = Localizer.Instance.T("StatusNotScheduledDay");
            return;
        }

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
        DetailMessage = Localizer.Instance.T(wasDone ? "StatusCheckInRemoved" : "StatusCheckInSaved");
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
            DetailMessage = Localizer.Instance.T("StatusBeforeStart");
            return;
        }

        if (_selectedDate > Today)
        {
            DetailMessage = Localizer.Instance.T("StatusNotesPast");
            return;
        }

        HabitService.SetNote(SelectedHabit.Habit, _selectedDate, SelectedDayNote);
        PersistHabits();
        SelectedDayNote = HabitService.GetNote(SelectedHabit.Habit, _selectedDate) ?? string.Empty;
        DetailMessage = Localizer.Instance.T(string.IsNullOrWhiteSpace(SelectedDayNote) ? "StatusNoteCleared" : "StatusNoteSaved");
    }

    [RelayCommand]
    private void ToggleSelectedHabitSharing()
    {
        if (SelectedHabit is null)
        {
            return;
        }

        var habit = SelectedHabit.Habit;
        habit.ShareWithFriends = !habit.ShareWithFriends;
        habit.UpdatedAt = DateTimeOffset.UtcNow;
        PersistHabits();
        SelectedHabit.Refresh();
        DetailMessage = Localizer.Instance.T(habit.ShareWithFriends
            ? "StatusSharedAgain"
            : "StatusPrivateNow");
        ShowStatus(Localizer.Instance.T(habit.ShareWithFriends
            ? "StatusSharedHabit"
            : "StatusPrivateHabit", habit.Name));
        if (LocalIdentity.HasIdentity)
        {
            _ = LocalIdentity.SyncAsync();
        }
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
        ShowStatus(Localizer.Instance.T("StatusArchived", habit.Name));
    }

    private void OnRestoreHabit(HabitItemViewModel item)
    {
        item.Habit.IsArchived = false;
        item.Habit.UpdatedAt = DateTimeOffset.UtcNow;
        PersistHabits();
        RebuildHabits();
        Refresh();
        ShowStatus(Localizer.Instance.T("StatusRestored", item.Habit.Name));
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
        ShowStatus(Localizer.Instance.T("StatusDeleted", habit.Name));
    }

    [RelayCommand]
    private void OpenArchiveList() => IsArchiveListOpen = true;

    [RelayCommand]
    private void CloseArchiveList() => IsArchiveListOpen = false;

    [RelayCommand]
    private void OpenFriends()
    {
        IsFriendsOpen = true;
        IsFormOpen = false;
        IsShareCardOpen = false;
        IsDetailOpen = false;
        IsArchiveListOpen = false;
        if (LocalIdentity.HasIdentity)
        {
            _ = LocalIdentity.SyncAsync();
        }
    }

    private void OnInvitationLinkReceived(string _) => OpenFriends();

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

    public void NotifyCopied() => ShareStatus = Localizer.Instance.T("StatusCopied");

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
