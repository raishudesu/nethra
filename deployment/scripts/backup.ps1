<#
.SYNOPSIS
Saves the Nethra database to a file and keeps the newest 14 backups.
.PARAMETER Schedule
Registers a daily backup for the current user instead of making one now.
#>
[CmdletBinding()]
param(
    [string]$Folder = (Join-Path $env:LOCALAPPDATA 'Nethra\backups'),
    [string]$DbContainer = 'nethra-db',
    [ValidateRange(1, [int]::MaxValue)]
    [int]$Keep = 14,
    [switch]$Schedule
)

$ErrorActionPreference = 'Stop'

function Assert-ExitCode([string]$Problem) {
    if ($LASTEXITCODE -ne 0) { throw "$Problem (exit code $LASTEXITCODE)" }
}

$Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder).TrimEnd('\')

if ($Schedule) {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument (
        "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Folder `"$Folder`" -DbContainer `"$DbContainer`" -Keep $Keep")
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 1)
    $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive
    Register-ScheduledTask -TaskName 'Nethra backup' -Action $action -Trigger (New-ScheduledTaskTrigger -Daily -At '13:00') -Settings $settings -Principal $principal -Force | Out-Null
    Write-Host "Nethra is backed up every day at 13:00 to $Folder while you are signed in and Docker is running."
    return
}

New-Item -ItemType Directory -Force -Path $Folder | Out-Null
$name = "nethra-$(Get-Date -Format 'yyyyMMdd-HHmmss').dump"
$target = Join-Path $Folder $name
$partial = "$target.partial"
$inContainer = "/tmp/$name"

try {
    # The dump is written inside the container and then copied, because Windows PowerShell corrupts binary output in a redirection.
    docker exec $DbContainer sh -c "PGUSER=`$POSTGRES_USER PGDATABASE=`$POSTGRES_DB pg_dump --format=custom --file=$inContainer"
    Assert-ExitCode 'pg_dump failed. Is Nethra running?'
    docker cp --quiet "${DbContainer}:$inContainer" $partial
    Assert-ExitCode 'The backup could not be copied out of the container'

    docker exec $DbContainer pg_restore --list $inContainer | Out-Null
    Assert-ExitCode 'The backup cannot be read back'
    $hash = docker exec $DbContainer sha256sum $inContainer
    Assert-ExitCode 'The backup could not be checked'
    if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne ($hash -split ' ')[0]) {
        throw 'The copied backup differs from the one in the container'
    }

    Move-Item -LiteralPath $partial -Destination $target
}
finally {
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    docker exec $DbContainer rm -f $inContainer
}

Get-ChildItem -LiteralPath $Folder -File |
    Where-Object Name -CMatch '^nethra-\d{8}-\d{6}\.dump$' |
    Sort-Object Name -Descending |
    Select-Object -Skip $Keep |
    Remove-Item

Write-Output $target
