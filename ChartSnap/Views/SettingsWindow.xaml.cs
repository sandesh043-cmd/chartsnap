using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ChartSnap.Services;
using Forms = System.Windows.Forms;

namespace ChartSnap.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;

    public SettingsWindow(SettingsService settingsService, HotkeyService? hotkeyService = null)
    {
        InitializeComponent();
        _settingsService = settingsService;

        FolderPath.Text = _settingsService.Settings.SaveFolder;
        AutoStartCheck.IsChecked = _settingsService.Settings.StartWithWindows;

        // Build hotkey info text dynamically
        var fullKey = hotkeyService?.FullScreenHotkeyText ?? "PrtSc";
        var regionKey = hotkeyService?.RegionHotkeyText ?? "Ctrl+PrtSc";
        var windowKey = hotkeyService?.ActiveWindowHotkeyText ?? "Alt+PrtSc";

        HotkeyInfoText.Inlines.Clear();
        HotkeyInfoText.Inlines.Add(new Run("Hotkeys:") { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        HotkeyInfoText.Inlines.Add(new LineBreak());
        HotkeyInfoText.Inlines.Add(new Run($"{fullKey} \u2014 Full screen  \u00B7  {regionKey} \u2014 Region  \u00B7  {windowKey} \u2014 Active window"));
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Choose screenshot save folder",
            SelectedPath = _settingsService.Settings.SaveFolder,
            ShowNewFolderButton = true
        };

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            FolderPath.Text = dialog.SelectedPath;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.SaveFolder = FolderPath.Text;
        _settingsService.Settings.StartWithWindows = AutoStartCheck.IsChecked ?? false;
        _settingsService.Save();
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
