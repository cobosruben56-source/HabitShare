namespace HabitShare.Core;

/// <summary>
/// Completion summary for one calendar month. <see cref="Scheduled"/> counts only
/// scheduled days that have already happened, so the current month's rate does
/// not drop just because the month is not over.
/// </summary>
public readonly record struct MonthlySuccess(DateOnly MonthStart, int Done, int Scheduled)
{
    public bool HasData => Scheduled > 0;

    public int Rate => Scheduled == 0 ? 0 : (int)Math.Round(Done * 100.0 / Scheduled);

    public string Label => MonthStart.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
}
