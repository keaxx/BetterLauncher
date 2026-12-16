# Better Launcher

A native Windows launcher for the Better app suite, with a modern Dear ImGui interface.

<p align="center">
  <strong>Discover, install, update, and launch your Better apps from one place.</strong>
</p>

## Overview

Better Launcher brings the Better desktop apps together in a single Windows application. The repository includes the original launcher and a newer native **Dear ImGui** edition.

### Better apps

- **Better Notepad** — tabbed text editing, autosave, and session restore.
- **Better Explorer** — a custom file-explorer experience.
- **Better Calculator** — a dedicated calculator app.
- **Better Grid** — spreadsheet-style work.
- **Better Deck** — presentation creation.
- **Better Canvas** — a photo-editing app.

## ImGui Edition

The current native launcher is in [`BetterLauncher_ImGui/`](BetterLauncher_ImGui/).

- Native Windows desktop application
- Dear ImGui with Win32 and DirectX 11
- Dark interface with rounded panels and cards
- Sidebar navigation and app search
- Install/open states for the Better apps
- Startup loading screen and first-run Terms of Service
- Automatic update checks for the launcher and installed apps

The original launcher source remains available in [`BetterLauncher/`](BetterLauncher/).

## Build and install

**Target:** Windows 10/11, x64.

### One-click build and install

Run [`Install-BetterLauncher.bat`](Install-BetterLauncher.bat) from the repository root. It runs the build, installs the launcher and its app payload under `%LOCALAPPDATA%\Programs\BetterLauncher`, creates Start Menu and Desktop shortcuts, and starts the launcher.

Visual Studio Code is not required. The native C++ build still requires Visual Studio 2022 Build Tools with **Desktop development with C++**, CMake, the .NET 8 SDK, and internet access for the first CMake configure. The script checks for the build tools and reports missing requirements.

### Requirements

- Visual Studio 2022 Build Tools with **Desktop development with C++**
- CMake
- .NET 8 SDK
- Internet access for the first CMake configure (Dear ImGui is fetched from its official upstream repository)

### Manual build

1. Open PowerShell.
2. Change to the `BetterLauncher_ImGui` directory.
3. Run:

   ```powershell
   .\build.ps1
   ```

4. Start `dist\BetterLauncher.exe`.

Keep the generated `payload` directory beside `BetterLauncher.exe`. It contains the app executables used by the launcher. Installed apps are placed under `%LOCALAPPDATA%\BetterLauncher\apps`.

For the original launcher, open the `BetterLauncher` directory in Visual Studio Code and use **Ctrl+Shift+B** (the first build may need internet access).

## Automatic updates

The ImGui edition checks the latest GitHub release for `updates.txt` and uses its update manifest to update the launcher and installed apps. Downloads use HTTPS and are checked against the SHA-256 values in the manifest.

### Publishing an update

1. Increase the relevant app's `<Version>` in its project file. For launcher changes, update `kLauncherVersion` in `BetterLauncher_ImGui/main.cpp`.
2. Build the project with `build.ps1`.
3. Run `make-update.ps1` from `BetterLauncher_ImGui`.
4. Create a GitHub release and upload every file generated in the `release` folder.
5. Publish it as the latest release (not a draft or pre-release). The `Publish updater assets` GitHub Actions workflow then builds the launcher and apps, generates `updates.txt` with SHA-256 hashes, and attaches the manifest plus executable downloads to that release. For an already-published release, run the workflow manually from **Actions → Publish updater assets → Run workflow** and enter its tag (the current release tag is `New`).

A latest release without `updates.txt` will not provide automatic updates.

## First launch and Terms of Service

The ImGui edition shows its Terms of Service until accepted. The acceptance record is stored at:

```text
%LOCALAPPDATA%\BetterLauncher\terms-accepted.txt
```

The ToS text and version are maintained in `BetterLauncher_ImGui/main.cpp`.

## Repository layout

```text
BetterLauncher/
├── BetterLauncher/          # Original launcher and Better app source
├── BetterLauncher_ImGui/    # Native Dear ImGui launcher
├── Install-BetterLauncher.bat
├── Install-BetterLauncher.ps1
└── START_HERE.txt           # Quick-start instructions
```

## Technology

- C++17
- Dear ImGui
- Win32 API
- DirectX 11
- CMake
- PowerShell
- .NET 8 for building the Better apps

## Security note

Only download releases from the official repository. Keep your GitHub account protected with two-factor authentication, especially if you publish update manifests used by installed launchers.

## License

No license file is currently included in this repository. Unless a license is added, all rights remain with the copyright holder; do not assume the source is licensed for redistribution or modification.
