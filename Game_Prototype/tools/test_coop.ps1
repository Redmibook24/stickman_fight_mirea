# Кооператив на одной машине: хост и клиент, оба играют автопилотом.
# Проверяет подключение, общий раунд, урон и счёт на двух процессах.
# Запуск из папки Game_Prototype:  powershell -ExecutionPolicy Bypass -File tools\test_coop.ps1
param(
    [string]$Exe = "Builds\Windows\StickmanFight.exe",
    [int]$Seconds = 240,
    [int]$Port = 7790
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = Join-Path $root "docs\evidence"
New-Item -ItemType Directory -Force $out | Out-Null
$hostLog = Join-Path $out "02_coop_host_raw.log"
$clientLog = Join-Path $out "02_coop_client_raw.log"
$common = @("-autopilot", "-port", $Port, "-quitafter", $Seconds, "-screen-width", "960", "-screen-height", "540", "-screen-fullscreen", "0")

Write-Host "Запуск хоста и клиента (порт $Port/udp)"
$h = Start-Process -FilePath $Exe -PassThru -ArgumentList (@("-host", "-logFile", "`"$hostLog`"") + $common)
Start-Sleep -Seconds 4
$c = Start-Process -FilePath $Exe -PassThru -ArgumentList (@("-join", "127.0.0.1", "-logFile", "`"$clientLog`"") + $common)
foreach ($p in @($h, $c)) {
    if (-not $p.WaitForExit(($Seconds + 30) * 1000)) { $p.Kill() }
}

foreach ($pair in @(@("хост", $hostLog, "02_coop_host.txt"), @("клиент", $clientLog, "02_coop_client.txt"))) {
    $lines = Get-Content $pair[1] -Encoding UTF8 | Where-Object { $_ -match "^\[Game " }
    $lines | Set-Content (Join-Path $out $pair[2]) -Encoding UTF8
    Write-Host ""
    Write-Host "=== $($pair[0]) ==="
    $lines
    $errors = Get-Content $pair[1] -Encoding UTF8 | Where-Object { $_ -match "Exception|NullReference" }
    Write-Host "Исключений в логе: $($errors.Count)"
    $errors | Select-Object -First 5
}
