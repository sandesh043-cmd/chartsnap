# ChartSnap

A Windows screenshot and annotation tool built for my trading workflow.

I use it to capture a chart region, add a short explanation and copy the result into my notes. It runs from the system tray and keeps the capture and annotation workflow on the computer.

![ChartSnap annotation editor rendering a fictional chart](docs/screenshots/editor.png)

The editor above is rendered from the application's WPF view using a generated demonstration chart. It contains no trading account, positions or personal captures.

## Features

* Full-screen, active-window and region capture through global hotkeys.
* A frozen frame for region selection, including the pre-Ctrl capture path used to preserve chart hover details.
* Arrows, rectangles, labels, callouts and numbered annotations.
* Move, resize and rotate annotations, with undo for the most recently added item.
* Copy images using multiple Windows clipboard formats and save PNGs locally.

Primary shortcuts: `PrtSc` for the screen, `Alt + PrtSc` for a window and `Ctrl + PrtSc` for a region. `Esc` closes region selection or the editor. Other software can reserve these shortcuts; fallback handling is implemented in the hotkey service.

## Build

Requirements: Windows 10 or 11 and the .NET 8 SDK.

```powershell
git clone https://github.com/sandesh043-cmd/chartsnap.git
cd chartsnap
dotnet build ChartSnap.sln --configuration Release
dotnet run --project ChartSnap/ChartSnap.csproj --configuration Release
```

The app starts in the system tray. `build.bat` prepares a self-contained Windows build. The optional Inno Setup script is provided, but building or installing an installer is not required to inspect the project.

## How it works

C# and WPF provide the editor; Windows Forms supplies the tray integration. Win32/GDI handles capture, and explicit conversions keep screen pixels separate from WPF layout coordinates. The editor maintains matching annotation models and visuals, then renders the annotated canvas to an image. No third-party NuGet packages are required.

Settings are stored locally under `%AppData%/ChartSnap/settings.json`. Captures go to the folder selected by the user. Neither settings nor saved captures are included here.

## Limits and verification

The current capture path does not add a timestamp overlay. Undo is limited; there is no full undo/redo history. The app does not include blur or freehand drawing. Mixed-DPI capture, hotkey conflicts and clipboard behaviour should be checked on the target Windows setup.

The portfolio refresh preserves the established Ctrl + PrtSc behaviour. See [verification notes](VERIFICATION.md) for build and rendering checks and the remaining live desktop checks.

## AI assistance

Developed with AI assistance. I defined the capture workflow and iterated on it for my own use. The project demonstrates that implementation and its tradeoffs without a claim of writing every line manually.

## Reuse

Published for portfolio review. No open source licence is granted by this repository; contact the author before reusing substantial portions.
