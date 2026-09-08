using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ChartSnap.Helpers;

namespace ChartSnap.Views;

public partial class RegionSelectWindow : Window
{
    private Point _startPoint;
    private bool _isDragging;

    // Store physical pixel bounds of the virtual screen
    private int _physicalLeft;
    private int _physicalTop;
    private int _physicalWidth;
    private int _physicalHeight;
    private Rect _activeMonitorBounds;
    private bool _hasActiveMonitorBounds;

    public event Action<Rect>? RegionSelected;

    public RegionSelectWindow()
    {
        InitializeComponent();

        // Get physical pixel dimensions using Win32 API (not affected by DPI)
        _physicalLeft = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        _physicalTop = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        _physicalWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        _physicalHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        // Set window state to normal (not maximized) so we can control size
        WindowState = WindowState.Normal;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };

        Loaded += OnWindowLoaded;
    }

    public RegionSelectWindow(BitmapSource frozenScreen) : this()
    {
        FrozenBackground.Source = frozenScreen;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        // Get the window handle
        var hwnd = new WindowInteropHelper(this).Handle;

        // Use SetWindowPos to position the window in physical pixels
        // This bypasses WPF's DPI scaling for window geometry
        NativeMethods.SetWindowPos(
            hwnd,
            NativeMethods.HWND_TOPMOST,
            _physicalLeft,
            _physicalTop,
            _physicalWidth,
            _physicalHeight,
            NativeMethods.SWP_SHOWWINDOW);
    }

    // Get cursor position in physical pixels using Win32 API
    private Point GetCursorPhysicalPosition()
    {
        NativeMethods.GetCursorPos(out NativeMethods.POINT pt);
        return new Point(pt.X, pt.Y);
    }

    private Rect GetVirtualScreenBounds()
    {
        return new Rect(_physicalLeft, _physicalTop, _physicalWidth, _physicalHeight);
    }

    private Rect GetMonitorPhysicalBounds(Point physicalPoint)
    {
        var pt = new NativeMethods.POINT { X = (int)physicalPoint.X, Y = (int)physicalPoint.Y };
        var hMonitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);

        if (hMonitor != IntPtr.Zero)
        {
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>()
            };

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                return new Rect(
                    info.rcMonitor.Left,
                    info.rcMonitor.Top,
                    info.rcMonitor.Width,
                    info.rcMonitor.Height);
            }
        }

        return GetVirtualScreenBounds();
    }

    private Point ClampToActiveMonitor(Point physicalPoint)
    {
        if (!_hasActiveMonitorBounds)
            return physicalPoint;

        return new Point(
            Math.Clamp(physicalPoint.X, _activeMonitorBounds.Left, _activeMonitorBounds.Right),
            Math.Clamp(physicalPoint.Y, _activeMonitorBounds.Top, _activeMonitorBounds.Bottom));
    }

    private Rect GetSelectionBounds(Point currentPhysicalPoint)
    {
        var clampedPoint = ClampToActiveMonitor(currentPhysicalPoint);
        var x = Math.Min(_startPoint.X, clampedPoint.X);
        var y = Math.Min(_startPoint.Y, clampedPoint.Y);
        var w = Math.Abs(clampedPoint.X - _startPoint.X);
        var h = Math.Abs(clampedPoint.Y - _startPoint.Y);
        return new Rect(x, y, w, h);
    }

    // Get DPI scale at a specific physical point
    private double GetDpiScaleAtPoint(Point physicalPoint)
    {
        var pt = new NativeMethods.POINT { X = (int)physicalPoint.X, Y = (int)physicalPoint.Y };
        var hMonitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);

        if (hMonitor != IntPtr.Zero)
        {
            NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out uint _);
            return dpiX / 96.0;
        }

        return 1.0;
    }

    // Convert physical screen coordinates to window-relative coordinates
    // accounting for the window's position and any DPI transformation
    private Point PhysicalToWindowRelative(Point physicalPoint)
    {
        // Since we position the window using SetWindowPos with physical pixels,
        // the window's internal coordinate system is based on its DPI
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            var transform = source.CompositionTarget.TransformFromDevice;
            var relativePhysical = new Point(
                physicalPoint.X - _physicalLeft,
                physicalPoint.Y - _physicalTop);
            return transform.Transform(relativePhysical);
        }

        return new Point(physicalPoint.X - _physicalLeft, physicalPoint.Y - _physicalTop);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        // Use native API to get cursor position in physical pixels
        var cursorPhysical = GetCursorPhysicalPosition();
        _activeMonitorBounds = GetMonitorPhysicalBounds(cursorPhysical);
        _hasActiveMonitorBounds = true;
        _startPoint = ClampToActiveMonitor(cursorPhysical); // Store in physical pixels
        _isDragging = true;

        // Convert to window coordinates for display
        var windowPoint = PhysicalToWindowRelative(_startPoint);
        Canvas.SetLeft(SelectionRect, windowPoint.X);
        Canvas.SetTop(SelectionRect, windowPoint.Y);
        SelectionRect.Width = 0;
        SelectionRect.Height = 0;
        SelectionRect.Visibility = Visibility.Visible;

        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging) return;

        var selectionBounds = GetSelectionBounds(GetCursorPhysicalPosition());

        // Convert to window coordinates for display
        var topLeft = PhysicalToWindowRelative(new Point(selectionBounds.X, selectionBounds.Y));
        var bottomRight = PhysicalToWindowRelative(new Point(selectionBounds.Right, selectionBounds.Bottom));

        Canvas.SetLeft(SelectionRect, topLeft.X);
        Canvas.SetTop(SelectionRect, topLeft.Y);
        SelectionRect.Width = Math.Max(0, bottomRight.X - topLeft.X);
        SelectionRect.Height = Math.Max(0, bottomRight.Y - topLeft.Y);

        // Show physical pixel dimensions (what the user actually captures)
        SizeText.Text = $"{(int)selectionBounds.Width} x {(int)selectionBounds.Height}";
        Canvas.SetLeft(SizeLabel, topLeft.X);
        Canvas.SetTop(SizeLabel, bottomRight.Y + 4);
        SizeLabel.Visibility = Visibility.Visible;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        // Calculate final region in physical pixels
        var selectionBounds = GetSelectionBounds(GetCursorPhysicalPosition());
        _hasActiveMonitorBounds = false;

        Close();

        if (selectionBounds.Width > 1 && selectionBounds.Height > 1)
        {
            // Return the region in physical screen coordinates
            RegionSelected?.Invoke(selectionBounds);
        }
    }
}
