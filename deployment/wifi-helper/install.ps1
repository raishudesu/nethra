<#
.SYNOPSIS
Installs the optional Nethra Wi-Fi password helper for the current Windows user, or upgrades and pairs it again.
.DESCRIPTION
Needs a pairing code from the settings of Nethra, and no administrator rights.
.PARAMETER ApiUrl
The address of the Nethra API. It must be on this PC, or use https.
#>
[CmdletBinding()]
param(
    [string]$ApiUrl = 'http://localhost:5080'
)

$ErrorActionPreference = 'Stop'
$installFolder = Join-Path $env:LOCALAPPDATA 'Programs\Nethra Wi-Fi Helper'
$program = Join-Path $installFolder 'Nethra.WifiHelper.exe'
$project = Join-Path $PSScriptRoot '..\..\scanner-agent\src\Nethra.WifiHelper\Nethra.WifiHelper.csproj'

function Find-DotNet {
    $candidates = @((Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')) + @(Get-Command dotnet.exe -All -ErrorAction SilentlyContinue | ForEach-Object Source)
    foreach ($candidate in $candidates) {
        if ((Test-Path -LiteralPath $candidate) -and ((& $candidate --list-sdks) -match '^10\.')) { return $candidate }
    }
    throw 'The .NET 10 SDK was not found. Install it, or put it on PATH.'
}

$user = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if ($user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script in a normal PowerShell window, not as administrator. The helper belongs to your own Windows account.'
}
# Somebody must read the text and answer, so there is no parameter that does it for them.
if ([Console]::IsInputRedirected -or -not [Environment]::UserInteractive) {
    throw 'Run this script yourself in a PowerShell window. It asks you to accept the risks.'
}

Write-Host "`nNethra Wi-Fi password helper: read this first`n" -ForegroundColor Yellow
Get-Content -LiteralPath (Join-Path $PSScriptRoot 'DISCLAIMER.txt') -Encoding UTF8 | ForEach-Object { Write-Host "- $_`n" }
if ((Read-Host 'Type YES to accept this and install the helper. Anything else stops') -cne 'YES') {
    Write-Host 'Nothing was installed.'
    return
}
$code = (Read-Host 'Pairing code from the settings of Nethra').Trim()
if (-not $code) { throw 'No pairing code was given. Nothing was installed.' }

$dotnet = Find-DotNet
$staging = Join-Path ([IO.Path]::GetTempPath()) "nethra-helper-$([guid]::NewGuid().ToString('N'))"
try {
    & $dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --artifacts-path $staging --output "$staging\publish" -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw "The helper could not be built (exit code $LASTEXITCODE)" }

    Get-Process -Name 'Nethra.WifiHelper' -ErrorAction SilentlyContinue | Where-Object Path -EQ $program | ForEach-Object {
        Stop-Process -Id $_.Id
        Wait-Process -Id $_.Id -Timeout 30 -ErrorAction SilentlyContinue
    }
    robocopy "$staging\publish" $installFolder /MIR /XF pairing.bin /R:3 /W:2 /NP /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "The files could not be copied to $installFolder (robocopy exit code $LASTEXITCODE)" }

    # Through the input, because other programs can read a command line.
    $message = $code | & $program pair $ApiUrl | Out-String
    if ($LASTEXITCODE -ne 0) { throw "The helper is not paired and will not run. $($message.Trim())" }

    Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Nethra Wi-Fi Helper' -Value "`"$program`""
    Start-Process -FilePath $program
    Write-Host "The helper is installed in $installFolder and running. It shows a shield icon in the notification area of the taskbar."
    Write-Host 'To remove it, run deployment\wifi-helper\uninstall.ps1.'
}
finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
