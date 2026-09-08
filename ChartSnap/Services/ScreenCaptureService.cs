using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ChartSnap.Helpers;

namespace ChartSnap.Services;

public class ScreenCaptureService
{
    public BitmapSource CaptureFullScreen()
    {
        return CaptureFullScreen(out _);
    }

    public BitmapSource CaptureFullScreen(out Rectangle bounds)
    {
        bounds = GetVirtualScreenBounds();
        return CaptureRegion(bounds);
    }

    public BitmapSource CaptureActiveWindow()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return CaptureFullScreen();

        var hr = NativeMethods.DwmGetWindowAttribute(
            hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
            out NativeMethods.RECT dwmRect, Marshal.SizeOf<NativeMethods.RECT>());

        Rectangle bounds;
        if (hr == 0)
            bounds = new Rectangle(dwmRect.Left, dwmRect.Top, dwmRect.Width, dwmRect.Height);
        else
        {
            NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rect);
            bounds = new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height);
        }

        var screen = GetVirtualScreenBounds();
        bounds.Intersect(screen);

        if (bounds.Width <= 0 || bounds.Height <= 0)
            return CaptureFullScreen();

        return CaptureRegion(bounds);
    }

    public BitmapSource CaptureRegion(Rectangle bounds)
    {
        // Ensure we have valid dimensions
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return CaptureFullScreen();

        var screenDC = NativeMethods.GetDC(IntPtr.Zero);
        if (screenDC == IntPtr.Zero)
            throw new InvalidOperationException("Unable to get the screen device context.");

        var memDC = IntPtr.Zero;
        var hBitmap = IntPtr.Zero;
        var oldBitmap = IntPtr.Zero;
        var bits = IntPtr.Zero;

        try
        {
            memDC = NativeMethods.CreateCompatibleDC(screenDC);
            if (memDC == IntPtr.Zero)
                throw new InvalidOperationException("Unable to create a compatible device context.");

            var stride = bounds.Width * 4;
            var bitmapInfo = new NativeMethods.BITMAPINFO
            {
                bmiHeader = new NativeMethods.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                    biWidth = bounds.Width,
                    biHeight = -bounds.Height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = NativeMethods.BI_RGB,
                    biSizeImage = (uint)(stride * bounds.Height)
                }
            };

            hBitmap = NativeMethods.CreateDIBSection(
                screenDC,
                ref bitmapInfo,
                NativeMethods.DIB_RGB_COLORS,
                out bits,
                IntPtr.Zero,
                0);

            if (hBitmap == IntPtr.Zero)
                throw new InvalidOperationException($"Unable to create a 32-bit capture bitmap. Win32 error {Marshal.GetLastWin32Error()}.");
            if (bits == IntPtr.Zero)
                throw new InvalidOperationException("Unable to access the capture bitmap pixels.");

            oldBitmap = NativeMethods.SelectObject(memDC, hBitmap);

            if (!NativeMethods.BitBlt(memDC, 0, 0, bounds.Width, bounds.Height,
                    screenDC, bounds.Left, bounds.Top, NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT))
            {
                throw new InvalidOperationException($"Screen copy failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            var pixels = new byte[stride * bounds.Height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);

            // Use a fixed 32-bit top-down DIB so captures are device-independent and full fidelity.
            var source = BitmapSource.Create(
                bounds.Width,
                bounds.Height,
                96,
                96,
                PixelFormats.Bgr32,
                null,
                pixels,
                stride);
            source.Freeze();
            return source;
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero && memDC != IntPtr.Zero)
                NativeMethods.SelectObject(memDC, oldBitmap);
            if (hBitmap != IntPtr.Zero)
                NativeMethods.DeleteObject(hBitmap);
            if (memDC != IntPtr.Zero)
                NativeMethods.DeleteDC(memDC);
            NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
        }
    }

    public BitmapSource CaptureRegion(int x, int y, int width, int height)
    {
        return CaptureRegion(new Rectangle(x, y, width, height));
    }

    public BitmapSource CropCapture(BitmapSource capture, Rectangle captureBounds, Rectangle cropBounds)
    {
        var clippedBounds = Rectangle.Intersect(captureBounds, cropBounds);
        if (clippedBounds.Width <= 0 || clippedBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(cropBounds), "The selected region is outside the captured screen.");

        var sourceRect = new Int32Rect(
            clippedBounds.Left - captureBounds.Left,
            clippedBounds.Top - captureBounds.Top,
            clippedBounds.Width,
            clippedBounds.Height);

        if (sourceRect.X < 0 || sourceRect.Y < 0 ||
            sourceRect.X + sourceRect.Width > capture.PixelWidth ||
            sourceRect.Y + sourceRect.Height > capture.PixelHeight)
        {
            throw new ArgumentOutOfRangeException(nameof(cropBounds), "The selected region exceeds the captured bitmap.");
        }

        var cropped = new CroppedBitmap(capture, sourceRect);
        cropped.Freeze();
        return cropped;
    }

    private static Rectangle GetVirtualScreenBounds()
    {
        // Use native Win32 API for physical pixel coordinates (DPI-independent)
        int left = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int top = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
        return new Rectangle(left, top, width, height);
    }
}
