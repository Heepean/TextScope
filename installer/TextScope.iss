; TextScope 1.0.0 — Inno Setup 6 script
; Build:  tools\installer.ps1  (or ISCC.exe installer\TextScope.iss)
; Output: dist\TextScope-1.0.0-x64-Setup.exe
; Per-user installation: no administrator rights are required.

#define AppName "TextScope"
#define AppVersion "1.0.0"
#define AppPublisher "TextScope"
#define AppExe "TextScope.exe"
#define ProjectRoot ".."

[Setup]
AppId={{8E4C1F2A-7B3D-4C55-9A21-5F0D2B7C4E11}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=Copyright (c) 2026 TextScope
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} text analyser installer
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#ProjectRoot}\dist
OutputBaseFilename={#AppName}-{#AppVersion}-x64-Setup
SetupIconFile={#ProjectRoot}\src\TextScope.App\Resources\TextScope.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile={#ProjectRoot}\LICENSE
ShowLanguageDialog=auto

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[CustomMessages]
russian.CreateDesktopIcon=Создать ярлык на рабочем столе
ukrainian.CreateDesktopIcon=Створити ярлик на робочому столі

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; The publish folder must exist: run tools\publish.ps1 first.
Source: "{#ProjectRoot}\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ProjectRoot}\README.md"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "{#ProjectRoot}\LICENSES-THIRD-PARTY.md"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "{#ProjectRoot}\docs\NATIVE_API_SPEC.md"; DestDir: "{app}\docs"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; Self-check of the native engine after installation (silent mode only).
Filename: "{app}\{#AppExe}"; Parameters: "--selftest"; Flags: runhidden waituntilterminated; StatusMsg: "TextScope self test..."; Check: IsSilentInstall

[UninstallDelete]
Type: filesandordirs; Name: "{app}\docs"

[Code]
function IsSilentInstall(): Boolean;
begin
  Result := WizardSilent();
end;

{ The application stores user data in %LocalAppData%\TextScope and an uninstaller must not
  remove it: the history and settings survive an upgrade or a reinstall. }
