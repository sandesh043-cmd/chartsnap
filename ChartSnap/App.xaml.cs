using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using ChartSnap.Helpers;
using ChartSnap.Services;
using ChartSnap.Views;
using Forms = System.Windows.Forms;

namespace ChartSnap;

public partial class App : Application
{
    private Forms.NotifyIcon? _trayIcon;
    private HotkeyService? _hotkeyService;
    private ScreenCaptureService _captureService = new();
    private SettingsService _settingsService = new();
    private Window? _hiddenWindow;
    private Mutex? _mutex;
    private bool _isPreparingCapture;
    private BitmapSource? _preControlCapture;
    private System.Drawing.Rectangle _preControlCaptureBounds;
    private long _preControlCaptureTick;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single instance check
        _mutex = new Mutex(true, "ChartSnap_SingleInstance", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("ChartSnap is already running.", "ChartSnap",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _settingsService.Load();
        SetupTrayIcon();
        SetupHotkeys();
    }

    private void SetupTrayIcon()
    {
        System.Drawing.Icon icon;
        try
        {
            var stream = GetResourceStream(new Uri("pack://application:,,,/Resources/app.ico"))?.Stream;
            icon = stream != null ? new System.Drawing.Icon(stream) : System.Drawing.SystemIcons.Application;
        }
        catch
        {
            icon = System.Drawing.SystemIcons.Application;
        }

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = icon,
            Text = "ChartSnap - Screenshot Tool",
            Visible = true,
            ContextMenuStrip = CreateContextMenu()
        };

        _trayIcon.DoubleClick += (_, _) => OpenSaveFolder();
    }

    private Forms.ContextMenuStrip CreateContextMenu()
    {
        var menu = new Forms.ContextMenuStrip();

        var titleItem = new Forms.ToolStripLabel("ChartSnap")
        {
            Font = new System.Drawing.Font("Segoe UI", 9, System.Drawing.FontStyle.Bold),
            ForeColor = System.Drawing.Color.White,
        };
        menu.Items.Add(titleItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var settingsItem = new Forms.ToolStripMenuItem("Settings");
        settingsItem.Click += (_, _) => ShowSettings();
        menu.Items.Add(settingsItem);

        var openFolderItem = new Forms.ToolStripMenuItem("Open Save Folder");
        openFolderItem.Click += (_, _) => OpenSaveFolder();
        menu.Items.Add(openFolderItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var quitItem = new Forms.ToolStripMenuItem("Quit");
        quitItem.Click += (_, _) => QuitApp();
        menu.Items.Add(quitItem);

        // Dark theme for context menu
        menu.Renderer = new DarkMenuRenderer();

        return menu;
    }

    private void SetupHotkeys()
    {
        // Hidden window for receiving hotkey messages
        _hiddenWindow = new Window
        {
            Width = 0, Height = 0,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Visibility = Visibility.Hidden
        };
        _hiddenWindow.Show();
        _hiddenWindow.Hide();

        _hotkeyService = new HotkeyService();
        _hotkeyService.ControlPressed += CaptureBeforeControlReachesTradingView;
        _hotkeyService.HotkeyPressed += OnHotkey;
        _hotkeyService.Register(_hiddenWindow);
    }

    private void CaptureBeforeControlReachesTradingView()
    {
        _preControlCapture = null;

        if (_isPreparingCapture || !IsTradingViewForeground())
            return;

        try
        {
            _preControlCapture = _captureService.CaptureFullScreen(out _preControlCaptureBounds);
            _preControlCaptureTick = Environment.TickCount64;
        }
        catch
        {
            _preControlCapture = null;
        }
    }

    private static bool IsTradingViewForeground()
    {
        var foregroundWindow = NativeMethods.GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero ||
            NativeMethods.GetWindowThreadProcessId(foregroundWindow, out var processId) == 0)
        {
            return false;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            return string.Equals(process.ProcessName, "TradingView", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private async void OnHotkey(CaptureMode mode)
    {
        if (_isPreparingCapture)
            return;

        _isPreparingCapture = true;
        try
        {
            if (mode == CaptureMode.Region)
            {
                var frozenScreen = _preControlCapture;
                var frozenBounds = _preControlCaptureBounds;
                var captureAge = Environment.TickCount64 - _preControlCaptureTick;
                _preControlCapture = null;

                if (frozenScreen == null || captureAge < 0 || captureAge > 3000)
                {
                    await RestoreHoverAfterShortcutAsync();
                    frozenScreen = _captureService.CaptureFullScreen(out frozenBounds);
                }

                var regionWindow = new RegionSelectWindow(frozenScreen);
                regionWindow.RegionSelected += (rect) =>
                {
                    if (rect.Width > 1 && rect.Height > 1)
                    {
                        var selectedBounds = new System.Drawing.Rectangle(
                            (int)rect.X,
                            (int)rect.Y,
                            (int)rect.Width,
                            (int)rect.Height);
                        var bitmap = _captureService.CropCapture(
                            frozenScreen, frozenBounds, selectedBounds);
                        ProcessCapture(bitmap);
                    }
                };
                regionWindow.Show();
                return;
            }

            BitmapSource capture = mode switch
            {
                CaptureMode.FullScreen => _captureService.CaptureFullScreen(),
                CaptureMode.ActiveWindow => _captureService.CaptureActiveWindow(),
                _ => _captureService.CaptureFullScreen()
            };

            ProcessCapture(capture);
        }
        catch (Exception ex)
        {
            _trayIcon?.ShowBalloonTip(2000, "ChartSnap Error",
                $"Capture failed: {ex.Message}", Forms.ToolTipIcon.Error);
        }
        finally
        {
            _isPreparingCapture = false;
        }
    }

    private static async Task RestoreHoverAfterShortcutAsync()
    {
        for (var i = 0; i < 200; i++)
        {
            var controlDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0;
            var printScreenDown = (NativeMethods.GetAsyncKeyState((int)NativeMethods.VK_SNAPSHOT) & 0x8000) != 0;
            if (!controlDown && !printScreenDown)
                break;

            await Task.Delay(10);
        }

        if (NativeMethods.GetCursorPos(out var cursor))
        {
            var virtualLeft = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            var virtualWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            if (virtualWidth > 1)
            {
                var virtualRight = virtualLeft + virtualWidth - 1;
                var nudgeX = cursor.X < virtualRight ? cursor.X + 1 : cursor.X - 1;
                if (NativeMethods.SetCursorPos(nudgeX, cursor.Y))
                {
                    await Task.Delay(16);
                    NativeMethods.SetCursorPos(cursor.X, cursor.Y);
                }
            }
        }

        await Task.Delay(60);
    }

    private void ProcessCapture(BitmapSource capture)
    {
        // Save to file
        var filePath = _settingsService.GetNextFilePath();
        try
        {
            ClipboardHelper.SaveToPng(capture, filePath);
        }
        catch (Exception ex)
        {
            _trayIcon?.ShowBalloonTip(2500, "ChartSnap Save Warning",
                $"Screenshot captured, but saving failed: {ex.Message}", Forms.ToolTipIcon.Warning);
        }

        // Copy to clipboard
        ClipboardHelper.CopyToClipboard(capture);

        // Open annotation editor
        var editor = new AnnotationWindow(capture, filePath);
        editor.Show();
        editor.Activate();
    }

    private void ShowSettings()
    {
        var settingsWindow = new SettingsWindow(_settingsService, _hotkeyService);
        settingsWindow.ShowDialog();
    }

    private void OpenSaveFolder()
    {
        try
        {
            var folder = _settingsService.Settings.SaveFolder;
            if (!Directory.Exists(folder))
                Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start("explorer.exe", folder);
        }
        catch { }
    }

    private void QuitApp()
    {
        _hotkeyService?.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _mutex?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeyService?.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}

// Dark theme renderer for tray context menu
internal class DarkMenuRenderer : Forms.ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable()) { }

    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = System.Drawing.Color.White;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = System.Drawing.Color.White;
        base.OnRenderArrow(e);
    }
}

internal class DarkColorTable : Forms.ProfessionalColorTable
{
    public override System.Drawing.Color ToolStripDropDownBackground => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color ImageMarginGradientBegin => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color ImageMarginGradientMiddle => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color ImageMarginGradientEnd => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color MenuItemBorder => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color MenuItemSelected => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color MenuStripGradientBegin => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color MenuStripGradientEnd => System.Drawing.Color.FromArgb(0, 0, 0);
    public override System.Drawing.Color MenuItemSelectedGradientBegin => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color MenuItemSelectedGradientEnd => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color MenuItemPressedGradientBegin => System.Drawing.Color.FromArgb(37, 37, 37);
    public override System.Drawing.Color MenuItemPressedGradientEnd => System.Drawing.Color.FromArgb(37, 37, 37);
    public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(26, 26, 26);
    public override System.Drawing.Color SeparatorLight => System.Drawing.Color.FromArgb(26, 26, 26);
}
