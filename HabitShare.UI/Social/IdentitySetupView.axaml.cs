using Avalonia.Controls;
using Avalonia.Interactivity;
using HabitShare.Core.Localization;

namespace HabitShare.UI.Social;

public partial class IdentitySetupView : UserControl
{
    public IdentitySetupView() => InitializeComponent();

    private async void OnCopyRecoveryPhrase(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LocalIdentityViewModel viewModel
            || string.IsNullOrWhiteSpace(viewModel.RecoveryPhrase))
        {
            return;
        }

        var localizer = Localizer.Instance;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.Status = localizer.T("ClipboardUnavailable");
            return;
        }

        try
        {
            await clipboard.SetTextAsync(viewModel.RecoveryPhrase);
            viewModel.Status = localizer.T("SeedPhraseCopied");
        }
        catch (Exception exception)
        {
            viewModel.Status = localizer.T("CopyFailed", exception.Message);
        }
    }
}
