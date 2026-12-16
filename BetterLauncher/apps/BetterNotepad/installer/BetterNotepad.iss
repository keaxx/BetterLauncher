[Setup]
AppId={{7C1E5B2A-94D3-4F6B-A0C8-3E2D9B7F1A45}
AppName=Better Notepad
AppVersion=2.3.0
SetupIconFile=..\..\..\Assets\notepad.ico
DefaultDirName={autopf}\Better Notepad
DefaultGroupName=Better Notepad
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=BetterNotepad-Setup
UninstallDisplayIcon={app}\BetterNotepad.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop icon"
Name: "contextmenu"; Description: "Add ""Edit with Better Notepad"" to the file right-click menu"

[Files]
Source: "..\publish\BetterNotepad.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Better Notepad"; Filename: "{app}\BetterNotepad.exe"
Name: "{autodesktop}\Better Notepad"; Filename: "{app}\BetterNotepad.exe"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\*\shell\BetterNotepad"; ValueType: string; ValueData: "Edit with Better Notepad"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKA; Subkey: "Software\Classes\*\shell\BetterNotepad\command"; ValueType: string; ValueData: """{app}\BetterNotepad.exe"" ""%1"""; Tasks: contextmenu

[Run]
Filename: "{app}\BetterNotepad.exe"; Description: "Launch Better Notepad"; Flags: nowait postinstall skipifsilent
