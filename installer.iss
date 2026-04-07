[Setup]
AppName=ChartSnap
AppVersion=1.0.0
AppPublisher=ChartSnap
DefaultDirName={autopf}\ChartSnap
DefaultGroupName=ChartSnap
OutputDir=installer_output
OutputBaseFilename=ChartSnap_Setup
Compression=lzma2/ultra64
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\ChartSnap.exe
SetupIconFile=ChartSnap\Resources\app.ico
WizardStyle=modern

[Files]
Source: "publish\ChartSnap.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ChartSnap"; Filename: "{app}\ChartSnap.exe"
Name: "{group}\Uninstall ChartSnap"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ChartSnap"; Filename: "{app}\ChartSnap.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional options:"

[Run]
Filename: "{app}\ChartSnap.exe"; Description: "Launch ChartSnap"; Flags: nowait postinstall skipifsilent
