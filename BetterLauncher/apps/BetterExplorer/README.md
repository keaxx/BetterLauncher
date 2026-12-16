# Better Explorer

A fast, tabbed file explorer for Windows with a flat browser-style look (C# / .NET 8 / WinForms).

## Get the exe (3 ways)
1. **Visual Studio:** open `BetterExplorer.sln`, choose **Release + x64**, press Ctrl+Shift+B.
   Output: `BetterExplorer\bin\x64\Release\net8.0-windows\win-x64\BetterExplorer.exe`
   The build is self-contained, so no .NET runtime has to be installed.
2. **Installer:** double-click `Build-Installer.bat`. It publishes a single-file exe and builds
   `dist\BetterExplorer-Setup.exe` (installs Inno Setup via winget if missing). The installer adds a Start
   menu entry, optional desktop icon and an optional "Open in Better Explorer" folder right-click entry.
3. **Portable only:** `publish\BetterExplorer.exe` from step 2 runs from anywhere (USB stick, etc).

## Features
Tabs, folder tree, "This PC" drive view with free space, editable address bar, back/forward/up (incl.
mouse side buttons), recursive live search, auto-refresh, natural sorting, preview pane (images/text),
copy/cut/paste, drag & drop, recycle-bin delete, rename, new folder/file, ZIP compress/extract,
Send to, Run as administrator, Create shortcut, Properties, folder-size calculation, terminal/PowerShell
here, Recycle Bin open/empty, select all/none/invert, 5 view modes, dark + light theme.

Shortcuts: Ctrl+T/W/Tab tabs, Ctrl+L address, Ctrl+F search, F2 rename, F5 refresh, Del / Shift+Del,
Alt+Enter properties, Ctrl+Shift+N new folder, Ctrl+Shift+C copy path, Alt+Left/Right/Up.
