; WheelDesk installer (Inno Setup 6). Built by GitHub Actions:
;   iscc /DMyVersion=1.2.3 /DSourceExe=..\out\WheelDesk.exe installer\WheelDesk.iss
; Installs for the current user only, so no administrator prompt is needed.

#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\out\WheelDesk.exe"
#endif

[Setup]
AppId={{6E3B1F0A-8B57-4C1E-9F0D-5A7E2C4D9B31}
AppName=WheelDesk
AppVersion={#MyVersion}
AppVerName=WheelDesk {#MyVersion}
AppPublisher=WheelDesk
AppPublisherURL=https://github.com/anuranborah99-ui/WheelDesk
AppSupportURL=https://github.com/anuranborah99-ui/WheelDesk/issues
AppUpdatesURL=https://github.com/anuranborah99-ui/WheelDesk/releases
DefaultDirName={userpf}\WheelDesk
DefaultGroupName=WheelDesk
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=WheelDesk-Setup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\WheelDesk.exe
UninstallDisplayName=WheelDesk
LicenseFile=..\LICENSE
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
VersionInfoVersion={#MyVersion}
VersionInfoProductName=WheelDesk

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "startup"; Description: "Start WheelDesk when I sign in"; GroupDescription: "Startup:"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\WheelDesk"; Filename: "{app}\WheelDesk.exe"; Comment: "Use your MOZA R3 as mouse and keyboard"
Name: "{autodesktop}\WheelDesk"; Filename: "{app}\WheelDesk.exe"; Tasks: desktopicon

[Registry]
; same value the app writes for Settings › General › Start with Windows
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WheelDesk"; ValueData: """{app}\WheelDesk.exe"" --tray"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\WheelDesk.exe"; Description: "Start WheelDesk now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM WheelDesk.exe /F"; Flags: runhidden; RunOnceId: "StopWheelDesk"

[Code]
// close a running WheelDesk so its exe can be replaced
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM WheelDesk.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(400);
  Result := '';
end;

// a "Start with Windows" switched on inside the app also goes away on uninstall
// The administrator copy and its sign-in task can only be removed by an administrator, so Windows asks once.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if (CurUninstallStep = usUninstall) and FileExists(ExpandConstant('{commonpf64}\WheelDesk\WheelDesk.exe')) then
    ShellExec('runas', ExpandConstant('{app}\WheelDesk.exe'), '--admin-setup remove -', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WheelDesk');
end;
