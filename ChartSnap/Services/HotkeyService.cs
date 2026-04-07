using System;
using System.Windows;
using System.Windows.Interop;
using ChartSnap.Helpers;

namespace ChartSnap.Services;

public enum CaptureMode
{
    FullScreen,
    Region,
    ActiveWindow
}

public class HotkeyService : IDisposable
{
    private const int HOTKEY_FULLSCREEN = 1;
    private const int HOTKEY_REGION = 2;
    private const int HOTKEY_ACTIVEWINDOW = 3;

    private IntPtr _hwnd;
    private HwndSource? _source;
    private bool _registered;

    public event Action<CaptureMode>? HotkeyPressed;

    // Expose which hotkeys actually registered, and what keys they use
    public string FullScreenHotkeyText { get; private set; } = "PrtSc";
    public string RegionHotkeyText { get; private set; } = "Ctrl+PrtSc";
    public string ActiveWindowHotkeyText { get; private set; } = "Alt+PrtSc";

    public void Register(Window window)
    {
        var helper = new WindowInteropHelper(window);
        if (helper.Handle == IntPtr.Zero)
            helper.EnsureHandle();
        _hwnd = helper.Handle;
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);

        // Try primary hotkeys first
        bool fullOk = NativeMethods.RegisterHotKey(_hwnd, HOTKEY_FULLSCREEN, NativeMethods.MOD_NONE, NativeMethods.VK_SNAPSHOT);
        bool regionOk = NativeMethods.RegisterHotKey(_hwnd, HOTKEY_REGION, NativeMethods.MOD_CONTROL, NativeMethods.VK_SNAPSHOT);
        bool windowOk = NativeMethods.RegisterHotKey(_hwnd, HOTKEY_ACTIVEWINDOW, NativeMethods.MOD_ALT, NativeMethods.VK_SNAPSHOT);

        // Fallback: Ctrl+Shift+F for full screen
        if (!fullOk)
        {
            fullOk = NativeMethods.RegisterHotKey(_hwnd, HOTKEY_FULLSCREEN,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT, 0x46 /* F */);
            if (fullOk) FullScreenHotkeyText = "Ctrl+Shift+F";
        }

        // Fallback: Ctrl+Shift+W for active window
        if (!windowOk)
        {
            windowOk = NativeMethods.RegisterHotKey(_hwnd, HOTKEY_ACTIVEWINDOW,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT, 0x57 /* W */);
            if (windowOk) ActiveWindowHotkeyText = "Ctrl+Shift+W";
        }

        _registered = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            var mode = id switch
            {
                HOTKEY_FULLSCREEN => CaptureMode.FullScreen,
                HOTKEY_REGION => CaptureMode.Region,
                HOTKEY_ACTIVEWINDOW => CaptureMode.ActiveWindow,
                _ => (CaptureMode?)null
            };

            if (mode.HasValue)
            {
                handled = true;
                HotkeyPressed?.Invoke(mode.Value);
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HOTKEY_FULLSCREEN);
            NativeMethods.UnregisterHotKey(_hwnd, HOTKEY_REGION);
            NativeMethods.UnregisterHotKey(_hwnd, HOTKEY_ACTIVEWINDOW);
            _registered = false;
        }
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
