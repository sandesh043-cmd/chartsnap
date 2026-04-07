using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ChartSnap.Helpers;

namespace ChartSnap.Services;

public class ScreenCaptureService
{
    public BitmapSource CaptureFullScreen()
    {
        var bounds = GetVirtualScreenBounds();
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
        var memDC = NativeMethods.CreateCompatibleDC(screenDC);
        var hBitmap = NativeMethods.CreateCompatibleBitmap(screenDC, bounds.Width, bounds.Height);
        var oldBitmap = NativeMethods.SelectObject(memDC, hBitmap);

        NativeMethods.BitBlt(memDC, 0, 0, bounds.Width, bounds.Height,
            screenDC, bounds.Left, bounds.Top, NativeMethods.SRCCOPY);

        NativeMethods.SelectObject(memDC, oldBitmap);
        NativeMethods.DeleteDC(memDC);
        NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);

        // Create BitmapSource with correct DPI (96 is standard, the bitmap is in physical pixels)
        var source = Imaging.CreateBitmapSourceFromHBitmap(
            hBitmap, IntPtr.Zero, Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();
        NativeMethods.DeleteObject(hBitmap);
        return source;
    }

    public BitmapSource CaptureRegion(int x, int y, int width, int height)
    {
        return CaptureRegion(new Rectangle(x, y, width, height));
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
