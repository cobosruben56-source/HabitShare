using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HabitShare.Core.Localization;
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

        var localizer = Localizer.Instance;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.ShareStatus = localizer.T("ClipboardUnavailable");
            return;
        }

        try
        {
            await clipboard.SetTextAsync(viewModel.ShareCardText);
            viewModel.NotifyCopied();
        }
        catch (Exception exception)
        {
            viewModel.ShareStatus = localizer.T("CopyFailed", exception.Message);
        }
    }

    private async void OnCopyIdentityInvitation(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.InvitationLink,
            "InvitationCopied",
            "IdentityInvitationLabel");

    private async void OnCopyIdentityAcceptance(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.AcceptancePackage,
            "AcceptanceCopied",
            "IdentityAcceptanceLabel");

    private async void OnCopyIdentityBackup(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.BackupExport,
            "BackupCopied",
            "EncryptedBackupLabel");

    private async void OnCopyIdentityRecoveryPhrase(object? sender, RoutedEventArgs e)
        => await CopyIdentityTextAsync(
            viewModel => viewModel.LocalIdentity.RecoveryPhrase,
            "RecoveryPhraseCopied",
            "RecoveryPhraseLabel");

    private async Task CopyIdentityTextAsync(
        Func<MainViewModel, string> getText,
        string successKey,
        string labelKey)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var localizer = Localizer.Instance;
        var text = getText(viewModel);
        if (string.IsNullOrWhiteSpace(text))
        {
            viewModel.LocalIdentity.Status = localizer.T("CreateFirst", localizer.T(labelKey));
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.LocalIdentity.Status = localizer.T("ClipboardUnavailable");
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            viewModel.LocalIdentity.Status = localizer.T(successKey);
        }
        catch (Exception exception)
        {
            viewModel.LocalIdentity.Status = localizer.T("CopyFailed", exception.Message);
        }
    }
}
