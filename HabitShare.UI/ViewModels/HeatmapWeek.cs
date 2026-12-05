namespace HabitShare.UI.ViewModels;

/// <summary>One row of the history heatmap (Monday through Sunday).</summary>
public sealed class HeatmapWeek
{
    public HeatmapWeek(string label)
    {
        Label = label;
    }

    public string Label { get; }

    public List<HeatmapDay> Days { get; } = [];
}
