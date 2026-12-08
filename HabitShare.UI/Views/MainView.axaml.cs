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

    private async void OnCopyIdentityInvitation(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.InvitationLink,
            "Invitation copied.",
            "Identity invitation");

    private async void OnCopyIdentityAcceptance(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.AcceptancePackage,
            "Acceptance copied.",
            "Identity acceptance");

    private async void OnCopyIdentityBackup(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.BackupExport,
            "Encrypted backup copied.",
            "Encrypted backup");

    private async void OnCopyIdentityRecoveryPhrase(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.RecoveryPhrase,
            "Recovery phrase copied. Treat clipboard contents as a secret.",
            "Recovery phrase");

    private async Task CopyIdentityTextAsync(
        Func<MainViewModel, string> getText,
        string successMessage,
        string label)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var text = getText(viewModel);
        if (string.IsNullOrWhiteSpace(text))
        {
            viewModel.LocalIdentity.Status = $"Create the {label.ToLowerInvariant()} first.";
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.LocalIdentity.Status = "Clipboard is not available on this device.";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            viewModel.LocalIdentity.Status = successMessage;
        }
        catch (Exception exception)
        {
            viewModel.LocalIdentity.Status = $"Couldn't copy: {exception.Message}";
        }
    }
}
