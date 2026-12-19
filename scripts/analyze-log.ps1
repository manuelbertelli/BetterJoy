# Summarizes a BetterJoy debug session log (attach/drop/reconnect/latency).
# Usage: pwsh -File scripts/analyze-log.ps1 [-Path <logfile>]
param(
    [string]$Path = 'release\LogDebug.txt'
)

$ErrorActionPreference = 'SilentlyContinue'
if (-not (Test-Path $Path)) { Write-Host "log not found: $Path"; exit 1 }

$l = Get-Content $Path

function Count([string]$pattern) { ($l | Select-String $pattern).Count }

Write-Host "== Session =="
$first = ($l | Select-String '\d\d:\d\d:\d\d' | Select-Object -First 1).Line
$last  = ($l | Select-String '\d\d:\d\d:\d\d' | Select-Object -Last 1).Line
Write-Host "start: $first"
Write-Host "end:    $last"

Write-Host ""
Write-Host "== Connection =="
Write-Host "connects:            $(Count ' connected\.')"
Write-Host "usb:                 $(Count 'Using USB')"
Write-Host "bluetooth:           $(Count 'Using Bluetooth')"
Write-Host "ready:               $(Count 'Ready\.')"
Write-Host "attach failures:     $(Count 'Could not connect')"
Write-Host "drops:               $(Count 'Dropped\.')"
Write-Host "soft reconnects:     $(Count 'Attempt soft reconnect')"
Write-Host "loop pauses (3+):    $(Count 'Too many attach attempts')"

Write-Host ""
Write-Host "== Latency (5s windows) =="
$lat = $l | Select-String 'Pipeline latency' | Select-Object -Last 5
foreach ($x in $lat) { Write-Host $x.Line.Substring(24) }

Write-Host ""
Write-Host "== Report gaps (2.5x average) =="
$gaps = $l | Select-String 'Report gap'
Write-Host "total gaps: $($gaps.Count)"
$gaps | Select-Object -First 5 | ForEach-Object { Write-Host $_.Line.Substring(24) }

Write-Host ""
Write-Host "== Errors =="
$errs = $l | Select-String '\[ERROR\]'
Write-Host "total errors: $($errs.Count)"
$errs | Select-Object -First 8 | ForEach-Object { Write-Host $_.Line.Substring(0, [Math]::Min(150, $_.Line.Length)) }
