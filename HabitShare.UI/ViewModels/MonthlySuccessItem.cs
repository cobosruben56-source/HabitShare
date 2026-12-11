using HabitShare.Core;
using HabitShare.Core.Localization;

namespace HabitShare.UI.ViewModels;

/// <summary>One month in the habit's monthly success-rate list.</summary>
public sealed class MonthlySuccessItem
{
    public MonthlySuccessItem(MonthlySuccess month, bool isCurrentMonth)
    {
        var localizer = Localizer.Instance;
        Label = localizer.MonthLabel(month.MonthStart);
        Rate = month.Rate;
        RateLabel = month.HasData ? $"{month.Rate}%" : "—";
        Detail = !month.HasData
            ? localizer.T("MonthlyNoDays")
            : isCurrentMonth
                ? localizer.T("MonthlyDoneOfScheduledSoFar", month.Done, month.Scheduled)
                : localizer.T("MonthlyDoneOfScheduled", month.Done, month.Scheduled);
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
