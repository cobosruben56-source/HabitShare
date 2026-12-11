using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HabitShare.Core.Localization;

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

        var localizer = Localizer.Instance;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            viewModel.Status = localizer.T("FilePickerUnavailable");
            return;
        }

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = localizer.T("ChooseQrImageTitle"),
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
            viewModel.Status = localizer.T("ImageReadFailed", exception.Message);
        }
    }
}
