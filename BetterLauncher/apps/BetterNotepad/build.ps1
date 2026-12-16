param([ValidateSet('Debug', 'Release', 'Installer')][string]$Target = 'Installer')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Install-Package($Id) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw "winget is missing. Install 'App Installer' from the Microsoft Store, then run again."
    }
    Write-Host "Installing $Id ..."
    winget install -e --id $Id --source winget --silent --accept-package-agreements --accept-source-agreements | Out-Host
}

function Find-Dotnet {
    $candidates = @((Get-Command dotnet -ErrorAction SilentlyContinue).Source, "$env:ProgramFiles\dotnet\dotnet.exe")
    foreach ($exe in $candidates) {
        if ($exe -and (Test-Path $exe)) {
            if (& $exe --list-sdks | Where-Object { [int]($_.Split('.')[0]) -ge 8 }) { return $exe }
        }
    }
}

function Find-Iscc {
    foreach ($root in ${env:ProgramFiles(x86)}, $env:ProgramFiles, "$env:LOCALAPPDATA\Programs") {
        foreach ($major in 6, 7) {
            $exe = "$root\Inno Setup $major\ISCC.exe"
            if (Test-Path $exe) { return $exe }
        }
    }
}

$dotnet = Find-Dotnet
if (-not $dotnet) {
    Install-Package 'Microsoft.DotNet.SDK.8'
    $dotnet = Find-Dotnet
    if (-not $dotnet) { throw '.NET SDK install did not finish. Restart VS Code and run again.' }
}

if ($Target -ne 'Installer') {
    & $dotnet build BetterNotepad.csproj -c $Target -p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    exit 0
}

& $dotnet publish BetterNotepad.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$iscc = Find-Iscc
if (-not $iscc) {
    Install-Package 'JRSoftware.InnoSetup'
    $iscc = Find-Iscc
    if (-not $iscc) { throw 'Inno Setup install did not finish. Run again.' }
}

& $iscc installer\BetterNotepad.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Write-Host "Done: $PSScriptRoot\dist\BetterNotepad-Setup.exe"
