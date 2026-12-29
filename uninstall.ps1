$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'LidGuard.exe'

if (Test-Path -LiteralPath $exe) {
    Start-Process -FilePath $exe -ArgumentList '--stop' -Wait -ErrorAction SilentlyContinue | Out-Null
    Start-Sleep -Milliseconds 300
}
Get-Process -Name 'LidGuard' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 200

if (Test-Path -LiteralPath $exe) {
    Start-Process -FilePath $exe -ArgumentList '--uninstall-autostart' -Wait
    Start-Process -FilePath $exe -ArgumentList '--restore' -Wait
}

Write-Output "LidGuard stopped, autostart removed, and default power settings restored."
