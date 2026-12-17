$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Find-Dotnet {
    foreach ($exe in @((Get-Command dotnet -ErrorAction SilentlyContinue).Source, "$env:ProgramFiles\dotnet\dotnet.exe")) {
        if ($exe -and (Test-Path $exe) -and (& $exe --list-sdks | Where-Object { [int]($_.Split('.')[0]) -ge 8 })) { return $exe }
    }
}

$dotnet = Find-Dotnet
if (-not $dotnet) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { throw 'Install the .NET 8 SDK, then run again.' }
    winget install -e --id Microsoft.DotNet.SDK.8 --source winget --accept-package-agreements --accept-source-agreements | Out-Host
    $dotnet = Find-Dotnet
    if (-not $dotnet) { throw '.NET SDK not found. Restart VS Code and run again.' }
}

function Publish($project, $platform, $out) {
    & $dotnet publish $project -c Release -r win-x64 --self-contained true "-p:Platform=$platform" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $out
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $project" }
}

Publish 'apps\BetterNotepad\BetterNotepad.csproj' 'x64' 'payload'
Publish 'apps\BetterExplorer\BetterExplorer\BetterExplorer.csproj' 'x64' 'payload'
Publish 'apps\BetterCalculator\BetterCalculator.csproj' 'x64' 'payload'
Publish 'apps\BetterGrid\BetterGrid.csproj' 'x64' 'payload'
Publish 'apps\BetterDeck\BetterDeck.csproj' 'x64' 'payload'
Publish 'apps\BetterCanvas\BetterCanvas.csproj' 'x64' 'payload'
Publish 'apps\BetterClock\BetterClock.csproj' 'x64' 'payload'
Publish 'apps\BetterConverter\BetterConverter.csproj' 'x64' 'payload'
Publish 'apps\BetterPasswords\BetterPasswords.csproj' 'x64' 'payload'
Publish 'apps\BetterTasks\BetterTasks.csproj' 'x64' 'payload'
Publish 'apps\BetterColors\BetterColors.csproj' 'x64' 'payload'
Publish 'apps\BetterPhotos\BetterPhotos.csproj' 'x64' 'payload'
Publish 'apps\BetterFocus\BetterFocus.csproj' 'x64' 'payload'
Publish 'apps\BetterCalendar\BetterCalendar.csproj' 'x64' 'payload'
Publish 'Launcher\BetterLauncher.csproj' 'AnyCPU' 'dist'
Write-Host "Done: $PSScriptRoot\dist\BetterLauncher.exe"
