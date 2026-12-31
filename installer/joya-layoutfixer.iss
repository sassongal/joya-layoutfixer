; Built by .github/workflows/release.yml:  iscc /DVersion=2.1.0 installer\joya-layoutfixer.iss
#ifndef Version
  #define Version "0.0.0"
#endif
#define Name "Joya-layoutfixer"

[Setup]
AppId={{7B0E2C54-6C1B-4D4C-9A57-2F6B5D1C8E31}
AppName={#Name}
AppVersion={#Version}
AppPublisher=JoyaTech
AppPublisherURL=https://github.com/sassongal/joya-layoutfixer
AppSupportURL=https://github.com/sassongal/joya-layoutfixer/issues
VersionInfoVersion={#Version}
; For the current user only: no administrator password, and the app never needs those rights
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#Name}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts\release
OutputBaseFilename={#Name}-Setup
SetupIconFile=..\src\LayoutFixer.App\app.ico
UninstallDisplayIcon={app}\{#Name}.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl"

[Files]
Source: "..\artifacts\selfcontained\{#Name}.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\data\ATTRIBUTION.md"; DestDir: "{app}"; DestName: "ATTRIBUTION.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#Name}"; Filename: "{app}\{#Name}.exe"; Parameters: "--window"

[Registry]
; The app itself writes this value when "start with Windows" is on; the uninstaller removes it
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#Name}"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#Name}.exe"; Parameters: "--window"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure StopApp;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#Name}.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopApp;
  Result := '';
end;

function InitializeUninstall: Boolean;
begin
  StopApp;
  Result := True;
end;
