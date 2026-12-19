# Summarizes a BetterJoy debug session log (attach/drop/reconnect/latency).
# Usage: pwsh -File scripts/analyze-log.ps1 [-Path <logfile>]
param(
    [string]$Path = 'release\LogDebug.txt'
)

$ErrorActionPreference = 'SilentlyContinue'
if (-not (Test-Path $Path)) { Write-Host "log not found: $Path"; exit 1 }

$l = Get-Content $Path

function Count([string]$pattern) { ($l | Select-String $pattern).Count }

Write-Host "== Sessao =="
$first = ($l | Select-String '\d\d:\d\d:\d\d' | Select-Object -First 1).Line
$last  = ($l | Select-String '\d\d:\d\d:\d\d' | Select-Object -Last 1).Line
Write-Host "inicio: $first"
Write-Host "fim:    $last"

Write-Host ""
Write-Host "== Conexao =="
Write-Host "connects:            $(Count ' connected\.')"
Write-Host "usb:                 $(Count 'Using USB')"
Write-Host "bluetooth:           $(Count 'Using Bluetooth')"
Write-Host "ready:               $(Count 'Ready\.')"
Write-Host "attach failures:     $(Count 'Could not connect')"
Write-Host "drops:               $(Count 'Dropped\.')"
Write-Host "soft reconnects:     $(Count 'Attempt soft reconnect')"
Write-Host "loop pauses (3+):    $(Count 'Too many attach attempts')"

Write-Host ""
Write-Host "== Latencia (janelas de 5s) =="
$lat = $l | Select-String 'Pipeline latency' | Select-Object -Last 5
foreach ($x in $lat) { Write-Host $x.Line.Substring(24) }

Write-Host ""
Write-Host "== Gaps de report (2.5x media) =="
$gaps = $l | Select-String 'Report gap'
Write-Host "total gaps: $($gaps.Count)"
$gaps | Select-Object -First 5 | ForEach-Object { Write-Host $_.Line.Substring(24) }

Write-Host ""
Write-Host "== Erros =="
$errs = $l | Select-String '\[ERROR\]'
Write-Host "total errors: $($errs.Count)"
$errs | Select-Object -First 8 | ForEach-Object { Write-Host $_.Line.Substring(0, [Math]::Min(150, $_.Line.Length)) }
