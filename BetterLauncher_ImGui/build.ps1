$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$root = Resolve-Path "..\BetterLauncher"
# Build the six Better apps as self-contained Windows executables.
& "$root\build.ps1"
if ($LASTEXITCODE -ne 0) { throw "App payload build failed." }
cmake -S . -B build -A x64
if ($LASTEXITCODE -ne 0) { throw "CMake configure failed. Install Visual Studio 2022 C++ tools and CMake." }
cmake --build build --config Release
if ($LASTEXITCODE -ne 0) { throw "Native ImGui launcher build failed." }
$out = Join-Path $PSScriptRoot "dist"
New-Item -ItemType Directory -Force $out | Out-Null
$payloadOut = Join-Path $out "payload"
if (Test-Path $payloadOut) { Remove-Item $payloadOut -Recurse -Force }
Copy-Item "$root\payload" $payloadOut -Recurse -Force
Copy-Item "$PSScriptRoot\update-url.txt" $out -Force
Copy-Item "$PSScriptRoot\build\Release\BetterLauncher.exe" $out -Force
Write-Host "Built: $out\BetterLauncher.exe"
