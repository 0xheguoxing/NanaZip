# Removes the NanaZip sparse package identity and releases file locks.
#
# Use it before moving the deployment folder elsewhere:
#   uninstall.ps1  ->  move the folder  ->  install.ps1
param(
    [switch]$KeepFiles
)

$ErrorActionPreference = 'Continue'

$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$appFolder = if (Test-Path (Join-Path $here 'NanaZip.exe')) { $here } else { Split-Path -Parent $here }
Write-Output ("== 安装目录：" + $appFolder)

Write-Output '== 结束占用文件的进程'
Get-Process NanaZip -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Output ("   stop " + $_.ProcessName + " (" + $_.Id + ")")
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
}
# dllhost 里可能还加载着外壳扩展
foreach ($process in (Get-Process dllhost -ErrorAction SilentlyContinue)) {
    try {
        $loaded = $process.Modules | Where-Object { $_.FileName -like ($appFolder + '\*') }
        if ($loaded) {
            Write-Output ("   stop dllhost (" + $process.Id + ") holding " + (Split-Path -Leaf $loaded[0].FileName))
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        }
    }
    catch {
        # 读取模块列表可能被拒绝，忽略
    }
}

Write-Output '== 移除稀疏包身份'
$existing = Get-AppxPackage -Name NanaZip.Pkg
if ($existing) {
    Write-Output ("   " + $existing.PackageFullName)
    Remove-AppxPackage -Package $existing.PackageFullName -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800
    if (Get-AppxPackage -Name NanaZip.Pkg) {
        Write-Output 'FAIL: 移除失败，可能有窗口仍在使用该包'
        exit 1
    }
    Write-Output '   已移除'
}
else {
    Write-Output '   本来就没有注册'
}

# 经典菜单（HKCU）保留：它不依赖包身份，卸载壳身份后仍然可用
Write-Output ''
Write-Output 'UNINSTALL_OK'
Write-Output '右键菜单里的经典项（显示更多选项）仍可用；新式分组已移除。'