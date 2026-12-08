using Avalonia.Media.Imaging;
using QRCoder;
using SkiaSharp;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace HabitShare.UI.Social;

/// <summary>Renders invitation links as QR images and decodes QR images back to links.</summary>
public static class QrCodeImage
{
    public static Bitmap? Create(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2_000)
        {
            return null;
        }

        try
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
            var pixelsPerModule = Math.Clamp(360 / data.ModuleMatrix.Count, 4, 8);
            var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule);
            return new Bitmap(new MemoryStream(png));
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string? Decode(Stream imageStream)
    {
        ArgumentNullException.ThrowIfNull(imageStream);
        try
        {
            using var skBitmap = SKBitmap.Decode(imageStream);
            if (skBitmap is null || skBitmap.Width < 16 || skBitmap.Height < 16)
            {
                return null;
            }

            var pixels = skBitmap.Pixels;
            var rgb = new byte[pixels.Length * 3];
            for (var index = 0; index < pixels.Length; index++)
            {
                rgb[index * 3] = pixels[index].Red;
                rgb[index * 3 + 1] = pixels[index].Green;
                rgb[index * 3 + 2] = pixels[index].Blue;
            }

            var source = new RGBLuminanceSource(
                rgb,
                skBitmap.Width,
                skBitmap.Height,
                RGBLuminanceSource.BitmapFormat.RGB24);
            var reader = new BarcodeReaderGeneric
            {
                AutoRotate = true,
                Options = new DecodingOptions
                {
                    PossibleFormats = [BarcodeFormat.QR_CODE],
                    TryHarder = true
                }
            };
            var result = reader.Decode(source);
            return result?.Text;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
