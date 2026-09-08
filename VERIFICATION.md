# Portfolio verification

Checked 8 September 2026 on Windows with the installed .NET 8 SDK.

* The current application built successfully in Release as part of a separate rendering harness. No third-party NuGet packages were needed.
* The actual WPF annotation editor rendered a generated chart with a label, arrow, rectangle and numbered annotation. The resulting PNG was visually reviewed.
* The rendering harness did not start tray hooks, load personal settings, capture the desktop or change the installed application.
* Source and retained Git history were scanned for private paths, credentials and saved data. The outgoing files exclude captures and settings. The README image contains generated pixels only.

The build retains the existing WFAC010 high-DPI manifest warning. The established pre-Ctrl capture implementation was preserved. Global hotkeys, mixed-DPI monitors, hover preservation, clipboard pasting and installer behaviour were not retested in a live desktop session during this portfolio refresh.
