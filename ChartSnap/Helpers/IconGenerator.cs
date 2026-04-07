using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace ChartSnap.Helpers;

public static class IconGenerator
{
    public static void GenerateAppIcon(string outputPath)
    {
        // Create a simple camera/screenshot icon
        using var bmp = new Bitmap(256, 256);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Background rounded square
        using var bgBrush = new SolidBrush(Color.FromArgb(255, 45, 45, 48));
        using var path = CreateRoundedRect(16, 16, 224, 224, 40);
        g.FillPath(bgBrush, path);

        // Camera body
        using var bodyBrush = new SolidBrush(Color.FromArgb(255, 220, 60, 60));
        using var bodyPath = CreateRoundedRect(48, 80, 160, 120, 20);
        g.FillPath(bodyBrush, bodyPath);

        // Camera lens
        using var lensBrush = new SolidBrush(Color.FromArgb(255, 45, 45, 48));
        g.FillEllipse(lensBrush, 92, 100, 72, 72);

        // Lens highlight
        using var highlightBrush = new SolidBrush(Color.FromArgb(255, 180, 40, 40));
        g.FillEllipse(highlightBrush, 102, 110, 52, 52);

        // Flash/viewfinder
        using var flashBrush = new SolidBrush(Color.FromArgb(255, 220, 60, 60));
        var flashPoints = new[]
        {
            new PointF(90, 80),
            new PointF(110, 56),
            new PointF(146, 56),
            new PointF(166, 80)
        };
        g.FillPolygon(flashBrush, flashPoints);

        // Convert to ICO
        SaveAsIco(bmp, outputPath);
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        path.AddArc(x, y, r, r, 180, 90);
        path.AddArc(x + w - r, y, r, r, 270, 90);
        path.AddArc(x + w - r, y + h - r, r, r, 0, 90);
        path.AddArc(x, y + h - r, r, r, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void SaveAsIco(Bitmap bmp, string outputPath)
    {
        // Create multi-size ICO
        var sizes = new[] { 16, 32, 48, 256 };
        using var fs = new FileStream(outputPath, FileMode.Create);
        using var bw = new BinaryWriter(fs);

        // ICO header
        bw.Write((short)0);      // reserved
        bw.Write((short)1);      // type: icon
        bw.Write((short)sizes.Length); // count

        var headerSize = 6 + sizes.Length * 16;
        var imageDataOffsets = new int[sizes.Length];
        var imageDataList = new byte[sizes.Length][];

        for (int i = 0; i < sizes.Length; i++)
        {
            using var resized = new Bitmap(bmp, sizes[i], sizes[i]);
            using var ms = new MemoryStream();
            resized.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            imageDataList[i] = ms.ToArray();
        }

        // Calculate offsets
        var offset = headerSize;
        for (int i = 0; i < sizes.Length; i++)
        {
            imageDataOffsets[i] = offset;
            offset += imageDataList[i].Length;
        }

        // Write directory entries
        for (int i = 0; i < sizes.Length; i++)
        {
            bw.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); // width
            bw.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); // height
            bw.Write((byte)0);     // color palette
            bw.Write((byte)0);     // reserved
            bw.Write((short)1);    // color planes
            bw.Write((short)32);   // bits per pixel
            bw.Write(imageDataList[i].Length); // size
            bw.Write(imageDataOffsets[i]);     // offset
        }

        // Write image data
        for (int i = 0; i < sizes.Length; i++)
        {
            bw.Write(imageDataList[i]);
        }
    }
}
