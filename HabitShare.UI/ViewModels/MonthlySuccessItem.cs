using HabitShare.Core;

namespace HabitShare.UI.ViewModels;

/// <summary>One month in the habit's monthly success-rate list.</summary>
public sealed class MonthlySuccessItem
{
    public MonthlySuccessItem(MonthlySuccess month, bool isCurrentMonth)
    {
        Label = month.Label;
        Rate = month.Rate;
        RateLabel = month.HasData ? $"{month.Rate}%" : "—";
        Detail = !month.HasData
            ? "No scheduled days this month"
            : isCurrentMonth
                ? $"{month.Done} of {month.Scheduled} scheduled days so far"
                : $"{month.Done} of {month.Scheduled} scheduled days";
        Accent = !month.HasData
            ? "#64748B"
            : month.Rate >= 80 ? "#34D399" : month.Rate >= 50 ? "#FBBF24" : "#F87171";
        IsCurrentMonth = isCurrentMonth;
    }

    public string Label { get; }

    public int Rate { get; }

    public string RateLabel { get; }

    public string Detail { get; }

    public string Accent { get; }

    public bool IsCurrentMonth { get; }
}
