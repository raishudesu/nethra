<#
.SYNOPSIS
Removes the Nethra Wi-Fi password helper of the current Windows user, with its key and its start entry.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$installFolder = Join-Path $env:LOCALAPPDATA 'Programs\Nethra Wi-Fi Helper'
$program = Join-Path $installFolder 'Nethra.WifiHelper.exe'

Get-Process -Name 'Nethra.WifiHelper' -ErrorAction SilentlyContinue | Where-Object Path -EQ $program | ForEach-Object {
    Stop-Process -Id $_.Id
    Wait-Process -Id $_.Id -Timeout 30 -ErrorAction SilentlyContinue
}
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Nethra Wi-Fi Helper' -ErrorAction SilentlyContinue
if (Test-Path -LiteralPath $installFolder) { Remove-Item -LiteralPath $installFolder -Recurse -Force }
Write-Host 'The helper is removed from this Windows account. Also turn the feature off in the settings of Nethra.'
