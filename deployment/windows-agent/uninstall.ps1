#Requires -RunAsAdministrator
<#
.SYNOPSIS
Removes the Nethra scanner agent service, its files and its copy of the agent key.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$serviceName = 'Nethra Scanner Agent'
$installFolder = Join-Path $env:ProgramFiles 'Nethra'

$service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'"
if ($service) {
    Stop-Service -Name $serviceName
    if ($service.ProcessId) { Wait-Process -Id $service.ProcessId -Timeout 30 -ErrorAction SilentlyContinue }
    sc.exe delete $serviceName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The service could not be deleted (exit code $LASTEXITCODE)" }
}
if (Test-Path -LiteralPath $installFolder) { Remove-Item -LiteralPath $installFolder -Recurse -Force }
foreach ($source in 'Nethra.ScannerAgent', $serviceName) {
    if ([Diagnostics.EventLog]::SourceExists($source)) { Remove-EventLog -Source $source }
}
Write-Host "The service '$serviceName' is removed."
