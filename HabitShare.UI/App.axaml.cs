using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using HabitShare.Core.Localization;
using HabitShare.UI.Views;

namespace HabitShare.UI;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new MainView();
        }

        Localizer.Instance.LanguageChanged += RebuildRootView;

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Language changes rebuild the root view so every literal, label and
    /// culture-dependent date is re-read in the new language.
    /// </summary>
    private void RebuildRootView()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (desktop.MainWindow is { } window)
                {
                    window.Content = new DesktopView();
                }
            }
            else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            {
                singleView.MainView = new MainView();
            }
        });
    }
}
