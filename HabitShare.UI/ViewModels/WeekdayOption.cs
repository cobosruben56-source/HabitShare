using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HabitShare.UI.ViewModels;

/// <summary>A tappable weekday chip in the habit form.</summary>
public sealed partial class WeekdayOption : ObservableObject
{
    public WeekdayOption(int index)
    {
        Index = index;
        Label = HabitShare.Core.HabitService.WeekdayShortName(index)[..2];
        FullName = index switch
        {
            0 => "Monday",
            1 => "Tuesday",
            2 => "Wednesday",
            3 => "Thursday",
            4 => "Friday",
            5 => "Saturday",
            _ => "Sunday"
        };
        Bit = 1 << index;
    }

    public int Index { get; }

    public int Bit { get; }

    public string Label { get; }

    public string FullName { get; }

    [ObservableProperty] private bool isSelected = true;

    public string Fill => IsSelected ? "#FBBF24" : "#0F172A";

    public string TextColor => IsSelected ? "#1F2937" : "#94A3B8";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(Fill));
        OnPropertyChanged(nameof(TextColor));
    }

    [RelayCommand]
    private void Toggle() => IsSelected = !IsSelected;
}
