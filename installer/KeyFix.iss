; KeyFix installer (Inno Setup 6)
#define MyAppName "KeyFix"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppPublisher "KeyFix contributors"
#define MyAppExeName "KeyFix.exe"
#define MyAppId "{{7F2B36A7-5B35-4C88-9A8E-3D2F8A6C41B2}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppComments=Offline keyboard-layout fixer for Persian and English
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts
OutputBaseFilename=KeyFix-Setup-{#MyAppVersion}
SetupIconFile=..\src\KeyFix.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
CloseApplications=yes
RestartApplications=no
LicenseFile=..\LICENSE
InfoBeforeFile=install-notes-fa.txt
AllowNoIcons=yes
UsePreviousAppDir=yes
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=KeyFix Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "ساخت آیکون روی دسکتاپ"; GroupDescription: "میان‌برهای اضافه:"; Flags: unchecked
Name: "autostart"; Description: "اجرای خودکار KeyFix هنگام ورود به ویندوز"; GroupDescription: "تنظیمات اجرا:"; Flags: checkedonce

[Files]
Source: "..\artifacts\publish\KeyFix.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.fa.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\*"; DestDir: "{app}\docs"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\artifacts\publish\assets\logo-512.png"; DestDir: "{app}\assets"; Flags: ignoreversion

[Icons]
Name: "{group}\KeyFix"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\راهنمای نصب"; Filename: "{app}\docs\INSTALL.fa.md"
Name: "{group}\حذف KeyFix"; Filename: "{uninstallexe}"
Name: "{autodesktop}\KeyFix"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "KeyFix"; ValueData: """{app}\{#MyAppExeName}"" --autostart"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "اجرای KeyFix"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; The uninstaller deletes the auto-start value in [Code] as well, even if it was
; created later from inside the app (not by this installer task).

[Code]
procedure StopKeyFix;
var
  ResultCode: Integer;
begin
  { KeyFix lives in the tray and has no normal main window to close on demand.
    Stop it before install/uninstall so its EXE is not locked and all files can be removed. }
  Exec(
    ExpandConstant('{sys}\taskkill.exe'),
    '/IM KeyFix.exe /F /T',
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode);
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    StopKeyFix;
end;

function InitializeUninstall(): Boolean;
begin
  StopKeyFix;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RemoveSettings: Boolean;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    { Remove the Run entry even when it was created from inside KeyFix. }
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'KeyFix');

    RemoveSettings := UninstallSilent;
    if not RemoveSettings then
    begin
      RemoveSettings := MsgBox(
        'آیا تنظیمات و گزارش‌های محلی KeyFix هم حذف شوند؟' + #13#10 +
        'این کار پوشه %APPDATA%\KeyFix را کامل پاک می‌کند.',
        mbConfirmation, MB_YESNO) = IDYES;
    end;

    if RemoveSettings then
      DelTree(ExpandConstant('{userappdata}\KeyFix'), True, True, True);
  end;
end;
