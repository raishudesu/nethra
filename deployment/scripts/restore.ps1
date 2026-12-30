<#
.SYNOPSIS
Replaces the Nethra database with a backup made by backup.ps1. The current state is backed up first.
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory)]
    [string]$File,
    [string]$Folder = (Join-Path $env:LOCALAPPDATA 'Nethra\backups'),
    [string]$DbContainer = 'nethra-db',
    [string]$ApiContainer = 'nethra-api'
)

$ErrorActionPreference = 'Stop'

function Assert-ExitCode([string]$Problem) {
    if ($LASTEXITCODE -ne 0) { throw "$Problem (exit code $LASTEXITCODE)" }
}

$File = (Resolve-Path -LiteralPath $File).ProviderPath
$apiWasRunning = docker inspect --format '{{.State.Running}}' $ApiContainer
Assert-ExitCode "The container $ApiContainer was not found"

if (-not $PSCmdlet.ShouldProcess("the database in $DbContainer", "Replace everything with $File")) { return }

$dump = "/tmp/restore-$([guid]::NewGuid().ToString('N'))"
try {
    docker cp --quiet $File "${DbContainer}:$dump"
    Assert-ExitCode 'The backup could not be copied into the container'
    docker exec $DbContainer pg_restore "--file=$dump.sql" $dump
    Assert-ExitCode 'This file is not a complete backup, so nothing was changed'

    docker stop $ApiContainer | Out-Null
    Assert-ExitCode 'The API could not be stopped, so nothing was changed'

    # Keeps every backup, so that this one cannot push out the file being restored.
    $before = & (Join-Path $PSScriptRoot 'backup.ps1') -Folder $Folder -DbContainer $DbContainer -Keep ([int]::MaxValue)
    Write-Host "The current state was saved to $before"

    # One transaction: a failure leaves the current data as it is. The schema is dropped as a whole,
    # because the current one can hold newer tables that the backup does not know.
    docker exec $DbContainer sh -c "PGUSER=`$POSTGRES_USER PGDATABASE=`$POSTGRES_DB PGOPTIONS=--client_min_messages=warning psql --no-psqlrc --quiet --output=/dev/null --set=ON_ERROR_STOP=1 --single-transaction --command='DROP SCHEMA public CASCADE' --command='CREATE SCHEMA public AUTHORIZATION pg_database_owner' --command='GRANT USAGE ON SCHEMA public TO PUBLIC' --file=$dump.sql"
    Assert-ExitCode 'The restore failed and the data was left as it was'
    Write-Host "Restored $File"
}
finally {
    docker exec $DbContainer rm -f $dump "$dump.sql"
    if ($apiWasRunning -eq 'true') {
        docker start $ApiContainer | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Warning "The API did not start. Run: docker start $ApiContainer" }
    }
}
