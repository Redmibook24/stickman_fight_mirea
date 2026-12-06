# Одиночный прогон без человека: игру проходит автопилот, итог берётся из лога.
# Запуск из папки Game_Prototype:  powershell -ExecutionPolicy Bypass -File tools\test_single.ps1
param(
    [string]$Exe = "Builds\Windows\StickmanFight.exe",
    [int]$Seconds = 240
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = Join-Path $root "docs\evidence"
New-Item -ItemType Directory -Force $out | Out-Null
$log = Join-Path $out "01_single_raw.log"

Write-Host "Запуск одиночной игры с автопилотом (до $Seconds с)"
$p = Start-Process -FilePath $Exe -PassThru -ArgumentList @(
    "-single", "-autopilot", "-quitafter", $Seconds,
    "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0",
    "-logFile", "`"$log`"")
if (-not $p.WaitForExit(($Seconds + 30) * 1000)) { $p.Kill(); throw "игра не завершилась сама" }

$lines = Get-Content $log -Encoding UTF8 | Where-Object { $_ -match "^\[Game " }
$lines | Set-Content (Join-Path $out "01_single.txt") -Encoding UTF8
$lines
$errors = Get-Content $log -Encoding UTF8 | Where-Object { $_ -match "Exception|error CS|NullReference" }
Write-Host ""
Write-Host "Исключений в логе: $($errors.Count)"
$errors | Select-Object -First 10
