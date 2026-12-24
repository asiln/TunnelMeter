# Installs TunnelMeter to Program Files and starts it at sign-in. Run scripts/publish.ps1 first.
# Only the copy and the sensor's scheduled task are done elevated.
param([string]$Source = "$env:LOCALAPPDATA\TunnelMeter-build\publish", [string]$UserSid)
$ErrorActionPreference = 'Stop'
$target = "$env:ProgramFiles\TunnelMeter"
$task = 'TunnelMeter Sensor'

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

Stop-ScheduledTask $task -ErrorAction SilentlyContinue
Get-Process TunnelMeter, TunnelMeter.Sensor -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
# Program Files matters: a program that starts elevated must not be replaceable without admin rights.
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
Copy-Item $Source $target -Recurse
$user = (New-Object Security.Principal.SecurityIdentifier $UserSid).Translate([Security.Principal.NTAccount]).Value
Register-ScheduledTask $task -Force `
    -Action (New-ScheduledTaskAction "$target\sensor\TunnelMeter.Sensor.exe" "--user $UserSid") `
    -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $user) `
    -Principal (New-ScheduledTaskPrincipal -UserId SYSTEM -RunLevel Highest) `
    -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0 -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)) `
    -Description 'Measures data use per app for TunnelMeter.' | Out-Null
Start-ScheduledTask $task
