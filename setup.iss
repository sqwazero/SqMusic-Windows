[Setup]
AppId={{3B3E8DDA-934B-49BA-B603-A10AC17A2E49}
AppName=Sq Music
AppVersion=3.4.0
AppPublisher=Sq Music
DefaultDirName={localappdata}\Programs\Sq Music
DefaultGroupName=Sq Music
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
OutputDir=dist
OutputBaseFilename=SqMusic-Setup-3.4.0
Compression=lzma2/fast
SolidCompression=no
WizardStyle=modern
SetupIconFile=Assets\SqMusic.ico
UninstallDisplayIcon={app}\SqMusic.exe
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "publish\SqMusic.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Sq Music"; Filename: "{app}\SqMusic.exe"
Name: "{autodesktop}\Sq Music"; Filename: "{app}\SqMusic.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Sq Music"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe\shell\open\command"; ValueType: string; ValueData: """{app}\SqMusic.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe\SupportedTypes"; ValueType: string; ValueName: ".mp3"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe\SupportedTypes"; ValueType: string; ValueName: ".wav"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe\SupportedTypes"; ValueType: string; ValueName: ".flac"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\SqMusic.exe\SupportedTypes"; ValueType: string; ValueName: ".m4a"; ValueData: ""

[Run]
Filename: "{app}\SqMusic.exe"; Description: "{cm:LaunchProgram,Sq Music}"; Flags: nowait postinstall skipifsilent
