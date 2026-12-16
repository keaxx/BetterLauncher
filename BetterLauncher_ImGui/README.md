# Better Launcher — Dear ImGui edition

This is a native Windows desktop launcher built with **Dear ImGui + Win32 + DirectX 11**. It replaces the old Windows Forms presentation with a custom-drawn UI: rounded panels and cards, a compact sidebar, app search, install/open states, and a restrained dark palette.

## Build (Windows 10/11, x64)

Requirements:
- Visual Studio 2022 with **Desktop development with C++**
- CMake
- .NET 8 SDK (used to build the six Better apps)
- Internet access on the first CMake configure, to fetch Dear ImGui v1.91.9b

Run `build.ps1` from this folder in PowerShell. It builds the existing Better apps, compiles the native ImGui launcher, and places the launcher and its `payload` folder in `dist`.

Run `dist\BetterLauncher.exe`. Keep the `payload` folder beside the launcher; it contains the app executables the launcher installs into `%LOCALAPPDATA%\BetterLauncher\apps`.

## Notes
- Dear ImGui is fetched from its official upstream repository by CMake. The supplied RAR archive was password-protected and its source files could not be extracted in this environment.
- This edition keeps the launcher focused on app discovery and install/open actions. The existing WinForms launcher contains additional features (save-copy, detailed release notes, uninstall, and hash-based update checking) that are not yet ported.

## First start
- A loading screen runs the startup checks.
- The Terms of Service appear until accepted. Acceptance is stored in `%LOCALAPPDATA%\BetterLauncher\terms-accepted.txt`; delete that file to see them again.
- Edit `kTerms` in `main.cpp` to change the text, and raise `kTermsVersion` to ask users again.

## Publishing updates
1. Create a public GitHub repository for releases.
2. Put this line in `update-url.txt` (replace USER and REPO), then build and give people that build:
   `https://github.com/USER/REPO/releases/latest/download/updates.txt`
3. For a new release, raise `<Version>` in the app's `.csproj` and/or `kLauncherVersion` in `main.cpp`, then run:
   `.\build.ps1`
   `.\make-update.ps1 -BaseUrl https://github.com/USER/REPO/releases/latest/download`
4. Create a GitHub release and upload every file from the `release` folder.

Downloads are HTTPS only and checked against the SHA-256 in `updates.txt`. That catches broken files, but not someone who takes over your GitHub account, so protect it with two-factor login.
