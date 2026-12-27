$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'AntigravityLidGuard.exe'

Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

if (Test-Path $exe) {
    Start-Process -FilePath $exe -ArgumentList '--uninstall-autostart' -Wait
    Start-Process -FilePath $exe -ArgumentList '--restore' -Wait
}

Write-Output "AntigravityLidGuard stopped, autostart removed, and normal AC power settings restored."
