using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace HabitShare.UI.Social;

public partial class QrScannerView : UserControl
{
    public QrScannerView() => InitializeComponent();

    private async void OnChooseQrImage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LocalIdentityViewModel viewModel)
        {
            return;
        }

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            viewModel.Status = "The file picker is not available on this device.";
            return;
        }

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a HabitShare QR image",
                AllowMultiple = false,
                FileTypeFilter = [FilePickerFileTypes.ImageAll]
            });
            if (files.Count == 0)
            {
                return;
            }

            await using var stream = await files[0].OpenReadAsync();
            var link = QrCodeImage.Decode(stream);
            viewModel.HandleScannedLink(link);
        }
        catch (Exception exception)
        {
            viewModel.Status = $"Could not read that image: {exception.Message}";
        }
    }
}
