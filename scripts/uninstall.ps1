# Removes TunnelMeter. Recorded data in %LOCALAPPDATA%\TunnelMeter is kept unless -DeleteData is given.
param([switch]$DeleteData, [switch]$Elevated)
$ErrorActionPreference = 'Stop'
if (-not $Elevated) {
    $run = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Elevated"
    if ($run.ExitCode) { throw "Uninstall failed (code $($run.ExitCode))." }
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TunnelMeter -ErrorAction SilentlyContinue
    Remove-Item "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\TunnelMeter.lnk" -ErrorAction SilentlyContinue
    if ($DeleteData) { Remove-Item "$env:LOCALAPPDATA\TunnelMeter" -Recurse -Force -ErrorAction SilentlyContinue }
    'TunnelMeter removed.'
    return
}
& "$PSScriptRoot\sensor-task.ps1" -Remove
if (Test-Path "$env:ProgramFiles\TunnelMeter") { Remove-Item "$env:ProgramFiles\TunnelMeter" -Recurse -Force }
