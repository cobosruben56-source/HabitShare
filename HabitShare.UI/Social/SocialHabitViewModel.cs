using HabitShare.Core;

namespace HabitShare.UI.Social;

public sealed class SocialHabitViewModel
{
    public SocialHabitViewModel(SharedHabitRecord record)
    {
        var habit = new Habit
        {
            Name = record.Name,
            Reason = record.Reason,
            ScheduleMask = record.ScheduleMask,
            CreatedDate = record.CreatedDate,
            CompletedDates = record.CompletedDates.ToHashSet(StringComparer.Ordinal)
        };
        HabitService.EnsureDefaults(habit);
        CompletionRate = HabitService.GetCompletionRate(habit);
        CompletionRateLabel = $"{CompletionRate}%";
        WeekProgressLabel = FormatWeekProgress(habit);
        StreakLabel = $"{HabitService.GetStreak(habit)} day streak";
        Name = record.Name;
        Reason = record.Reason;
    }

    public string Name { get; }
    public string Reason { get; }
    public int CompletionRate { get; }
    public string CompletionRateLabel { get; }
    public string WeekProgressLabel { get; }
    public string StreakLabel { get; }

    private static string FormatWeekProgress(Habit habit)
    {
        var (done, target) = HabitService.GetWeekProgress(habit);
        return $"{done}/{target} this week";
    }
}
