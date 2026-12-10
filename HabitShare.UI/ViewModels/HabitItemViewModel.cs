using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core;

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
        ? $"{(HabitService.GetReminderTimes(Habit).Count == 1 ? "Reminder" : "Reminders")} · {ReminderLabel}"
        : string.Empty;

    public bool IsDueToday => HabitService.IsScheduledOn(Habit, HabitService.Today);

    public bool IsCompletedToday => HabitService.IsCompletedOn(Habit, HabitService.Today);

    public int Streak => HabitService.GetStreak(Habit);

    public int BestStreak => HabitService.GetBestStreak(Habit);

    public int TotalCheckIns => HabitService.GetTotalCheckIns(Habit);

    public int CompletionRate => HabitService.GetCompletionRate(Habit);

    public string CompletionRateLabel => $"{CompletionRate}%";

    public bool IsSharedWithFriends => Habit.ShareWithFriends;

    public string ShareLabel => IsSharedWithFriends
        ? "Shared with accepted friends"
        : "Private — kept only on this device";

    public string ShareToggleLabel => IsSharedWithFriends ? "Make private" : "Share with friends";

    /// <summary>Only habits scheduled for today can be marked done from the list.</summary>
    public bool CanCheckInToday => IsCompletedToday || HabitService.IsScheduledOn(Habit, HabitService.Today);

    public string StreakLabel => Streak == 1 ? "1 day" : $"{Streak} days";

    public string MetaLabel => HasReminder
        ? $"{ScheduleLabel} · {ReminderLabel} · best {BestStreak} · {TotalCheckIns} check-ins"
        : $"{ScheduleLabel} · best {BestStreak} · {TotalCheckIns} check-ins";

    public string CheckInLabel => IsCompletedToday
        ? "✓ Done today"
        : IsDueToday ? "Check in" : "Rest day";

    public string StatusLabel => IsCompletedToday
        ? "Done today"
        : IsDueToday ? "Due today" : "Rest day";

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
            return $"{done}/{target} this week";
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
