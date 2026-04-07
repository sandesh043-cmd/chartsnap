using System;
using System.IO;
using System.Text.Json;
using ChartSnap.Models;
using Microsoft.Win32;

namespace ChartSnap.Services;

public class SettingsService
{
    private static readonly string AppDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChartSnap");
    private static readonly string SettingsFile = Path.Combine(AppDataFolder, "settings.json");
    private const string RegistryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "ChartSnap";

    public AppSettings Settings { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile);
                Settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            Settings = new AppSettings();
        }

        if (string.IsNullOrWhiteSpace(Settings.SaveFolder))
        {
            Settings.SaveFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        }

        Directory.CreateDirectory(Settings.SaveFolder);
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFile, json);
            UpdateAutoStart();
        }
        catch
        {
            // Silently fail - not critical
        }
    }

    private void UpdateAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryKey, true);
            if (key == null) return;

            if (Settings.StartWithWindows)
            {
                var exePath = Environment.ProcessPath ?? "";
                if (!string.IsNullOrEmpty(exePath))
                    key.SetValue(AppName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
        }
        catch
        {
            // Registry access may fail - not critical
        }
    }

    public string GetNextFilePath()
    {
        Directory.CreateDirectory(Settings.SaveFolder);
        var filename = $"ChartSnap_{DateTime.Now:yyyyMMdd_HHmmss}.png";
        return Path.Combine(Settings.SaveFolder, filename);
    }
}
