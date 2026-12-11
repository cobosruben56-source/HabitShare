using Avalonia.Markup.Xaml;
using HabitShare.Core.Localization;

namespace HabitShare.UI.Localization;

/// <summary>
/// Resolves a localisation key at XAML load time. Views are rebuilt whenever the
/// language changes, so returning a plain string keeps the markup simple.
/// </summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
        => Localizer.Instance.T(Key);
}
