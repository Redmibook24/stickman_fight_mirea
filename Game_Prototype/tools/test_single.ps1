# Одиночное выживание без человека: играет автопилот, итог берётся из лога.
# Успех: пройдена хотя бы одна волна, началась следующая, исключений нет.
# Запуск из папки Game_Prototype:  powershell -ExecutionPolicy Bypass -File tools\test_single.ps1
param(
    [string]$Exe = "Builds\Windows\StickmanFight.exe",
    [int]$Seconds = 90
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = Join-Path $root "docs\evidence"
New-Item -ItemType Directory -Force $out | Out-Null
$log = Join-Path $out "01_survival_solo_raw.log"

Write-Host "Одиночное выживание с автопилотом, $Seconds с"
$p = Start-Process -FilePath $Exe -PassThru -ArgumentList @(
    "-single", "-autopilot", "-quitafter", $Seconds,
    "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0",
    "-logFile", "`"$log`"")
if (-not $p.WaitForExit(($Seconds + 30) * 1000)) { $p.Kill(); throw "игра не завершилась сама" }

$lines = Get-Content $log -Encoding UTF8 | Where-Object { $_ -match "^\[Game " }
$lines | Set-Content (Join-Path $out "01_survival_solo.txt") -Encoding UTF8
$lines | Where-Object { $_ -match "волна|автоматический выход|погиб" }
$errors = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match "Exception|NullReference" })
$waves = @($lines | Where-Object { $_ -match "волна \d+ пройдена" }).Count
Write-Host ""
Write-Host "Волн пройдено: $waves, исключений в логе: $($errors.Count)"
$errors | Select-Object -First 5
if ($waves -lt 1 -or $errors.Count -gt 0) { Write-Host "ПРОВАЛ"; exit 1 } else { Write-Host "ОК" }
