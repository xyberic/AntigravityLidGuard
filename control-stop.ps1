#requires -Version 5.1
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
$OutputEncoding = $utf8

$root = $PSScriptRoot
$exe = Join-Path $root 'AntigravityLidGuard.exe'

$procs = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
if ($procs.Count -eq 0) {
    Write-Host '[1/2] 未发现运行中的 agy守护 进程。'
} else {
    Write-Host '[1/2] 正在优雅退出 agy守护（清理托盘图标并还原电源策略）...'
    if (Test-Path -LiteralPath $exe -PathType Leaf) {
        $stopProc = Start-Process -FilePath $exe -ArgumentList '--stop' -WorkingDirectory $root -PassThru
        $stopProc.WaitForExit(3000) | Out-Null
    }

    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 3) {
        if (@(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue).Count -eq 0) {
            break
        }
        Start-Sleep -Milliseconds 150
    }

    $remaining = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
    if ($remaining.Count -gt 0) {
        foreach ($p in $remaining) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
        Start-Sleep -Milliseconds 300
    }
}

Write-Host '[2/2] 正在确认已恢复默认交流电源设置...'
if (Test-Path -LiteralPath $exe -PathType Leaf) {
    $restoreProc = Start-Process -FilePath $exe -ArgumentList '--restore' -WorkingDirectory $root -Wait -PassThru
    if ($restoreProc.ExitCode -ne 0) {
        throw "恢复默认电源设置失败，退出码 $($restoreProc.ExitCode)。"
    }
}

$leftover = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
if ($leftover.Count -gt 0) {
    throw "仍有 $($leftover.Count) 个 agy守护 进程未能关闭。"
}

Write-Host 'agy守护 已关闭，插电电源策略已恢复默认（合盖睡眠 / 锁屏 30 秒灭屏）。'
