# Installs, checks and removes TunnelMeter. For build machines: it changes the computer it runs on.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
$app = "$env:ProgramFiles\TunnelMeter"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$passed = New-Object Collections.Generic.List[string]
# Shown on the run's summary page, so a failure can be understood without opening the log.
trap {
    $task = Get-ScheduledTaskInfo 'TunnelMeter Sensor' -ErrorAction SilentlyContinue
    $events = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddMinutes(-5) } -MaxEvents 3 -ErrorAction SilentlyContinue
    $details = @("$_", "passed: $($passed -join '; ')", "sensor task result: $($task.LastTaskResult)",
        "running: $((Get-Process TunnelMeter* -ErrorAction SilentlyContinue).Name -join ', ')") + $events.Message
    '::error::' + (($details -join "`n") -replace '%', '%25' -replace "`r", '' -replace "`n", '%0A')
    exit 1
}
function Assert-That($Condition, [string]$What) {
    if (-not $Condition) { throw "FAILED: $What" }
    $passed.Add($What)
    "ok: $What"
}
function Invoke-Silent([string]$File) {
    $process = Start-Process $File '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
    Assert-That ($process.ExitCode -eq 0) "$(Split-Path $File -Leaf) exit code $($process.ExitCode)"
}

foreach ($round in 'install', 'install over a running copy') {
    "== $round"
    Invoke-Silent $Setup
    Assert-That (Test-Path "$app\TunnelMeter.exe") 'app is installed'
    Assert-That ((Get-ItemProperty $run).TunnelMeter -eq "`"$app\TunnelMeter.exe`" --background") 'starts at sign-in'
    Assert-That (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\TunnelMeter.lnk") 'Start menu shortcut'
    $pipe = New-Object IO.Pipes.NamedPipeClientStream '.', 'TunnelMeter.Sensor', 'In'
    try {
        $pipe.Connect(30000)
        $line = (New-Object IO.StreamReader $pipe).ReadLine()
        Assert-That ($null -ne ($line | ConvertFrom-Json).Entries) 'sensor sends measurements'
    }
    finally { $pipe.Dispose() }
}

'== app starts'
$process = Start-Process "$app\TunnelMeter.exe" '--background' -PassThru
Start-Sleep 8
Assert-That (-not $process.HasExited) 'app keeps running'

'== uninstall'
Invoke-Silent "$app\unins000.exe"
Assert-That (-not (Test-Path "$app\TunnelMeter.exe")) 'app is removed'
Assert-That (-not (Get-ScheduledTask 'TunnelMeter Sensor' -ErrorAction SilentlyContinue)) 'sensor task is removed'
Assert-That (-not (Get-Process TunnelMeter, TunnelMeter.Sensor -ErrorAction SilentlyContinue)) 'nothing is still running'
Assert-That ($null -eq (Get-ItemProperty $run).TunnelMeter) 'no longer starts at sign-in'
