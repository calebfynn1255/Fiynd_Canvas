[Setup]
AppId={{8D6B5F2E-3A14-4C91-9B42-F17D9C0A1101}
AppName=Fiynd Canvas
AppVersion=1.0.0
AppPublisher=Fiynd
DefaultDirName={autopf}\Fiynd Canvas
DefaultGroupName=Fiynd Canvas
AllowNoIcons=yes
SetupIconFile=..\Assets\fiynd_canvas.ico
UninstallDisplayIcon={app}\FiyndCanvas.exe
OutputDir=..\dist
OutputBaseFilename=FiyndCanvasSetup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
AppMutex=WindowsOpenCanvas_SingleInstance_Mutex
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Start Fiynd Canvas automatically when Windows starts"; GroupDescription: "Startup:"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Fiynd Canvas"; Filename: "{app}\FiyndCanvas.exe"
Name: "{group}\Uninstall Fiynd Canvas"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Fiynd Canvas"; Filename: "{app}\FiyndCanvas.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "FiyndCanvas"; ValueData: """{app}\FiyndCanvas.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\FiyndCanvas.exe"; Description: "{cm:LaunchProgram,Fiynd Canvas}"; Flags: nowait postinstall skipifsilent shellexec
