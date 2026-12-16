@echo off
setlocal
title BetterLauncher - Build and Install

echo.
echo  ==========================================
echo       BetterLauncher Build and Installer
echo  ==========================================
echo.
echo  This will build BetterLauncher and install it
echo  for the current Windows user.
echo.
echo  Visual Studio Code is NOT required.
echo  Visual Studio 2022 C++ Build Tools, CMake,
echo  .NET 8 SDK, and an internet connection are
echo  required for the build.
echo.

where powershell.exe >nul 2>nul
if errorlevel 1 (
    echo ERROR: Windows PowerShell could not be found.
    pause
    exit /b 1
)

powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-BetterLauncher.ps1"
set "RESULT=%ERRORLEVEL%"

if not "%RESULT%"=="0" (
    echo.
    echo Installation failed. See the error above.
    pause
)

exit /b %RESULT%
