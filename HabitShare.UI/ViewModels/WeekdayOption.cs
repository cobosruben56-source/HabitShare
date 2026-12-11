using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitShare.Core.Localization;

namespace HabitShare.UI.ViewModels;

/// <summary>A tappable weekday chip in the habit form.</summary>
public sealed partial class WeekdayOption : ObservableObject
{
    public WeekdayOption(int index)
    {
        Index = index;
        var localizer = Localizer.Instance;
        var day = index == 6 ? DayOfWeek.Sunday : (DayOfWeek)(index + 1);
        var shortName = HabitShare.Core.HabitService.WeekdayShortName(index);
        Label = shortName.Length == 0
            ? shortName
            : char.ToUpper(shortName[0], localizer.Culture) + shortName[1..Math.Min(2, shortName.Length)];
        var fullName = localizer.Culture.DateTimeFormat.GetDayName(day);
        FullName = fullName.Length == 0
            ? fullName
            : char.ToUpper(fullName[0], localizer.Culture) + fullName[1..];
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
