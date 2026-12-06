# Сетевая игра на одной машине: хост и клиент, оба играют автопилотом.
# Клиент не знает адреса хоста: он находит игру поиском в локальной сети (-findjoin),
# как второй ноутбук на паре.
#   -Mode survival   кооперативное выживание: успех, если пройдена волна
#   -Mode pvp        каждый сам за себя: успех, если матч закончился победой
#   -Mode koth       захват точки: успех, если кто-то удержал точку до победы
# Запуск из папки Game_Prototype:
#   powershell -ExecutionPolicy Bypass -File tools\test_net.ps1 -Mode survival
#   powershell -ExecutionPolicy Bypass -File tools\test_net.ps1 -Mode pvp
param(
    [ValidateSet("survival", "pvp", "koth")][string]$Mode = "survival",
    [string]$Exe = "Builds\Windows\StickmanFight.exe",
    [int]$Seconds = 150,
    [int]$Port = 7790
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = Join-Path $root "docs\evidence"
New-Item -ItemType Directory -Force $out | Out-Null
$tag = switch ($Mode) { "pvp" { "03_pvp" } "koth" { "04_koth" } default { "02_survival_coop" } }
$hostLog = Join-Path $out "$($tag)_host_raw.log"
$clientLog = Join-Path $out "$($tag)_client_raw.log"
$common = @("-autopilot", "-quitafter", $Seconds, "-screen-width", "960", "-screen-height", "540", "-screen-fullscreen", "0")

Write-Host "Хост: режим $Mode, порт $Port/udp. Клиент ищет игру в локальной сети."
$h = Start-Process -FilePath $Exe -PassThru -ArgumentList (@("-host", "-mode", $Mode, "-port", $Port, "-logFile", "`"$hostLog`"") + $common)
Start-Sleep -Seconds 3
$c = Start-Process -FilePath $Exe -PassThru -ArgumentList (@("-findjoin", "-logFile", "`"$clientLog`"") + $common)
foreach ($p in @($h, $c)) {
    if (-not $p.WaitForExit(($Seconds + 40) * 1000)) { $p.Kill() }
}

$total = 0
foreach ($pair in @(@("хост", $hostLog, "$($tag)_host.txt"), @("клиент", $clientLog, "$($tag)_client.txt"))) {
    $lines = Get-Content $pair[1] -Encoding UTF8 | Where-Object { $_ -match "^\[Game " }
    $lines | Set-Content (Join-Path $out $pair[2]) -Encoding UTF8
    Write-Host ""
    Write-Host "=== $($pair[0]) ==="
    $lines | Where-Object { $_ -match "найдена игра|подключ|волна \d+ пройдена|убил|матч|состояние|автоматический выход|адреса|точк|бочка" }
    $errors = @(Get-Content $pair[1] -Encoding UTF8 | Where-Object { $_ -match "Exception|NullReference" })
    Write-Host "Исключений в логе: $($errors.Count)"
    $errors | Select-Object -First 5
    $total += $errors.Count
}

$hostLines = Get-Content (Join-Path $out "$($tag)_host.txt") -Encoding UTF8
$clientLines = Get-Content (Join-Path $out "$($tag)_client.txt") -Encoding UTF8
$found = @($clientLines | Where-Object { $_ -match "найдена игра" }).Count -gt 0
$joined = @($hostLines | Where-Object { $_ -match "игрок 1 подключился" }).Count -gt 0
$goal = if ($Mode -ne "survival") { @($hostLines | Where-Object { $_ -match "матч окончен" }).Count -gt 0 }
        else { @($hostLines | Where-Object { $_ -match "волна \d+ пройдена" }).Count -gt 0 }
Write-Host ""
Write-Host "клиент нашёл игру поиском: $found, подключился: $joined, цель режима достигнута: $goal, исключений: $total"
if ($found -and $joined -and $goal -and $total -eq 0) { Write-Host "ОК" } else { Write-Host "ПРОВАЛ"; exit 1 }
