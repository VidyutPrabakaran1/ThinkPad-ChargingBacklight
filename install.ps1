#Requires -Version 5.1
<#
    Builds the exe (unless -SkipBuild), copies it to Program Files and installs/starts the
    Windows service. Run from an elevated prompt.

    The release zip ships ChargingBacklight.exe next to this script, so use:
        .\install.ps1 -SkipBuild
#>
[CmdletBinding()]
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

# Ask for administrator rights automatically (one UAC prompt), so a normal prompt is enough.
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}"' -f $PSCommandPath
    if ($SkipBuild) { $arguments += ' -SkipBuild' }
    Write-Host 'Requesting administrator rights...'
    try {
        $elevated = Start-Process powershell -Verb RunAs -ArgumentList $arguments -Wait -PassThru
    }
    catch {
        Write-Host 'Elevation was cancelled; nothing was installed.' -ForegroundColor Yellow
        exit 1
    }
    exit $elevated.ExitCode
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distExe = Join-Path $root 'dist\ChargingBacklight.exe'
$localExe = Join-Path $root 'ChargingBacklight.exe'

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Please run this script from an elevated (Administrator) PowerShell.'
}

if (-not $SkipBuild) { & (Join-Path $root 'build.ps1') }

# Source checkout -> dist\..., release zip -> next to the script.
if (Test-Path $distExe) { $built = $distExe }
elseif (Test-Path $localExe) { $built = $localExe }
else { throw 'ChargingBacklight.exe not found. Run build.ps1 first.' }

# A service must not live in a user profile / synced folder, so stage it under Program Files.
$target = Join-Path $env:ProgramFiles 'ChargingBacklight'
New-Item -ItemType Directory -Force -Path $target | Out-Null
$exe = Join-Path $target 'ChargingBacklight.exe'

# The running service locks its own exe, so stop it before replacing the file.
$existing = Get-Service -Name 'ChargingBacklight' -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne 'Stopped') {
    Stop-Service -Name 'ChargingBacklight' -Force
    Start-Sleep -Milliseconds 500
}

Copy-Item -LiteralPath $built -Destination $exe -Force
Write-Host "Staged $exe" -ForegroundColor Green

& $exe install
exit $LASTEXITCODE
