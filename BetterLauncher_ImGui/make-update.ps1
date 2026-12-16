# Collects the files for a release and writes updates.txt. Run build.ps1 first.
param([string]$BaseUrl = "https://github.com/keaxx/BetterLauncher/releases/latest/download")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$BaseUrl = $BaseUrl.TrimEnd('/')
$out = Join-Path $PSScriptRoot "release"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

$lines = @()
function Add-Entry($name, $version, $path) {
    Copy-Item $path $out
    $file = Split-Path $path -Leaf
    $hash = (Get-FileHash $path -Algorithm SHA256).Hash.ToLower()
    $script:lines += "$name|$version|$BaseUrl/$file|$hash"
}

$match = Select-String -Path main.cpp -Pattern 'kLauncherVersion = "([^"]+)"'
Add-Entry "launcher" $match.Matches[0].Groups[1].Value (Resolve-Path "dist\BetterLauncher.exe").Path
foreach ($exe in Get-ChildItem "dist\payload\*.exe") {
    Add-Entry $exe.Name $exe.VersionInfo.FileVersion $exe.FullName
}
$lines | Set-Content (Join-Path $out "updates.txt") -Encoding ascii
Write-Host "Upload everything in $out to your release."
