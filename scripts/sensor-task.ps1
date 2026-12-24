# Registers or removes the scheduled task that runs the sensor. Needs administrator rights.
param([string]$AppFolder = "$env:ProgramFiles\TunnelMeter", [string]$UserSid, [switch]$Remove)
$ErrorActionPreference = 'Stop'
$task = 'TunnelMeter Sensor'

if ($Remove) {
    Stop-ScheduledTask $task -ErrorAction SilentlyContinue
    Unregister-ScheduledTask $task -Confirm:$false -ErrorAction SilentlyContinue
    Get-Process TunnelMeter, TunnelMeter.Sensor -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep 1
    return
}

if (-not $UserSid) {
    # Approval may have come from another administrator account. The person at the screen is the one running Explorer.
    $session = (Get-Process -Id $PID).SessionId
    $explorer = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$session" | Select-Object -First 1
    $UserSid = if ($explorer) { (Invoke-CimMethod -InputObject $explorer -MethodName GetOwnerSid).Sid } else { [Security.Principal.WindowsIdentity]::GetCurrent().User.Value }
}
$user = (New-Object Security.Principal.SecurityIdentifier $UserSid).Translate([Security.Principal.NTAccount]).Value
Register-ScheduledTask $task -Force `
    -Action (New-ScheduledTaskAction "$AppFolder\sensor\TunnelMeter.Sensor.exe" "--user $UserSid") `
    -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $user) `
    -Principal (New-ScheduledTaskPrincipal -UserId SYSTEM -RunLevel Highest) `
    -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0 -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)) `
    -Description 'Measures data use per app for TunnelMeter.' | Out-Null
Start-ScheduledTask $task
