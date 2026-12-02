#Requires -Version 5.1
<#
    Builds ChargingBacklight.exe with the .NET Framework compiler that ships with Windows.
    No SDK, no NuGet, no internet access needed.
#>
[CmdletBinding()]
param(
    [string]$OutputDir
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist' }

$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) not found.' }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$exe = Join-Path $OutputDir 'ChargingBacklight.exe'

$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | Select-Object -ExpandProperty FullName

$cscArgs = @(
    '/nologo'
    '/target:exe'
    '/platform:anycpu'
    '/optimize+'
    '/debug-'
    "/out:$exe"
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.ServiceProcess.dll'
) + $sources

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed (exit $LASTEXITCODE)." }

Write-Host "Built $exe" -ForegroundColor Green
Get-Item $exe | Select-Object FullName, Length, LastWriteTime | Format-List
