using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChartSnap.Helpers;

public static class ClipboardHelper
{
    public static void CopyToClipboard(BitmapSource bitmap)
    {
        try
        {
            // Ensure we have a standard format bitmap (not CroppedBitmap or RenderTargetBitmap)
            // by converting to a fresh WriteableBitmap with Bgra32 format
            var standardBitmap = ConvertToStandardBitmap(bitmap);

            var data = new DataObject();

            // 1. Set as standard Windows bitmap (DIB) - works with most apps
            data.SetImage(standardBitmap);

            // 2. Set PNG format for apps that support transparency
            var pngData = CreatePngBytes(standardBitmap);
            if (pngData != null)
            {
                // Use MemoryStream that stays open for clipboard
                var pngStream = new MemoryStream(pngData);
                data.SetData("PNG", pngStream, false);
            }

            // 3. Set as file drop with temp file - best compatibility for Discord/WhatsApp
            var tempFile = CreateTempPngFile(standardBitmap);
            if (tempFile != null)
            {
                data.SetData(DataFormats.FileDrop, new[] { tempFile });
            }

            Clipboard.SetDataObject(data, true);
        }
        catch
        {
            // Fallback: try simple SetImage
            try
            {
                var standardBitmap = ConvertToStandardBitmap(bitmap);
                Clipboard.SetImage(standardBitmap);
            }
            catch
            {
                // Give up silently
            }
        }
    }

    private static BitmapSource ConvertToStandardBitmap(BitmapSource source)
    {
        // Convert any BitmapSource to a standard Bgra32 WriteableBitmap
        // This ensures compatibility with all clipboard consumers
        int width = source.PixelWidth;
        int height = source.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[height * stride];

        // If source is not Bgra32, convert it
        if (source.Format != PixelFormats.Bgra32)
        {
            var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            converted.CopyPixels(pixels, stride, 0);
        }
        else
        {
            source.CopyPixels(pixels, stride, 0);
        }

        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static byte[]? CreatePngBytes(BitmapSource bitmap)
    {
        try
        {
            using var ms = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static string? CreateTempPngFile(BitmapSource bitmap)
    {
        try
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "ChartSnap");
            Directory.CreateDirectory(tempDir);

            // Clean up old temp files (older than 1 hour)
            try
            {
                foreach (var file in Directory.GetFiles(tempDir, "*.png"))
                {
                    if (File.GetCreationTime(file) < DateTime.Now.AddHours(-1))
                        File.Delete(file);
                }
            }
            catch { }

            var tempFile = Path.Combine(tempDir, $"clipboard_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            SaveToPng(bitmap, tempFile);
            return tempFile;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveToPng(BitmapSource bitmap, string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var fs = new FileStream(filePath, FileMode.Create);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(fs);
    }
}
