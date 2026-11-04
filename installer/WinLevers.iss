; Inno Setup script for the WinLevers installer. Built by scripts/Build-Release.ps1,
; which passes the version, the architecture and the published folder:
;
;   ISCC /DAppVersion=0.1.0 /DArch=x64 /DSourceDir=<publish folder> /DOutputDir=<dir> WinLevers.iss
;
; Installed for the whole machine, to Program Files, and asking for administrator
; rights once to do it. The app itself runs without them and asks only for a batch
; of machine-wide changes, through a short-lived helper that is the app's own exe
; started elevated. That exe and its DLLs must be where only administrators can
; change them: in a folder the user could write to, anything running as the user
; could swap a DLL and have it run as an administrator at the next prompt. The
; helper checks this and refuses to run from such a folder.
;
; Version 0.1.0 installed per user, to %LOCALAPPDATA%\Programs\WinLevers. An
; upgrade removes that copy and its shortcuts first, so one copy remains.
;
; The journal, snapshots, logs and settings live in %LOCALAPPDATA%\WinLevers,
; outside the install folder, and the uninstaller leaves them there. Removing
; the app must not remove the record of what it changed.

#ifndef AppVersion
  #error AppVersion is required, e.g. /DAppVersion=0.1.0
#endif
#ifndef Arch
  #error Arch is required: x64 or arm64
#endif
#ifndef SourceDir
  #error SourceDir is required: the dotnet publish output folder
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\release"
#endif

#define AppName "FlosForge WinLevers"
; File and folder names stay WinLevers: installed copies, links and release assets keep working.
#define AppFile "WinLevers"
#define AppExe "WinLevers.App.exe"

[Setup]
; Never change the AppId: it is how an upgrade finds the copy it replaces.
AppId={{6F1C2B7E-3D4A-4E8B-9A57-2C1D8E4F0B93}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=FlosForge (Dimitrios T)
AppPublisherURL=https://github.com/dimitriostzr/winlevers
AppSupportURL=https://github.com/dimitriostzr/winlevers
AppUpdatesURL=https://github.com/dimitriostzr/winlevers/releases
AppCopyright=Copyright (c) 2026 FlosForge (Dimitrios T)
VersionInfoVersion={#AppVersion}

PrivilegesRequired=admin
DefaultDirName={autopf}\{#AppFile}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE

#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
MinVersion=10.0.17763

SetupIconFile=..\src\WinLevers.App\Assets\WinLevers.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
CloseApplications=yes
; .winlevers profiles open in WinLevers.
ChangesAssociations=yes

OutputDir={#OutputDir}
; No version in the name, so releases/latest/download/<name> stays a stable link.
OutputBaseFilename={#AppFile}-win-{#Arch}-setup
Compression=lzma2/ultra64
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Shortcuts of the per-user 0.1.0, named before the product took its full name.
Type: files; Name: "{userprograms}\WinLevers.lnk"
Type: files; Name: "{userdesktop}\WinLevers.lnk"
; Files of an earlier version that this one no longer ships.
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; A profile someone sends opens in WinLevers, which shows it and changes
; nothing until it is applied. HKA is the machine's classes for this
; per-machine install.
Root: HKA; Subkey: "Software\Classes\.winlevers"; ValueType: string; ValueName: ""; ValueData: "WinLevers.Profile"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\WinLevers.Profile"; ValueType: string; ValueName: ""; ValueData: "WinLevers profile"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\WinLevers.Profile\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\WinLevers.Profile\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""

[Run]
; As the user who ran setup, not as the administrator setup runs as: the app
; itself never runs elevated unless asked to.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
// The per-user 0.1.0 registered its uninstaller under the user's own key.
// Removed quietly before this copy goes in, so the user is not left with two.
const
  PerUserKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F1C2B7E-3D4A-4E8B-9A57-2C1D8E4F0B93}_is1';

procedure RemovePerUserCopy();
var
  Uninstaller: String;
  Code: Integer;
begin
  if RegQueryStringValue(HKCU, PerUserKey, 'UninstallString', Uninstaller) then
  begin
    Uninstaller := RemoveQuotes(Uninstaller);
    if FileExists(Uninstaller) then
      Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    RemovePerUserCopy();
end;
