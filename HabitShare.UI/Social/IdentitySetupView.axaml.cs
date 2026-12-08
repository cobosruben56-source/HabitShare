using Avalonia.Controls;
using Avalonia.Interactivity;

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

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            viewModel.Status = "Clipboard is not available on this device.";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(viewModel.RecoveryPhrase);
            viewModel.Status = "Seed phrase copied. Treat clipboard contents as a secret.";
        }
        catch (Exception exception)
        {
            viewModel.Status = $"Couldn't copy: {exception.Message}";
        }
    }
}
