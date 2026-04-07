# ChartSnap

A Windows desktop screenshot tool that lives in the system tray and lets you capture, annotate, and share screenshots in seconds. Triggered entirely by global hotkeys, no menus to dig through, no cloud upload step.

## Why I built this

The Windows Snipping Tool is too basic for the way I work. I wanted to capture a region, slap an arrow and a label on it, and have the result land on my clipboard ready to paste into Slack, Discord, or a document, all without breaking flow. Existing tools either pushed me toward a paid subscription, uploaded my screenshots to a third party server, or made me click through three menus before I could draw a single arrow. So I built my own.

## Features

* **Three capture modes triggered by global hotkeys**
  * Full screen (PrtSc)
  * Active window (Alt + PrtSc)
  * Region select with drag to select overlay (Ctrl + PrtSc)
* **Multi monitor aware** with per monitor DPI handling, so capture works correctly across mixed DPI setups (laptop plus external 4K, for example)
* **Annotation editor** that opens immediately after capture with seven tools
  * Pointer (select, move, resize, rotate)
  * Arrow
  * Rectangle
  * Speech bubble with repositionable arrow tip
  * Numbered arrow (auto incrementing labels)
  * Text box with inline editing
  * Counter (auto incrementing number badge)
* **Color picker** with five swatches, font family and font size selection
* **Move, resize, rotate** any annotation, undo the last one with Ctrl + Z, delete with the Delete key
* **Multi format clipboard write** so the annotated image pastes correctly into Discord, WhatsApp, Slack, Word, and email clients (Windows DIB plus PNG plus FileDrop)
* **Auto save to disk** in a configurable folder, with a timestamp overlay baked into every capture
* **System tray icon** with quick access to settings, the save folder, and quit
* **Auto start with Windows** via a startup shortcut, optional and toggleable in settings
* **Pitch black dark theme** throughout the editor
* **Single instance enforcement** via a named mutex, so a second launch reuses the running tray app
* **Hotkey conflict fallbacks** that automatically switch to Ctrl + Shift + F and Ctrl + Shift + W if the primary keys are already taken

## Tech stack

| Layer | Choice |
|---|---|
| Language | C# 12 on .NET 8 |
| UI | WPF (Windows Presentation Foundation) |
| Tray icon and folder picker | Windows Forms (NotifyIcon, FolderBrowserDialog) |
| Screen capture | Win32 GDI BitBlt via P/Invoke |
| Clipboard | Win32 multi format (DIB plus PNG plus FileDrop) |
| DPI awareness | PerMonitorV2 via app.manifest plus SetWindowPos |
| Settings storage | JSON file in `%AppData%\ChartSnap\settings.json` |
| Auto start | Windows startup folder shortcut |
| Installer | Inno Setup |
| External NuGet packages | None. Zero third party runtime dependencies. |

The whole application is one C# project. No MVVM framework, no reactive library, no DI container, no ORM. Direct WPF code behind for the annotation engine, plain Win32 P/Invoke for everything that needs physical pixels.

## Project structure

```
ChartSnap/
|-- ChartSnap.sln
|-- build.bat                          Release build script
|-- installer.iss                      Inno Setup script
`-- ChartSnap/
    |-- ChartSnap.csproj
    |-- App.xaml / App.xaml.cs         Tray icon, hotkey wiring, capture pipeline
    |-- app.manifest                   PerMonitorV2 DPI awareness
    |-- Resources/
    |   `-- app.ico                    App icon
    |-- Models/
    |   |-- Annotation.cs              Annotation base class plus six derived types
    |   `-- AppSettings.cs             Settings POCO
    |-- Helpers/
    |   |-- ClipboardHelper.cs         Multi format clipboard write
    |   |-- IconGenerator.cs           Programmatic icon generator (legacy)
    |   `-- NativeMethods.cs           Win32 P/Invoke declarations
    |-- Services/
    |   |-- HotkeyService.cs           Global hotkey registration with fallbacks
    |   |-- ScreenCaptureService.cs    BitBlt capture (full screen, window, region)
    |   |-- SettingsService.cs         Load and save settings, auto start, file naming
    |   `-- TimestampService.cs        Renders date and time overlay onto captures
    `-- Views/
        |-- AnnotationWindow           Editor UI plus annotation engine
        |-- RegionSelectWindow         Full screen drag to select overlay
        `-- SettingsWindow             Settings dialog
```

## Build and run

### Prerequisites

* Windows 10 or 11, x64
* .NET 8 SDK ([https://dotnet.microsoft.com/download](https://dotnet.microsoft.com/download))

### Build from source

```
git clone https://github.com/sandesh043-cmd/chartsnap.git
cd chartsnap
dotnet build --configuration Release
```

### Run from source

```
dotnet run --project ChartSnap/ChartSnap.csproj --configuration Release
```

The app starts minimized to the system tray. Look for the camera icon, right click for menu options, and press PrtSc to take your first screenshot.

### Build a self contained portable EXE

```
build.bat
```

This produces `publish\ChartSnap.exe`, a single file roughly 160 MB containing the .NET 8 runtime, ready to copy to any Windows machine without installing the SDK first.

### Build a Windows installer

Install Inno Setup from `https://jrsoftware.org/isinfo.php`, then run

```
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer.iss
```

The installer drops in `installer_output\ChartSnap_Setup.exe`.

## Settings

All configuration lives in `%AppData%\ChartSnap\settings.json` and is editable through the Settings dialog in the tray menu.

* Save folder (default: `%USERPROFILE%\Pictures\Screenshots\`)
* Start with Windows (toggles a shortcut in the Windows startup folder)

## Known limitations

* Undo only covers the most recently added annotation. There is no full undo history or redo.
* The timestamp overlay is always applied. There is no setting to turn it off.
* No crop, blur, or freehand pen tool yet.
* Save errors are silently swallowed. If the save folder is deleted while the app is running, the file save will fail without a notification.

## Built with Claude

I used Claude as a development partner throughout this project. Architecture choices like the parallel list pattern for annotations, the Win32 versus WPF split for DPI handling, and the multi format clipboard strategy were all worked out in conversation. Every line in the repository was written and reviewed by me. Working with an AI pair turned what would have been a multi week side project into a few focused evenings.

## License

This project is released for portfolio and reference purposes. Feel free to read the code and borrow ideas.
