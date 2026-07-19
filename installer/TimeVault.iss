; TimeVault Windows installer
; Build with Inno Setup 6 (ISCC.exe). Run publish first so ..\publish\TimeVault exists.

#define MyAppName "时光备份 TimeVault"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "MGHYGitHub"
#define MyAppExeName "TimeVault.exe"

[Setup]
AppId={{A73564B5-4EFD-4C1C-A6A4-1B4A0A768B74}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\TimeVault
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
OutputDir=..\installer-output
OutputBaseFilename=TimeVault-Setup-0.1.0
SetupIconFile=..\Assets\TimeVault.ico
UninstallDisplayIcon={app}\TimeVault.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DisableProgramGroupPage=yes

[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加选项："; Flags: unchecked

[Files]
Source: "..\publish\TimeVault\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNetDesktopRuntimeInstalled: Boolean;
var
  Versions: TArrayOfString;
begin
  Result := RegGetSubkeyNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Versions) and (GetArrayLength(Versions) > 0);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not IsDotNetDesktopRuntimeInstalled then
    MsgBox('此安装包需要 .NET 10 Desktop Runtime（Windows x64）。安装完成后，请从 Microsoft 官方网站安装 .NET 10 Desktop Runtime，再启动时光备份。', mbInformation, MB_OK);
end;
