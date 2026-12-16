@echo off
setlocal
cd /d "%~dp0"
echo === Better Explorer: build + installer ===

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK not found. Installing it with winget...
  winget install -e --id Microsoft.DotNet.SDK.8 --silent --accept-package-agreements --accept-source-agreements
  echo Please close and re-run this script so the new PATH is picked up.
  pause & exit /b 1
)

echo.
echo [1/2] Publishing single-file, self-contained exe (no .NET needed on target PCs)...
dotnet publish BetterExplorer\BetterExplorer.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=true -o publish
if errorlevel 1 ( echo Publish failed. & pause & exit /b 1 )
echo     -> %~dp0publish\BetterExplorer.exe  (portable, runs anywhere)

set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
  echo.
  echo Inno Setup not found. Installing it with winget...
  winget install -e --id JRSoftware.InnoSetup --silent --accept-package-agreements --accept-source-agreements
  set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
  if not exist "%ISCC%" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
)
if not exist "%ISCC%" (
  echo Could not find Inno Setup. The portable exe in "publish" still works fine.
  pause & exit /b 0
)

echo.
echo [2/2] Building installer...
"%ISCC%" installer\BetterExplorer.iss
if errorlevel 1 ( echo Installer build failed. & pause & exit /b 1 )
echo.
echo Done:  %~dp0dist\BetterExplorer-Setup.exe
pause
