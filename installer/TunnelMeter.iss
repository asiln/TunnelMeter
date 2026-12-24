; Inno Setup script. Build: ISCC /DAppVersion=1.0.0 /DSource=<publish folder> /O<output folder> installer\TunnelMeter.iss
[Setup]
AppId=TunnelMeter
AppName=TunnelMeter
AppVersion={#AppVersion}
AppPublisher=TunnelMeter contributors
AppPublisherURL=https://github.com/asiln/TunnelMeter
AppSupportURL=https://github.com/asiln/TunnelMeter/issues
DefaultDirName={autopf}\TunnelMeter
; Fixed folder: the sensor starts elevated, so it must not be in a folder that can be changed without admin rights.
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
LicenseFile=..\LICENSE
SetupIconFile=..\src\TunnelMeter.App\Assets\app.ico
UninstallDisplayIcon={app}\TunnelMeter.exe
OutputBaseFilename=TunnelMeter-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
UsedUserAreasWarning=no

[Tasks]
Name: autostart; Description: "Start TunnelMeter when I sign in"; Flags: checkedonce

[InstallDelete]
; Shortcut made by scripts/install.ps1
Type: files; Name: "{userprograms}\TunnelMeter.lnk"

[Files]
; First, because setup unpacks it early to stop a running copy.
Source: "..\scripts\sensor-task.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{commonprograms}\TunnelMeter"; Filename: "{app}\TunnelMeter.exe"

[Registry]
; Only removes the value on uninstall. It is written below as the signed-in user, who may not be the approving admin.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "TunnelMeter"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{sys}\reg.exe"; Parameters: "add HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v TunnelMeter /d ""\""{app}\TunnelMeter.exe\"" --background"" /f"; Tasks: autostart; Flags: runhidden runasoriginaluser
Filename: "{app}\TunnelMeter.exe"; Description: "Open TunnelMeter"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\sensor-task.ps1"" -Remove"; Flags: runhidden; RunOnceId: "SensorTask"

[Code]
var
  SensorFailed: Boolean;

function SensorTask(Script, Arguments: String): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -File "' + Script + '" ' + Arguments, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

// Files in use cannot be replaced, so stop a running copy before an upgrade.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  ExtractTemporaryFile('sensor-task.ps1');
  SensorTask(ExpandConstant('{tmp}\sensor-task.ps1'), '-Remove');
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
  SensorFailed := not SensorTask(ExpandConstant('{app}\sensor-task.ps1'), ExpandConstant('-AppFolder "{app}"'));
  if SensorFailed then
    SuppressibleMsgBox('The sensor could not be set up to start by itself. You can still turn on measuring from the Overview page each time you open TunnelMeter.', mbError, MB_OK, IDOK);
end;

function GetCustomSetupExitCode: Integer;
begin
  if SensorFailed then Result := 10 else Result := 0;
end;
