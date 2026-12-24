#define MyAppName "RAW Selector"
#define MyAppVersion "0.9"
#define MyAppPublisher "RAW Selector"
#define MyAppExeName "RawSelector.exe"

[Setup]
AppId={{8F3C2A91-6B47-4E1D-9A70-2C5E8B14D6F0}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\RAW Selector
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
OutputDir=..\dist
OutputBaseFilename=RAW-Selector-0.9-setup
SetupIconFile=assets\raw-selector.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
WizardImageFile=assets\wizard.bmp
WizardSmallImageFile=assets\wizard-small.bmp
WizardImageStretch=yes
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
MinVersion=10.0
VersionInfoVersion=0.9.0.0
VersionInfoProductVersion=0.9.0.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription=Установка RAW Selector 0.9

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать значок на рабочем столе"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Запустить RAW Selector"; Flags: nowait postinstall skipifsilent
