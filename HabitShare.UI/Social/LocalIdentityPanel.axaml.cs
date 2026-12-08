using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HabitShare.UI.Social;

namespace HabitShare.UI.Social;

public partial class LocalIdentityPanel : UserControl
{
    public LocalIdentityPanel() => InitializeComponent();

    private async void OnCopyRecoveryPhrase(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.RecoveryPhrase,
            "Recovery phrase copied. Treat clipboard contents as a secret.",
            "Recovery phrase");

    private async void OnCopyInvitation(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.InvitationLink,
            "Invitation copied.",
            "Invitation");

    private async void OnCopyAcceptance(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.AcceptancePackage,
            "Acceptance copied.",
            "Acceptance");

    private async void OnCopyBackup(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.BackupExport,
            "Encrypted backup copied.",
            "Encrypted backup");

    private async Task CopyTextAsync(
        Func<LocalIdentityViewModel, string> getText,
        string successMessage,
        string label)
    {
        if (DataContext is not LocalIdentityViewModel viewModel)
        {
            return;
        }

        var text = getText(viewModel);
        if (string.IsNullOrWhiteSpace(text))
        {
            viewModel.Status = $"Create the {label.ToLowerInvariant()} first.";
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.Status = "Clipboard is not available on this device.";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            viewModel.Status = successMessage;
        }
        catch (Exception exception)
        {
            viewModel.Status = $"Couldn't copy: {exception.Message}";
        }
    }
}
