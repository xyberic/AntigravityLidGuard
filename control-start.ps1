#requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$Worker
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
[Console]::InputEncoding = $utf8
$OutputEncoding = $utf8

$root = $PSScriptRoot
$exe = Join-Path $root 'AntigravityLidGuard.exe'
$workerLog = Join-Path $root '_start_worker.log'
$workerRc = Join-Path $root '_start_worker.rc'

# Launch a hidden detached worker via UseShellExecute=true (no -Redirect*) so the started
# tray daemon never inherits redirected stdout/stderr file handles from parent launchers.
if (-not $Worker) {
    Remove-Item -LiteralPath $workerLog, $workerRc -Force -ErrorAction SilentlyContinue
    $psExe = Join-Path $PSHOME 'powershell.exe'
    $workerArgs = @(
        '-NoProfile',
        '-ExecutionPolicy', 'Bypass',
        '-WindowStyle', 'Hidden',
        '-File', ('"{0}"' -f $PSCommandPath),
        '-Worker'
    )
    $workerProc = Start-Process -FilePath $psExe -ArgumentList $workerArgs -WorkingDirectory $root -WindowStyle Hidden -PassThru
    $workerProc.WaitForExit()

    if (Test-Path -LiteralPath $workerLog -PathType Leaf) {
        $text = [IO.File]::ReadAllText($workerLog, $utf8)
        if (-not [string]::IsNullOrEmpty($text)) {
            [Console]::Out.Write($text)
            if (-not $text.EndsWith("`n")) { [Console]::Out.WriteLine('') }
        }
    }
    $rc = 1
    if (Test-Path -LiteralPath $workerRc -PathType Leaf) {
        [void][int]::TryParse(([IO.File]::ReadAllText($workerRc, $utf8)).Trim(), [ref]$rc)
    }
    Remove-Item -LiteralPath $workerLog, $workerRc -Force -ErrorAction SilentlyContinue
    exit $rc
}

$exitCode = 1
$logLines = New-Object System.Collections.Generic.List[string]

try {
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw "未找到 agy守护 程序: $exe"
    }

    $existing = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        $logLines.Add("agy守护 已在运行中 (PID: $($existing[0].Id))。")
        $exitCode = 0
    } else {
        $logLines.Add('[1/2] 正在启动 agy守护 托盘程序...')
        Start-Process -FilePath $exe -WorkingDirectory $root | Out-Null

        $timer = [Diagnostics.Stopwatch]::StartNew()
        $startedProc = $null
        while ($timer.Elapsed.TotalSeconds -lt 6) {
            $procs = @(Get-Process -Name 'AntigravityLidGuard' -ErrorAction SilentlyContinue)
            if ($procs.Count -gt 0) {
                $startedProc = $procs[0]
                break
            }
            Start-Sleep -Milliseconds 150
        }

        if ($null -eq $startedProc) {
            throw 'agy守护 在 6 秒内未启动成功。'
        }

        $logLines.Add("[2/2] agy守护 已启动 (PID: $($startedProc.Id))。")
        $logLines.Add('规则: 插电且 Antigravity 运行时自动保活 + 合盖自动锁屏；合盖拔电 10 秒后自动深度休眠。')
        $exitCode = 0
    }
} catch {
    $logLines.Add("[错误] $($_.Exception.Message)")
    $exitCode = 1
} finally {
    [IO.File]::WriteAllText($workerLog, ($logLines -join "`r`n"), $utf8)
    [IO.File]::WriteAllText($workerRc, "$exitCode", $utf8)
}

exit $exitCode
