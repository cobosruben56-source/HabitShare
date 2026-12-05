using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HabitShare.UI.ViewModels;

/// <summary>One cell in the habit history heatmap.</summary>
public sealed partial class HeatmapDay : ObservableObject
{
    private readonly Action<DateOnly> _onSelect;

    public HeatmapDay(
        DateOnly date,
        bool isSelected,
        string fill,
        string borderBrush,
        double borderThickness,
        string textColor,
        string tooltip,
        Action<DateOnly> onSelect)
    {
        Date = date;
        IsSelected = isSelected;
        Fill = fill;
        BorderBrush = borderBrush;
        BorderThickness = borderThickness;
        TextColor = textColor;
        Tooltip = tooltip;
        _onSelect = onSelect;
    }

    public DateOnly Date { get; }

    public string DayNumber => Date.Day.ToString();

    public bool IsSelected { get; }

    public string Fill { get; }

    public string BorderBrush { get; }

    public double BorderThickness { get; }

    public string TextColor { get; }

    public string Tooltip { get; }

    [RelayCommand]
    private void Select() => _onSelect(Date);
}
