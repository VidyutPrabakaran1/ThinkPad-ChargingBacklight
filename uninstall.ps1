#Requires -Version 5.1
<#
    Stops and removes the ChargingBacklight service. Run from an elevated prompt.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

# Ask for administrator rights automatically (one UAC prompt), so a normal prompt is enough.
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Requesting administrator rights...'
    try {
        $elevated = Start-Process powershell -Verb RunAs `
            -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "{0}"' -f $PSCommandPath) `
            -Wait -PassThru
    }
    catch {
        Write-Host 'Elevation was cancelled; nothing was uninstalled.' -ForegroundColor Yellow
        exit 1
    }
    exit $elevated.ExitCode
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$installed = Join-Path $env:ProgramFiles 'ChargingBacklight\ChargingBacklight.exe'
$built = Join-Path $root 'dist\ChargingBacklight.exe'
$local = Join-Path $root 'ChargingBacklight.exe'

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Please run this script from an elevated (Administrator) PowerShell.'
}

if (Test-Path $installed) { $exe = $installed }
elseif (Test-Path $built) { $exe = $built }
elseif (Test-Path $local) { $exe = $local }
else { throw 'ChargingBacklight.exe not found.' }

& $exe uninstall
$code = $LASTEXITCODE

if ($code -eq 0) {
    # The service has stopped, but give its process a moment to release the exe.
    Get-Process -Name 'ChargingBacklight' -ErrorAction SilentlyContinue |
        Wait-Process -Timeout 15 -ErrorAction SilentlyContinue

    $dir = Split-Path -Parent $installed
    if (Test-Path $dir) {
        for ($i = 0; $i -lt 20 -and (Test-Path $dir); $i++) {
            try {
                Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction Stop
            }
            catch {
                Start-Sleep -Milliseconds 500
            }
        }
        if (Test-Path $dir) {
            Write-Warning "Could not delete $dir (still locked). Reboot and remove it manually."
        }
        else {
            Write-Host 'Removed Program Files\ChargingBacklight'
        }
    }
}

exit $code
