# NanaZip WinUI 壳的一键回归。
#
#   -Mode fast  只跑无头检查（--selftest、设置/关联层），不弹窗口，秒级完成
#   -Mode ui    只跑三套 UI 自动化（会接管鼠标键盘，请勿同时操作）
#   -Mode all   两者都跑（默认）
#
# 结果汇总到 UiTestResults\<时间戳>\summary.txt，任何一步失败则退出码非零。
param(
    [ValidateSet('all', 'fast', 'ui')][string]$Mode = 'all',
    [switch]$KeepRunning
)

$ErrorActionPreference = 'Continue'

# ---- 定位仓库根 ----
$dir = Get-Item $PSScriptRoot
while ($dir -and -not (Test-Path (Join-Path $dir.FullName 'NanaZip.slnx'))) {
    $dir = $dir.Parent
}
if (-not $dir) {
    Write-Host '找不到仓库根（NanaZip.slnx）' -ForegroundColor Red
    exit 2
}
$root = $dir.FullName

$shellExe = Join-Path $root 'Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.exe'
$probeDir = Join-Path $root 'Output\Binaries\Release\net8.0-windows'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$resultsDir = Join-Path $root "NanaZip.WinUI.Shell\UiTestResults\$stamp"
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null
$log = Join-Path $resultsDir 'ui-test.log'

function Log([string]$text) {
    Write-Host $text
    Add-Content -Path $log -Value $text -Encoding utf8
}

$steps = @()

function Run-Step([string]$name, [string]$exe, [string[]]$arguments, [string]$summaryPattern) {
    if (-not (Test-Path $exe)) {
        Log ("[SKIP] {0}：找不到 {1}" -f $name, $exe)
        $script:steps += [pscustomobject]@{ Name = $name; Passed = $false; Detail = '可执行文件缺失'; Skipped = $true }
        return
    }

    Log ''
    Log ("=== {0} ===" -f $name)
    $output = & $exe @arguments 2>&1 | ForEach-Object { $_.ToString() }
    $output | ForEach-Object { Add-Content -Path $log -Value $_ -Encoding utf8 }

    $summary = $output | Select-String -Pattern $summaryPattern | Select-Object -Last 1
    $detail = if ($summary) { $summary.Line.Trim() } else { '没有输出 SUMMARY' }
    # 只按数字判断，别用 "failed" 关键字（"0 failed" 也含这个词）
    $ok = $false
    if ($detail -match 'failures=(\d+)') {
        $ok = ($LASTEXITCODE -eq 0) -and ([int]$Matches[1] -eq 0)
    }
    elseif ($detail -match '(\d+) passed,\s*(\d+) failed') {
        $ok = ($LASTEXITCODE -eq 0) -and ([int]$Matches[2] -eq 0)
    }
    elseif ($detail -match '(\d+)/(\d+) passed') {
        $ok = ($LASTEXITCODE -eq 0) -and ([int]$Matches[1] -eq [int]$Matches[2])
    }
    $output | Where-Object { $_ -match '^\s*\[FAIL\]' } | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    Write-Host $detail -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
    $script:steps += [pscustomobject]@{ Name = $name; Passed = $ok; Detail = $detail; Skipped = $false }
}

# ---- 准备：结束残留进程（UI 测试需要干净状态）----
if (-not $KeepRunning) {
    $running = Get-Process NanaZip -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host ("结束残留的 NanaZip 进程（{0} 个）" -f $running.Count) -ForegroundColor Yellow
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 1
    }
}

# ---- 无头检查 ----
if ($Mode -ne 'ui') {
    if (Test-Path $shellExe) {
        Log ''
        Log '=== 无头自测（--selftest，不弹窗口）==='
        $previousLog = Join-Path $env:TEMP 'NanaZipShellSelfTest.log'
        Remove-Item $previousLog -Force -ErrorAction SilentlyContinue
        $process = Start-Process $shellExe -ArgumentList '--selftest' -PassThru -Wait -WindowStyle Hidden
        $summary = (Get-Content $previousLog -ErrorAction SilentlyContinue |
            Select-String -Pattern 'CHECK-SUMMARY' | Select-Object -Last 1).Line
        $ok = ($process.ExitCode -eq 0) -and $summary
        if (-not $summary) { $summary = '没有 CHECK-SUMMARY' }
        Write-Host $summary -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
        Log $summary
        $steps += [pscustomobject]@{ Name = '无头自测 --selftest'; Passed = $ok; Detail = $summary; Skipped = $false }
    }
    else {
        Log ("[SKIP] 无头自测：找不到 {0}" -f $shellExe)
        $steps += [pscustomobject]@{ Name = '无头自测 --selftest'; Passed = $false; Detail = '缺可执行文件'; Skipped = $true }
    }

    Run-Step '设置/关联层回归' (Join-Path $probeDir 'NanaZip.SettingsTest.exe') @() 'SUMMARY:'
}

# ---- UI 自动化 ----
if ($Mode -ne 'fast') {
    Run-Step 'UI 主流程（UiTest）' (Join-Path $probeDir 'NanaZip.WinUI.Shell.UiTest.exe') @() 'SUMMARY:'
    Run-Step '列表行为（OpenProbe）' (Join-Path $probeDir 'NanaZip.OpenProbe.exe') @() 'SUMMARY:'
    Run-Step '新功能（FeatureProbe）' (Join-Path $probeDir 'NanaZip.FeatureProbe.exe') @() 'SUMMARY:'
}

# ---- 汇总 ----
Log ''
Log '================ 汇总 ================'
foreach ($step in $steps) {
    $state = if ($step.Skipped) { 'SKIP' } elseif ($step.Passed) { 'PASS' } else { 'FAIL' }
    $line = ("{0,-6} {1,-24} {2}" -f $state, $step.Name, $step.Detail)
    Log $line
}

$failed = @($steps | Where-Object { -not $_.Passed -and -not $_.Skipped }).Count
$skipped = @($steps | Where-Object { $_.Skipped }).Count
Log ''
Log ("结果：{0} 通过 / {1} 失败 / {2} 跳过" -f (@($steps | Where-Object { $_.Passed }).Count), $failed, $skipped)
Log ("日志：{0}" -f $log)

if ($failed -gt 0) {
    Write-Host '回归失败' -ForegroundColor Red
    exit 1
}

Write-Host '回归通过' -ForegroundColor Green
exit 0