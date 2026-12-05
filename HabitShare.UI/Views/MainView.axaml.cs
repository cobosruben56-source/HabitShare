using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HabitShare.UI.ViewModels;

namespace HabitShare.UI.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private async void OnCopyShareCard(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.ShareStatus = "Clipboard is not available on this device.";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(viewModel.ShareCardText);
            viewModel.NotifyCopied();
        }
        catch (Exception exception)
        {
            viewModel.ShareStatus = $"Couldn't copy: {exception.Message}";
        }
    }
}
