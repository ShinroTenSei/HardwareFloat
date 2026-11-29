[Setup]
AppId={{D98153A7-DA7D-4256-9B20-9EC59270770C}
AppName=HardwareFloat
AppVersion={#AppVersion}
DefaultDirName={autopf}\HardwareFloat
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\HardwareFloat.exe
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.17763
PrivilegesRequired=admin
SetupLogging=yes
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir=dist
OutputBaseFilename=HardwareFloat-Setup-{#AppVersion}-x64

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "installer\ChineseSimplified.isl"

[CustomMessages]
en.PawnIO=Install the signed PawnIO driver for CPU temperature (Windows default location)
zh.PawnIO=安装官方签名版 PawnIO 测温驱动（使用 Windows 默认位置）
en.PawnFailed=HardwareFloat was installed. PawnIO setup exited with code %1. CPU temperature may be unavailable until PawnIO is installed.
zh.PawnFailed=HardwareFloat 已安装。PawnIO 返回错误代码 %1，安装驱动后才能读取 CPU 温度。
en.Launch=Open HardwareFloat
zh.Launch=打开 HardwareFloat

[Tasks]
Name: "pawnio"; Description: "{cm:PawnIO}"; Flags: unchecked; Check: not PawnIOInstalled
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "HardwareFloat.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "HardwareFloat.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "lib\*.dll"; DestDir: "{app}\lib"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "docs\hardwarefloat-preview.png"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "docs\hardwarefloat-compact.png"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "docs\hardwarefloat-tray-icon.png"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "installer\PawnIO_setup.exe"; Flags: dontcopy

[Icons]
Name: "{commonprograms}\HardwareFloat"; Filename: "{app}\HardwareFloat.exe"
Name: "{commondesktop}\HardwareFloat"; Filename: "{app}\HardwareFloat.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\HardwareFloat.exe"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
var
  DriverRestart: Boolean;

function PawnIOInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\PawnIO') and
            RegValueExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO', 'InstallLocation');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if (CurStep <> ssPostInstall) or not WizardIsTaskSelected('pawnio') or PawnIOInstalled then
    exit;

  ExtractTemporaryFile('PawnIO_setup.exe');
  if Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) then
  begin
    DriverRestart := Code = 3010;
    if (Code = 0) or DriverRestart then
      exit;
  end;
  SuppressibleMsgBox(FmtMessage(CustomMessage('PawnFailed'), [IntToStr(Code)]), mbInformation, MB_OK, IDOK);
end;

function NeedRestart: Boolean;
begin
  Result := DriverRestart;
end;
