# Better Notepad

Tabbed notepad that never loses your text: autosave to the file (atomic writes), drafts for untitled tabs,
full session restore, line numbers, find/replace, encoding + line-ending switching, dark/light theme.

1. Unzip, then in VS Code use File > Open Folder on `BetterNotepad`.
2. Press Ctrl+Shift+B. It installs the .NET 8 SDK and Inno Setup if missing (needs internet and winget), then builds x64 Release.
3. Run `dist\BetterNotepad-Setup.exe`.

F5 runs the app for debugging. Without VS Code: double-click `Build-Installer.bat`.
Data lives in `%AppData%\BetterNotepad` (settings.json, session.json, drafts\).
