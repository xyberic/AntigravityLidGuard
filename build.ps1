#requires -Version 5.1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found at $csc"
}

$exe = Join-Path $root 'AntigravityLidGuard.exe'
$srcFiles = @(Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
if ($srcFiles.Count -eq 0) {
    throw "No C# source files found under $(Join-Path $root 'src')"
}

# Stop running instance gracefully before overwriting executable
$running = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    if (Test-Path -LiteralPath $exe) {
        Start-Process -FilePath $exe -ArgumentList '--stop' -Wait -ErrorAction SilentlyContinue | Out-Null
        Start-Sleep -Milliseconds 300
    }
    Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 200
}

$compileArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:x64',
    '/warn:4',
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    "/out:$exe"
) + $srcFiles

& $csc @compileArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Built: $exe ($($srcFiles.Count) source files)"
