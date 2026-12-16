$ErrorActionPreference = 'Stop'

function Stop-WithMessage([string]$Message) {
    Write-Host ""
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

$repoRoot = $PSScriptRoot
$buildScript = Join-Path $repoRoot 'BetterLauncher_ImGui\build.ps1'
$distFolder = Join-Path $repoRoot 'BetterLauncher_ImGui\dist'
$launcherSource = Join-Path $distFolder 'BetterLauncher.exe'
$payloadSource = Join-Path $distFolder 'payload'

Write-Host "[1/4] Checking build requirements..." -ForegroundColor Cyan

if (-not (Test-Path $buildScript)) {
    Stop-WithMessage "Could not find BetterLauncher_ImGui\build.ps1. Make sure this script is in the repository root."
}

if (-not (Get-Command cmake -ErrorAction SilentlyContinue)) {
    Stop-WithMessage "CMake was not found on PATH. Install CMake and make sure it is available in a new terminal."
}

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vswhere) {
    $vsInstall = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vsInstall) {
        Stop-WithMessage "Visual Studio C++ Build Tools were not found. Install Visual Studio 2022 Build Tools with the 'Desktop development with C++' workload. Visual Studio Code is not a substitute."
    }
} else {
    Write-Host "Note: vswhere.exe was not found. CMake will verify the C++ compiler during configuration." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "[2/4] Building launcher and app payloads..." -ForegroundColor Cyan
Push-Location $repoRoot
try {
    & $buildScript
    if ($LASTEXITCODE -ne 0) {
        Stop-WithMessage "The build script returned exit code $LASTEXITCODE."
    }
} finally {
    Pop-Location
}

if (-not (Test-Path $launcherSource)) {
    Stop-WithMessage "Build finished but dist\BetterLauncher.exe was not created."
}
if (-not (Test-Path $payloadSource)) {
    Stop-WithMessage "Build finished but the dist\payload folder was not created."
}

Write-Host ""
Write-Host "[3/4] Installing BetterLauncher..." -ForegroundColor Cyan

$installFolder = Join-Path $env:LOCALAPPDATA 'Programs\BetterLauncher'
New-Item -ItemType Directory -Force -Path $installFolder | Out-Null
Copy-Item -Path (Join-Path $distFolder '*') -Destination $installFolder -Recurse -Force

$installedLauncher = Join-Path $installFolder 'BetterLauncher.exe'
if (-not (Test-Path $installedLauncher)) {
    Stop-WithMessage "The launcher could not be copied to $installFolder."
}

Write-Host ""
Write-Host "[4/4] Creating shortcuts..." -ForegroundColor Cyan

$wsh = New-Object -ComObject WScript.Shell
$startMenuFolder = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\BetterLauncher'
New-Item -ItemType Directory -Force -Path $startMenuFolder | Out-Null

$shortcutPaths = @(
    (Join-Path $startMenuFolder 'BetterLauncher.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'BetterLauncher.lnk')
)

foreach ($shortcutPath in $shortcutPaths) {
    $shortcut = $wsh.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $installedLauncher
    $shortcut.WorkingDirectory = $installFolder
    $shortcut.Description = 'Launch BetterLauncher'
    $shortcut.IconLocation = "$installedLauncher,0"
    $shortcut.Save()
}

Write-Host ""
Write-Host "BetterLauncher was installed successfully!" -ForegroundColor Green
Write-Host "Install location: $installFolder"
Write-Host "Shortcuts created: Start Menu and Desktop"
Write-Host ""
Write-Host "Starting BetterLauncher..." -ForegroundColor Cyan
Start-Process -FilePath $installedLauncher -WorkingDirectory $installFolder
