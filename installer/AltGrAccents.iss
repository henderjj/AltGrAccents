; Inno Setup script. Run installer\build.ps1 rather than compiling this directly: it builds the program first.

#define AppName "Alt Gr Accents"
#define AppExe "AltGrAccents.exe"
#define AppSource "..\dist\app\" + AppExe
#define AppVersion RemoveFileExt(GetVersionNumbersString(AppSource))
#define AppUrl "https://github.com/henderjj/AltGrAccents"

[Setup]
; Identifies the program to Windows. Never change it, or updates will install alongside the old version.
AppId={{D218166D-6B5D-49E6-8CF4-1992E008C3B6}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=henderjj
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}

; For the current user only, so there is no administrator prompt.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0

; The [Code] section closes the running program itself.
CloseApplications=no

OutputDir=..\dist
OutputBaseFilename=AltGrAccents-Setup
SetupIconFile=..\src\AltGrAccents.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern dynamic
Compression=lzma2
SolidCompression=yes

[Tasks]
; Ticked already if the program starts with Windows now, so updating doesn't quietly change that.
Name: startup; Description: "Start with Windows"; Check: StartsWithWindows
Name: startup; Description: "Start with Windows"; Flags: unchecked; Check: not StartsWithWindows

[Files]
Source: "{#AppSource}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
; The same entry that "Start with Windows" in the tray menu uses.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AltGrAccents"; ValueData: """{app}\{#AppExe}"""; Tasks: startup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "AltGrAccents"; Flags: deletevalue; Tasks: not startup

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName} now"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunName = 'AltGrAccents';
  RunningMutex = 'Local\AltGrAccents';
  RuntimeUrl = 'https://dotnet.microsoft.com/download/dotnet/10.0';

{ The program that currently starts with Windows, or an empty string. }
function StartupProgram: String;
begin
  if not RegQueryStringValue(HKCU, RunKey, RunName, Result) then
    Result := '';
  Result := RemoveQuotes(Result);
end;

function StartsWithWindows: Boolean;
begin
  Result := StartupProgram <> '';
end;

function SettingsFolder: String;
begin
  Result := ExpandConstant('{userappdata}\AltGrAccents');
end;

function HasDesktopRuntime(const DotNetFolder: String): Boolean;
var
  Found: TFindRec;
begin
  Result := FindFirst(DotNetFolder + '\shared\Microsoft.WindowsDesktop.App\10.*', Found);
  if Result then
    FindClose(Found);
end;

function InitializeSetup: Boolean;
var
  Error: Integer;
begin
  Result := True;
  if HasDesktopRuntime(ExpandConstant('{commonpf64}\dotnet')) or
     HasDesktopRuntime(ExpandConstant('{commonpf64}\dotnet\x64')) then
    exit;
  if SuppressibleMsgBox('{#AppName} needs the .NET 10 Desktop Runtime (x64), which doesn''t seem to be on this PC.' + #13#10#13#10 +
    'Open Microsoft''s download page now? You can carry on with this installation either way.',
    mbConfirmation, MB_YESNO, IDNO) = IDYES then
    ShellExec('open', RuntimeUrl, '', '', SW_SHOWNORMAL, ewNoWait, Error);
end;

{ Asks the running program to exit. Version 1.0 doesn't understand the request, so the person has to close that one. }
function CloseRunningProgram: Boolean;
var
  Waited: Integer;
begin
  repeat
    if CheckForMutexes(RunningMutex) then
      PostBroadcastMessage(RegisterWindowMessage('AltGrAccents.Quit'), 0, 0);
    Waited := 0;
    while CheckForMutexes(RunningMutex) and (Waited < 3000) do
    begin
      Sleep(100);
      Waited := Waited + 100;
    end;
    Result := not CheckForMutexes(RunningMutex);
  until Result or
    (SuppressibleMsgBox('{#AppName} is still running.' + #13#10#13#10 +
      'Right-click its icon in the system tray (it may be behind the ^ arrow), choose Exit, then click Retry.',
      mbError, MB_RETRYCANCEL, IDCANCEL) = IDCANCEL);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseRunningProgram then
    Result := '{#AppName} is still running. Exit it from its icon in the system tray, then try again.';
end;

{ Version 1.0 had no installer and kept its settings beside the program. If that copy starts with Windows we know
  where it is, so bring its settings along. The old folder is left alone. }
procedure CopySettingsFromOldCopy;
var
  OldFolder, OldSettings, NewSettings: String;
begin
  if StartupProgram = '' then
    exit;
  OldFolder := ExtractFileDir(StartupProgram);
  OldSettings := OldFolder + '\AltGrAccents.txt';
  NewSettings := SettingsFolder + '\AltGrAccents.txt';
  if (CompareText(OldFolder, ExpandConstant('{app}')) <> 0) and FileExists(OldSettings) and not FileExists(NewSettings) then
    if ForceDirectories(SettingsFolder) and CopyFile(OldSettings, NewSettings, True) then
      Log('Copied settings from ' + OldSettings);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  { Before the start-up entry is changed to point here. }
  if CurStep = ssInstall then
    CopySettingsFromOldCopy;
end;

function InitializeUninstall: Boolean;
begin
  Result := CloseRunningProgram;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    { It may have been turned on from the tray menu after installing, so check rather than rely on the install log. }
    if CompareText(StartupProgram, ExpandConstant('{app}\{#AppExe}')) = 0 then
      RegDeleteValue(HKCU, RunKey, RunName);
  end
  else if (CurUninstallStep = usPostUninstall) and DirExists(SettingsFolder) then
    if SuppressibleMsgBox('Delete your {#AppName} settings and character lists too?' + #13#10#13#10 +
      'Choose No if you might install it again.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(SettingsFolder, True, True, True);
end;
