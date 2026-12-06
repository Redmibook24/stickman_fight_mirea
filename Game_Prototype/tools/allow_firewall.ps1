# Разрешает игре принимать подключения через брандмауэр Windows. Нужно только на компьютере,
# который создаёт игру (хосте), один раз. Запускать от имени администратора:
#   powershell -ExecutionPolicy Bypass -File tools\allow_firewall.ps1 -Exe "D:\StickmanFight\StickmanFight.exe"
# Правило разрешает входящий UDP только этой программе и только на портах игры:
#   7777  сама игра,  47777  ответы на поиск игр в локальной сети.
# Профиль Any: хот-спот и университетский Wi-Fi Windows часто считает общественной сетью,
# а для неё стандартное окно «Разрешить доступ» по умолчанию не ставит галочку.
param(
    [string]$Exe = (Join-Path (Split-Path $PSScriptRoot -Parent) "Builds\Windows\StickmanFight.exe")
)
$ErrorActionPreference = "Stop"
$Exe = (Resolve-Path $Exe).Path
foreach ($name in @("StickmanFight game", "StickmanFight discovery")) {
    Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue | Remove-NetFirewallRule
}
New-NetFirewallRule -DisplayName "StickmanFight game" -Direction Inbound -Program $Exe -Protocol UDP -LocalPort 7777 -Action Allow -Profile Any | Out-Null
New-NetFirewallRule -DisplayName "StickmanFight discovery" -Direction Inbound -Program $Exe -Protocol UDP -LocalPort 47777 -Action Allow -Profile Any | Out-Null
Write-Host "Готово: входящий UDP 7777 и 47777 разрешён для $Exe"
Write-Host "Убрать правила: Get-NetFirewallRule -DisplayName 'StickmanFight*' | Remove-NetFirewallRule"
