; Inno Setup 6.3+ script. Build with Build-Installer.bat (publishes first).
#define AppName "Better Explorer"
#define AppExe  "BetterExplorer.exe"

[Setup]
AppId={{8A5E6C52-4C1B-4B7E-9E55-3F6A1D2B7C10}
AppName={#AppName}
AppVersion=1.4.0
SetupIconFile=..\..\..\Assets\explorer.ico
AppPublisher=Better Explorer
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=BetterExplorer-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayName={#AppName}
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "ctxmenu"; Description: "Add ""Open in Better Explorer"" to the folder right-click menu"; GroupDescription: "Integration:"

[Files]
; The published exe is self-contained: it already contains the .NET runtime.
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\Directory\shell\BetterExplorer"; ValueType: string; ValueName: ""; ValueData: "Open in Better Explorer"; Tasks: ctxmenu; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Directory\shell\BetterExplorer\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: ctxmenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\BetterExplorer"; ValueType: string; ValueName: ""; ValueData: "Open in Better Explorer"; Tasks: ctxmenu; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\BetterExplorer\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%V"""; Tasks: ctxmenu

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
