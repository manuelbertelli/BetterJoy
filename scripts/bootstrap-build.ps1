# Bootstrap build for the Better-BetterJoy fork.
# Reproduces the baseline build without Visual Studio/MSVC:
#   - native hidapi.dll (x86/x64) are taken from the official d3xMachina release zip
#   - native ViGEmClient.dll (x86/x64) are extracted from the ViGEm.NET fork's git history
#     (commit 5667618^ in thirdparty/ViGEm.NET still carries the committed binaries)
#   - the two local NuGet feeds (ViGEm.NET, WindowsInput) are built with dotnet
# Usage: pwsh -File scripts/bootstrap-build.ps1 [-Configuration Release]

param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

# Prefer the git on PATH; fall back to the machine-wide install.
$git = (Get-Command git -ErrorAction SilentlyContinue).Source
if (-not $git) { $git = 'C:\Program Files\Git\cmd\git.exe' }
if (-not (Test-Path $git)) { throw 'git not found; install Git for Windows first.' }

# Prefer the user-local SDK installed by dotnet-install; fall back to PATH.
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction Stop).Source }

$releaseZip = Join-Path $env:TEMP 'BetterJoy-release.zip'

function Ensure-HidApiDlls {
    $win32 = 'thirdparty\hidapi\windows\Win32\Release\hidapi.dll'
    $x64   = 'thirdparty\hidapi\windows\x64\Release\hidapi.dll'
    if ((Test-Path $win32) -and (Test-Path $x64)) { return }
    if (-not (Test-Path $releaseZip)) {
        Invoke-WebRequest 'https://github.com/d3xMachina/BetterJoy/releases/download/v8.5.0a/BetterJoy.zip' -OutFile $releaseZip
    }
    $extract = Join-Path $env:TEMP 'BetterJoy-release'
    Expand-Archive $releaseZip -DestinationPath $extract -Force
    New-Item -ItemType Directory -Force -Path (Split-Path $win32), (Split-Path $x64) | Out-Null
    Copy-Item (Join-Path $extract 'x86\hidapi.dll') $win32 -Force
    Copy-Item (Join-Path $extract 'x64\hidapi.dll') $x64 -Force
    Write-Host 'hidapi.dll (x86/x64) provisioned from the official v8.5.0a release zip.'
}

function Ensure-ViGEmNativeDlls {
    $x86 = 'thirdparty\ViGEm.NET\ViGEmClientNative\bin\release\x86\ViGEmClient.dll'
    $x64 = 'thirdparty\ViGEm.NET\ViGEmClientNative\bin\release\x64\ViGEmClient.dll'
    if ((Test-Path $x86) -and (Test-Path $x64)) { return }
    New-Item -ItemType Directory -Force -Path (Split-Path $x86), (Split-Path $x64) | Out-Null
    Push-Location thirdparty\ViGEm.NET
    & $git checkout '5667618^' -- 'ViGEmClient/costura-win-x86/ViGEmClient.dll' 'ViGEmClient/costura-win-x64/ViGEmClient.dll'
    Pop-Location
    Copy-Item 'thirdparty\ViGEm.NET\ViGEmClient\costura-win-x86\ViGEmClient.dll' $x86 -Force
    Copy-Item 'thirdparty\ViGEm.NET\ViGEmClient\costura-win-x64\ViGEmClient.dll' $x64 -Force
    Push-Location thirdparty\ViGEm.NET
    # Restore index + worktree from HEAD (the current tree removed these old
    # embedded binaries): plain `git checkout --` would restore them from the
    # index left by the checkout above and keep the submodule dirty.
    & $git restore --staged --worktree --source=HEAD -- 'ViGEmClient/costura-win-x86' 'ViGEmClient/costura-win-x64'
    Pop-Location
    Write-Host 'ViGEmClient.dll (x86/x64) extracted from the fork git history.'
}

function Ensure-DriverInstallers {
    $viGEmBus = 'dist\Drivers\ViGEmBus_1.22.0_x64_x86_arm64.exe'
    $hidHide  = 'dist\Drivers\HidHide_1.5.230_x64.exe'
    New-Item -ItemType Directory -Force -Path (Split-Path $viGEmBus) | Out-Null
    if (-not (Test-Path $viGEmBus)) {
        Invoke-WebRequest 'https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe' -OutFile $viGEmBus
    }
    if (-not (Test-Path $hidHide)) {
        Invoke-WebRequest 'https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe' -OutFile $hidHide
    }
    Write-Host 'Driver installers (ViGEmBus, HidHide) provisioned.'
}

Write-Host '== Ensuring native binaries =='
Ensure-HidApiDlls
Ensure-ViGEmNativeDlls
Ensure-DriverInstallers

Write-Host '== Building local NuGet feeds =='
New-Item -ItemType Directory -Force -Path 'thirdparty\ViGEm.NET\bin' | Out-Null
& $dotnet build 'thirdparty\WindowsInput\WindowsInput\WindowsInput.csproj' -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'WindowsInput build failed.' }
& $dotnet build 'thirdparty\ViGEm.NET\ViGEmClient\ViGEmClient.NET.csproj' -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'ViGEmClient.NET build failed.' }

Write-Host '== Building BetterJoy =='
& $dotnet build 'BetterJoy\BetterJoy.csproj' -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'BetterJoy build failed.' }

Write-Host ''
Write-Host "Build finished. Output: BetterJoy\bin\$Configuration\net11.0-windows\"
