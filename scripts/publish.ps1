# Builds a self-contained copy: no .NET install needed to run it.
param([string]$Output = "$env:LOCALAPPDATA\TunnelMeter-build\publish")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
foreach ($project in 'Sensor', 'App') {
    $target = if ($project -eq 'App') { $Output } else { "$Output\sensor" }
    & $dotnet publish "$root\src\TunnelMeter.$project" -c Release -r win-x64 --self-contained -o $target --nologo -v q
    if ($LASTEXITCODE) { throw "Publishing TunnelMeter.$project failed" }
}
"Published to $Output"
