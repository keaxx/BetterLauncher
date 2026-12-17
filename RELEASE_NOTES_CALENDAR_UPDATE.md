# Better Launcher — Calendar Update

## Highlights

This source update expands the Better app suite and adds five apps to the launcher experience.

### New apps

- **Better Calendar 1.0.0** — monthly calendar view, previous/next month navigation, a Today shortcut, event creation and deletion, and locally saved events. The calendar follows the first day of the week configured by the user's Windows region.
- **Better Tasks 1.0.0** — a simple task list with completion checkboxes, persistent local storage, selected-task deletion, and a Clear Finished action.
- **Better Focus 1.0.0** — configurable focus and break durations, start/pause, skip and reset controls, session counting, and an alert when a timed session ends.
- **Better Photos 1.0.0** — image viewing with open, previous/next, rotate, fit/100% controls, drag-and-drop opening, and common image formats.
- **Better Colors 1.0.0** — screen color picking, a color dialog, HEX/RGB/HSL values, copy buttons, and recently used colors.

### Launcher

- The ImGui launcher source reports version **5.6.0**.
- The launcher app catalog includes Better Calendar and the added app categories for Tasks, Colors, Photos, and Focus.
- The build script publishes the expanded 14-app payload alongside the launcher.
- Calendar artwork is included in the classic launcher assets and the ImGui launcher icon set.

### Existing app versions in this source package

| App | Version |
|---|---:|
| Better Notepad | 2.3.0 |
| Better Explorer | 1.4.0 |
| Better Calculator | 1.3.0 |
| Better Grid | 1.3.0 |
| Better Deck | 1.3.0 |
| Better Canvas | 2.0.1 |
| Better Clock | 1.0.0 |
| Better Converter | 1.0.0 |
| Better Passwords | 1.0.0 |
| Better Tasks | 1.0.0 |
| Better Colors | 1.0.0 |
| Better Photos | 1.0.0 |
| Better Focus | 1.0.0 |
| Better Calendar | 1.0.0 |

## Build

On Windows 10/11 x64, build the ImGui launcher and app payload using:

```powershell
cd BetterLauncher_ImGui
.\build.ps1
```

The build requires Visual Studio 2022 with the Desktop development with C++ workload, CMake, the .NET 8 SDK, and internet access on the first CMake configure.

## Publishing note

This file documents the contents of the supplied `BetterLauncher_with_calendar.zip` source package. A GitHub release should only be published after the source files have been committed and the Windows build has completed successfully. The updater release must include the generated `updates.txt` and every executable referenced by that manifest.
