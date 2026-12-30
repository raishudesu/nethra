#Requires -RunAsAdministrator
<#
.SYNOPSIS
Installs the Nethra scanner agent as a Windows service, or upgrades it.
.PARAMETER EnvFile
The .env file to read AGENT_API_KEY from. Without a key there, the installed key is kept, or the script asks for one.
#>
[CmdletBinding()]
param(
    [string]$EnvFile = (Join-Path $PSScriptRoot '..\..\.env')
)

$ErrorActionPreference = 'Stop'
$serviceName = 'Nethra Scanner Agent'
$account = "NT SERVICE\$serviceName"
$installFolder = Join-Path $env:ProgramFiles 'Nethra'
$program = Join-Path $installFolder 'Nethra.ScannerAgent.exe'
$configFile = Join-Path $installFolder 'appsettings.Local.json'
$project = Join-Path $PSScriptRoot '..\..\scanner-agent\src\Nethra.ScannerAgent\Nethra.ScannerAgent.csproj'

function Assert-ExitCode([string]$Problem) {
    if ($LASTEXITCODE -ne 0) { throw "$Problem (exit code $LASTEXITCODE)" }
}

function Find-DotNet {
    $candidates = @((Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')) + @(Get-Command dotnet.exe -All -ErrorAction SilentlyContinue | ForEach-Object Source)
    foreach ($candidate in $candidates) {
        if ((Test-Path -LiteralPath $candidate) -and ((& $candidate --list-sdks) -match '^10\.')) { return $candidate }
    }
    throw 'The .NET 10 SDK was not found. Install it, or put it on PATH.'
}

function Get-AgentConfig([string]$ConfigFile, [string]$EnvFile) {
    $config = [pscustomobject]@{}
    if (Test-Path -LiteralPath $ConfigFile) { $config = Get-Content -LiteralPath $ConfigFile -Raw | ConvertFrom-Json }
    if (-not $config.Nethra) { $config | Add-Member -NotePropertyName Nethra -NotePropertyValue ([pscustomobject]@{}) -Force }

    $key = $config.Nethra.AgentApiKey
    if (Test-Path -LiteralPath $EnvFile) {
        $line = Get-Content -LiteralPath $EnvFile | Where-Object { $_ -match '^\s*AGENT_API_KEY\s*=' } | Select-Object -Last 1
        if ($line) {
            $value = ($line -replace '^[^=]*=', '').Trim()
            if ($value -match '^''([^'']*)''' -or $value -match '^"([^"$\\]*)"' -or $value -match '^([^\s"''$]+)(\s+#.*)?$') { $key = $Matches[1] }
            else { throw "AGENT_API_KEY in $EnvFile has a form this script cannot read. Put the value in single quotes." }
        }
    }
    if (-not $key) {
        $key = (New-Object Net.NetworkCredential('', (Read-Host 'AGENT_API_KEY from .env' -AsSecureString))).Password
    }
    if ($key.Length -lt 32) { throw 'The agent key must have at least 32 characters.' }

    $config.Nethra | Add-Member -NotePropertyName AgentApiKey -NotePropertyValue $key -Force
    return $config
}

# The file gets its access list when it is created, so there is no moment in which others can read the key.
function Write-ProtectedFile([string]$Path, [string]$Text, [Security.Principal.SecurityIdentifier]$Reader) {
    $security = New-Object Security.AccessControl.FileSecurity
    $security.SetAccessRuleProtection($true, $false)
    foreach ($entry in @(@('S-1-5-32-544', 'FullControl'), @('S-1-5-18', 'FullControl'), @($Reader.Value, 'Read'))) {
        $sid = New-Object Security.Principal.SecurityIdentifier($entry[0])
        $security.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule($sid, $entry[1], 'Allow')))
    }
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Force }
    $stream = New-Object IO.FileStream($Path, 'CreateNew', 'Write', 'None', 4096, 'None', $security)
    try {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    }
    finally { $stream.Dispose() }
}

$others = @(Get-CimInstance Win32_Process -Filter "Name='Nethra.ScannerAgent.exe'" | Where-Object ExecutablePath -NE $program)
if ($others) {
    throw "A scanner agent already runs outside the service (process $($others.ProcessId -join ', ')). Stop it with Ctrl+C in its window and run this script again."
}

$config = Get-AgentConfig $configFile $EnvFile
$dotnet = Find-DotNet
$staging = Join-Path ([IO.Path]::GetTempPath()) "nethra-$([guid]::NewGuid().ToString('N'))"
try {
    # The build files go to the temporary folder too, so that the folders of a normal build stay as they are.
    & $dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --artifacts-path $staging --output "$staging\publish" -nodeReuse:false
    Assert-ExitCode 'The scanner agent could not be built'

    $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'"
    if ($service) {
        Stop-Service -Name $serviceName
        if ($service.ProcessId) { Wait-Process -Id $service.ProcessId -Timeout 30 -ErrorAction SilentlyContinue }
    }

    robocopy "$staging\publish" $installFolder /MIR /XF appsettings.Local.json /R:3 /W:2 /NP /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "The files could not be copied to $installFolder (robocopy exit code $LASTEXITCODE)" }

    if (-not $service) {
        # Disabled until the next command, because a new service belongs to the SYSTEM account at first.
        New-Service -Name $serviceName -BinaryPathName "`"$program`"" -StartupType Disabled -Description 'Finds the devices on the home network for Nethra.' | Out-Null
    }
    sc.exe config $serviceName obj= $account start= delayed-auto | Out-Null
    Assert-ExitCode 'The service account could not be set'
    sc.exe failure $serviceName reset= 86400 actions= restart/10000/restart/60000/restart/300000 | Out-Null
    Assert-ExitCode 'The restart rules could not be set'
    sc.exe failureflag $serviceName 1 | Out-Null
    Assert-ExitCode 'The restart rules could not be set'

    $reader = (New-Object Security.Principal.NTAccount($account)).Translate([Security.Principal.SecurityIdentifier])
    Write-ProtectedFile $configFile ($config | ConvertTo-Json -Depth 10) $reader

    # The service account may not create event sources itself. The second one is for the start and stop messages of Windows.
    foreach ($source in 'Nethra.ScannerAgent', $serviceName) {
        if (-not [Diagnostics.EventLog]::SourceExists($source)) { New-EventLog -LogName Application -Source $source }
    }

    Start-Service -Name $serviceName
    Start-Sleep -Seconds 5
    if ((Get-Service -Name $serviceName).Status -ne 'Running') {
        throw "The service stopped again. The reason is in the Event Viewer, under Windows Logs, Application, source Nethra.ScannerAgent."
    }
    Write-Host "The service '$serviceName' is installed in $installFolder and running."
}
finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
