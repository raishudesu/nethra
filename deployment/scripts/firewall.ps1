#Requires -RunAsAdministrator
<#
.SYNOPSIS
Lets devices on the home network open the Nethra dashboard: TCP port 3443, from the local subnet, on Private networks only.
.PARAMETER Remove
Removes the rule again.
#>
[CmdletBinding()]
param([switch]$Remove)

$ErrorActionPreference = 'Stop'
$ruleName = 'Nethra-Dashboard-LAN'

Get-NetFirewallRule -Name $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
if ($Remove) {
    Write-Host 'The firewall rule is removed. Set LAN_BIND=127.0.0.1 in .env as well, because Docker Desktop has its own rules.'
    return
}

New-NetFirewallRule -Name $ruleName -DisplayName 'Nethra dashboard (home network)' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 3443 -RemoteAddress LocalSubnet -Profile Private | Out-Null
Write-Host 'Devices on Private networks can now reach TCP port 3443.'

foreach ($network in Get-NetConnectionProfile | Where-Object NetworkCategory -EQ 'Public') {
    Write-Warning "'$($network.InterfaceAlias)' is a Public network, so this rule does not apply to it. If it is your home network, set it to Private in the Windows network settings."
}
