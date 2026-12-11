using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HabitShare.Core.Localization;
using HabitShare.UI.Social;

namespace HabitShare.UI.Social;

public partial class LocalIdentityPanel : UserControl
{
    public LocalIdentityPanel() => InitializeComponent();

    private async void OnCopyRecoveryPhrase(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.RecoveryPhrase,
            "RecoveryPhraseCopied",
            "RecoveryPhraseLabel");

    private async void OnCopyInvitation(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.InvitationLink,
            "InvitationCopied",
            "IdentityInvitationLabel");

    private async void OnCopyAcceptance(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.AcceptancePackage,
            "AcceptanceCopied",
            "IdentityAcceptanceLabel");

    private async void OnCopyBackup(object? sender, RoutedEventArgs e)
        => await CopyTextAsync(
            viewModel => viewModel.BackupExport,
            "BackupCopied",
            "EncryptedBackupLabel");

    private async Task CopyTextAsync(
        Func<LocalIdentityViewModel, string> getText,
        string successKey,
        string labelKey)
    {
        if (DataContext is not LocalIdentityViewModel viewModel)
        {
            return;
        }

        var localizer = Localizer.Instance;
        var text = getText(viewModel);
        if (string.IsNullOrWhiteSpace(text))
        {
            viewModel.Status = localizer.T("CreateFirst", localizer.T(labelKey));
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.Status = localizer.T("ClipboardUnavailable");
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            viewModel.Status = localizer.T(successKey);
        }
        catch (Exception exception)
        {
            viewModel.Status = localizer.T("CopyFailed", exception.Message);
        }
    }
}
