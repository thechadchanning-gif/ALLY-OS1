; Per-user install: no admin rights, no system files or shell settings touched.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{7E2B5C4A-9D31-4F0B-A8C6-3B1F2D9E6A10}
AppName=ALLY OS
AppVersion={#AppVersion}
AppPublisher=ALLY OS
DefaultDirName={localappdata}\Programs\AllyOS
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableDirPage=no
DisableReadyPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
LicenseFile=LISANS.txt
OutputDir=..\dist
OutputBaseFilename=ALLY-OS-SETUP
SetupIconFile=..\src\AllyOS\app.ico
UninstallDisplayIcon={app}\AllyOS.exe
WizardImageFile=side.bmp
WizardSmallImageFile=small.bmp
#if Ver >= EncodeVer(6,6,0)
WizardStyle=modern dark
#else
WizardStyle=modern
#endif
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstüne kısayol oluştur"
Name: "autostart"; Description: "Windows açılışında ALLY OS'u başlat"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\ALLY OS"; Filename: "{app}\AllyOS.exe"
Name: "{autodesktop}\ALLY OS"; Filename: "{app}\AllyOS.exe"; Tasks: desktopicon; Check: not IsUpdate

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AllyOS"; ValueData: """{app}\AllyOS.exe"""; Tasks: autostart; Check: not IsUpdate; Flags: uninsdeletevalue
; Removed on uninstall even if only the app itself created it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "AllyOS"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\AllyOS.exe"; Description: "ALLY OS'u başlat"; Flags: nowait postinstall skipifsilent
; After an in-app update (silent) bring the app back.
Filename: "{app}\AllyOS.exe"; Flags: nowait; Check: IsUpdate

[UninstallRun]
Filename: "{app}\AllyOS.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreWindows"

[Code]
function IsUpdate: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/RELAUNCH') = 0 then Result := True;
end;
