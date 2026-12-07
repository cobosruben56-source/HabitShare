using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using HabitShare.UI.ViewModels;

namespace HabitShare.UI.Views;

public partial class DesktopView : UserControl
{
    public DesktopView()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focus();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (viewModel.IsDeleteConfirmOpen)
            {
                viewModel.CancelDeleteCommand.Execute(null);
            }
            else if (viewModel.IsFormOpen)
            {
                viewModel.CloseFormCommand.Execute(null);
            }
            else if (viewModel.IsDetailOpen)
            {
                viewModel.CloseDetailCommand.Execute(null);
            }
            else if (viewModel.IsShareCardOpen)
            {
                viewModel.CloseShareCardCommand.Execute(null);
            }
            else if (viewModel.IsArchiveListOpen)
            {
                viewModel.CloseArchiveListCommand.Execute(null);
            }
            else if (viewModel.IsFriendsOpen)
            {
                viewModel.CloseFriendsCommand.Execute(null);
            }
            else
            {
                return;
            }

            e.Handled = true;
            return;
        }

        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        switch (e.Key)
        {
            case Key.N:
                viewModel.OpenAddHabitCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.R:
                if (viewModel.IsSocialSignedIn)
                {
                    viewModel.SyncFriendsCommand.Execute(null);
                }
                e.Handled = true;
                break;
            case Key.D1:
                viewModel.ShowTodayCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.D2:
                viewModel.OpenFriendsCommand.Execute(null);
                e.Handled = true;
                break;
        }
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
