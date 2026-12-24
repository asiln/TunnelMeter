# Installs TunnelMeter to Program Files and starts it at sign-in. Run scripts/publish.ps1 first.
# Only the copy and the sensor's scheduled task are done elevated.
param([string]$Source = "$env:LOCALAPPDATA\TunnelMeter-build\publish", [string]$UserSid)
$ErrorActionPreference = 'Stop'
$target = "$env:ProgramFiles\TunnelMeter"

if (-not $UserSid) {
    if (-not (Test-Path "$Source\TunnelMeter.exe")) { throw "Nothing to install in $Source. Run scripts/publish.ps1 first." }
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Source `"$Source`" -UserSid $sid"
    $elevated = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList $arguments
    if ($elevated.ExitCode) { throw "Installation failed (code $($elevated.ExitCode))." }

    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TunnelMeter "`"$target\TunnelMeter.exe`" --background"
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\TunnelMeter.lnk")
    $shortcut.TargetPath = "$target\TunnelMeter.exe"
    $shortcut.Save()
    Start-Process "$target\TunnelMeter.exe"
    "Installed to $target"
    return
}

& "$PSScriptRoot\sensor-task.ps1" -Remove
# Program Files matters: a program that starts elevated must not be replaceable without admin rights.
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
Copy-Item $Source $target -Recurse
& "$PSScriptRoot\sensor-task.ps1" -AppFolder $target -UserSid $UserSid
