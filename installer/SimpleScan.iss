; SimpleScan installer (Inno Setup 6).
; Installs machine-wide to C:\Program Files\SimpleScan, like the other apps.
; .NET and the Windows App SDK ship inside the app folder, so this is a file copy.
#ifndef BuildDir
  #define BuildDir "..\src\SimpleScan.WinUI\bin\x64\Release\net8.0-windows10.0.19041.0\win-x64"
#endif
#ifndef MyAppVersion
  #define MyAppVersion "1.1.0"
#endif
#ifndef OutName
  #define OutName "SimpleScan-v{#MyAppVersion}-installer-win-x64"
#endif

[Setup]
AppId={{2F6A1C74-9B3D-4C8E-9F52-6A0D1B7E4C31}
AppName=SimpleScan
AppVersion={#MyAppVersion}
AppVerName=SimpleScan {#MyAppVersion}
AppPublisher=Mohamed Elnaggar
AppPublisherURL=https://github.com/Star-Dust-0/SimpleScan
AppSupportURL=https://github.com/Star-Dust-0/SimpleScan/issues
DefaultDirName={autopf}\SimpleScan
DefaultGroupName=SimpleScan
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\installer-out
OutputBaseFilename={#OutName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=no
UninstallDisplayName=SimpleScan
UninstallDisplayIcon={app}\SimpleScan.exe
SetupIconFile={#BuildDir}\Assets\icon.ico

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Icons]
Name: "{group}\SimpleScan"; Filename: "{app}\SimpleScan.exe"
Name: "{group}\Uninstall SimpleScan"; Filename: "{uninstallexe}"
Name: "{autodesktop}\SimpleScan"; Filename: "{app}\SimpleScan.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SimpleScan.exe"; Description: "Open SimpleScan"; Flags: nowait postinstall skipifsilent

[Code]
procedure OpenInstinct(Sender: TObject);
var ErrorCode: Integer;
begin
  ShellExec('open', 'https://instinct.com', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;

procedure InitializeWizard;
var
  Credit: TNewStaticText;
begin
  Credit := TNewStaticText.Create(WizardForm);
  Credit.Parent := WizardForm;
  Credit.Caption := 'brought to you by Instinct';
  Credit.Left := ScaleX(12);
  Credit.Top := WizardForm.ClientHeight - ScaleY(33);
  Credit.Font.Color := clBlue;
  Credit.Cursor := crHand;
  Credit.OnClick := @OpenInstinct;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  { Close a running copy so the new files replace it cleanly. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM SimpleScan.exe', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
end;
