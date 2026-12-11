using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;
using HabitShare.Core.Localization;

namespace HabitShare.UI.ViewModels;

/// <summary>One habit card in the list.</summary>
public sealed partial class HabitItemViewModel : ObservableObject
{
    private readonly Action<HabitItemViewModel> _onToggleToday;
    private readonly Action<HabitItemViewModel> _onOpenDetails;
    private readonly Action<HabitItemViewModel>? _onRestore;
    private readonly Action<HabitItemViewModel>? _onDelete;
    private readonly Action? _onShareSelectionChanged;

    [ObservableProperty] private bool isSelectedForShare = true;

    public HabitItemViewModel(
        Habit habit,
        Action<HabitItemViewModel> onToggleToday,
        Action<HabitItemViewModel> onOpenDetails,
        Action<HabitItemViewModel>? onRestore = null,
        Action<HabitItemViewModel>? onDelete = null,
        Action? onShareSelectionChanged = null)
    {
        Habit = habit;
        _onToggleToday = onToggleToday;
        _onOpenDetails = onOpenDetails;
        _onRestore = onRestore;
        _onDelete = onDelete;
        _onShareSelectionChanged = onShareSelectionChanged;
        Refresh();
    }

    public Habit Habit { get; }

    public string Name => Habit.Name;

    public string Reason => Habit.Reason;

    public string ScheduleLabel => HabitService.GetScheduleLabel(Habit);

    public string ReminderLabel => HabitService.GetReminderLabel(Habit);

    public bool HasReminder => HabitService.HasReminders(Habit);

    public string ReminderLine => HasReminder
        ? $"{Localizer.Instance.T(HabitService.GetReminderTimes(Habit).Count == 1 ? "ReminderSingular" : "ReminderPlural")} · {ReminderLabel}"
        : string.Empty;

    public bool IsDueToday => HabitService.IsScheduledOn(Habit, HabitService.Today);

    public bool IsCompletedToday => HabitService.IsCompletedOn(Habit, HabitService.Today);

    public int Streak => HabitService.GetStreak(Habit);

    public int BestStreak => HabitService.GetBestStreak(Habit);

    public int TotalCheckIns => HabitService.GetTotalCheckIns(Habit);

    public int CompletionRate => HabitService.GetCompletionRate(Habit);

    public string CompletionRateLabel => $"{CompletionRate}%";

    public bool IsSharedWithFriends => Habit.ShareWithFriends;

    public string ShareLabel => Localizer.Instance.T(IsSharedWithFriends
        ? "SharedWithFriends"
        : "PrivateOnDevice");

    public string ShareToggleLabel => Localizer.Instance.T(IsSharedWithFriends ? "MakePrivate" : "ShareWithFriends");

    /// <summary>Only habits scheduled for today can be marked done from the list.</summary>
    public bool CanCheckInToday => IsCompletedToday || HabitService.IsScheduledOn(Habit, HabitService.Today);

    public string StreakLabel => Streak == 1
        ? Localizer.Instance.T("StreakOneDay")
        : Localizer.Instance.T("StreakDays", Streak);

    public string MetaLabel => Localizer.Instance.T(
        HasReminder ? "MetaWithReminder" : "Meta",
        ScheduleLabel,
        ReminderLabel,
        BestStreak,
        TotalCheckIns);

    public string CheckInLabel => Localizer.Instance.T(IsCompletedToday
        ? "CheckInDoneToday"
        : IsDueToday ? "CheckInAction" : "RestDayLabel");

    public string StatusLabel => Localizer.Instance.T(IsCompletedToday
        ? "StatusDoneToday"
        : IsDueToday ? "StatusDueToday" : "RestDayLabel");

    public string StatusColor => IsCompletedToday
        ? "#34D399"
        : IsDueToday ? "#FBBF24" : "#94A3B8";

    public string CheckInBackground => IsCompletedToday
        ? "#14532D"
        : IsDueToday ? "#FBBF24" : "#334155";

    public string CheckInForeground => IsCompletedToday
        ? "#A7F3D0"
        : IsDueToday ? "#1F2937" : "#E2E8F0";

    public string WeekProgressLabel
    {
        get
        {
            var (done, target) = HabitService.GetWeekProgress(Habit);
            return Localizer.Instance.T("WeekProgress", done, target);
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Reason));
        OnPropertyChanged(nameof(ScheduleLabel));
        OnPropertyChanged(nameof(ReminderLabel));
        OnPropertyChanged(nameof(HasReminder));
        OnPropertyChanged(nameof(ReminderLine));
        OnPropertyChanged(nameof(IsDueToday));
        OnPropertyChanged(nameof(IsCompletedToday));
        OnPropertyChanged(nameof(Streak));
        OnPropertyChanged(nameof(BestStreak));
        OnPropertyChanged(nameof(TotalCheckIns));
        OnPropertyChanged(nameof(CompletionRate));
        OnPropertyChanged(nameof(CompletionRateLabel));
        OnPropertyChanged(nameof(IsSharedWithFriends));
        OnPropertyChanged(nameof(ShareLabel));
        OnPropertyChanged(nameof(ShareToggleLabel));
        OnPropertyChanged(nameof(CanCheckInToday));
        OnPropertyChanged(nameof(StreakLabel));
        OnPropertyChanged(nameof(MetaLabel));
        OnPropertyChanged(nameof(CheckInLabel));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(CheckInBackground));
        OnPropertyChanged(nameof(CheckInForeground));
        OnPropertyChanged(nameof(WeekProgressLabel));
    }

    partial void OnIsSelectedForShareChanged(bool value)
    {
        _onShareSelectionChanged?.Invoke();
    }

    [RelayCommand]
    private void ToggleToday() => _onToggleToday(this);

    [RelayCommand]
    private void OpenDetails() => _onOpenDetails(this);

    [RelayCommand]
    private void Restore() => _onRestore?.Invoke(this);

    [RelayCommand]
    private void Delete() => _onDelete?.Invoke(this);
}
