using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChartSnap.Services;

public class TimestampService
{
    public BitmapSource ApplyTimestamp(BitmapSource source)
    {
        var text = DateTime.Now.ToString("dd/MM/yy HH:mm", CultureInfo.InvariantCulture);
        var dpiX = source.DpiX;
        var dpiY = source.DpiY;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Use DIP dimensions (source.Width/Height) not pixel dimensions
            dc.DrawImage(source, new Rect(0, 0, source.Width, source.Height));

            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var fontSize = Math.Max(12, source.PixelHeight * 0.018);

            var formattedText = new FormattedText(
                text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, fontSize, Brushes.White, dpiX);

            var paddingX = fontSize * 0.6;
            var paddingY = fontSize * 0.3;
            var margin = fontSize * 0.8;

            var pillWidth = formattedText.Width + paddingX * 2;
            var pillHeight = formattedText.Height + paddingY * 2;
            var pillX = source.Width - pillWidth - margin;
            var pillY = margin;

            var pillRect = new Rect(pillX, pillY, pillWidth, pillHeight);
            var cornerRadius = pillHeight / 2;

            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
                null, pillRect, cornerRadius, cornerRadius);

            dc.DrawText(formattedText, new Point(pillX + paddingX, pillY + paddingY));
        }

        var rtb = new RenderTargetBitmap(
            source.PixelWidth, source.PixelHeight, dpiX, dpiY, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }
}
