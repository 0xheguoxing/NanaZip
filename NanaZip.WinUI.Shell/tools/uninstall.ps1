# 完整卸载：稀疏包身份 + 文件关联 + 开发证书 + 残留进程。
#
# 只清理本壳自己写入的东西，不动经典 NanaZip 的配置
# （HKCU\Software\NanaZip\Options 与 \FM 会保留）。
#
#   uninstall.ps1            卸载注册、关联与用户级证书
#   uninstall.ps1 -All       额外交互式询问是否删除部署目录
param(
    [switch]$All,
    [switch]$KeepCertificates
)

$ErrorActionPreference = 'Continue'

$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$appFolder = if (Test-Path (Join-Path $here 'NanaZip.exe')) { $here } else { Split-Path -Parent $here }
$progId = 'NanaZip.Archive'

Write-Output ("== 安装目录：" + $appFolder)

# ---- 1. 结束占用文件的进程 ----
Write-Output '== 结束占用进程'
Get-Process NanaZip -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Output ("   stop " + $_.ProcessName + " (" + $_.Id + ")")
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
}

foreach ($process in (Get-Process dllhost -ErrorAction SilentlyContinue)) {
    try {
        $loaded = $process.Modules | Where-Object { $_.FileName -like ($appFolder + '\*') }
        if ($loaded) {
            Write-Output ("   stop dllhost (" + $process.Id + ")")
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        }
    }
    catch {
        # 读不到模块列表就算了
    }
}

# ---- 2. 移除稀疏包身份 ----
Write-Output '== 移除稀疏包身份'
$existing = Get-AppxPackage -Name NanaZip.Pkg
if ($existing) {
    Write-Output ("   " + $existing.PackageFullName)
    Remove-AppxPackage -Package $existing.PackageFullName -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800
    if (Get-AppxPackage -Name NanaZip.Pkg) {
        Write-Output '   FAIL: 仍然存在，可能有窗口正在使用该包'
    }
    else {
        Write-Output '   已移除'
    }
}
else {
    Write-Output '   本来就没有注册'
}

# ---- 3. 移除文件关联 ----
Write-Output '== 移除文件关联'
$extensions = @(
    '.7z', '.zip', '.rar', '.tar', '.gz', '.tgz', '.xz', '.txz', '.bz2', '.tbz2',
    '.zst', '.tzst', '.lzma', '.cab', '.iso', '.wim', '.swm', '.esd', '.001',
    '.cpio', '.arj', '.lzh', '.jar', '.apk', '.nupkg', '.msix', '.appx', '.msi',
    '.dmg', '.rpm', '.deb', '.z', '.lz', '.br', '.lz4', '.sz', '.zstd', '.img',
    '.vhd', '.vhdx', '.squashfs', '.udf', '.chm', '.xar'
)

$cleaned = 0
foreach ($extension in $extensions) {
    $openWithPath = "HKCU:\Software\Classes\$extension\OpenWithProgids"
    if (Test-Path $openWithPath) {
        $value = Get-ItemProperty -Path $openWithPath -Name $progId -ErrorAction SilentlyContinue
        if ($value) {
            Remove-ItemProperty -Path $openWithPath -Name $progId -Force -ErrorAction SilentlyContinue
            $cleaned++
        }

        # 空壳键（没有其它程序的值）一并删掉，别留垃圾
        $remaining = (Get-Item $openWithPath).Property.Count
        if ($remaining -eq 0) {
            Remove-Item $openWithPath -Force -ErrorAction SilentlyContinue
        }
    }

    # 老式默认值：只有指向我们时才清掉，绝不动别的程序
    $classPath = "HKCU:\Software\Classes\$extension"
    if (Test-Path $classPath) {
        $default = (Get-ItemProperty -Path $classPath -ErrorAction SilentlyContinue).'(default)'
        if ($default -eq $progId) {
            Remove-ItemProperty -Path $classPath -Name '(default)' -Force -ErrorAction SilentlyContinue
        }
    }
}
Write-Output ("   清理了 $cleaned 个扩展名的 OpenWithProgids")

foreach ($path in @(
    "HKCU:\Software\Classes\$progId",
    'HKCU:\Software\NanaZip\Capabilities',
    'HKCU:\Software\Classes\*\shell\NanaZipOpen',
    'HKCU:\Software\Classes\Directory\shell\NanaZipCompress'
)) {
    if (Test-Path $path) {
        Remove-Item $path -Recurse -Force -ErrorAction SilentlyContinue
        Write-Output ("   删除 " + $path)
    }
}

if ((Get-ItemProperty 'HKCU:\Software\RegisteredApplications' -Name NanaZip -ErrorAction SilentlyContinue)) {
    Remove-ItemProperty 'HKCU:\Software\RegisteredApplications' -Name NanaZip -Force -ErrorAction SilentlyContinue
    Write-Output '   从「默认应用」注册表里移除 NanaZip'
}

# 通知资源管理器刷新
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ShellNotify {
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
'@ -ErrorAction SilentlyContinue
[ShellNotify]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

# ---- 4. 移除开发证书 ----
if (-not $KeepCertificates) {
    Write-Output '== 移除开发证书'
    $cert = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object { $_.Subject -eq 'CN=NanaZip Dev' } |
        Sort-Object NotAfter -Descending | Select-Object -First 1

    if ($cert) {
        $thumbprint = $cert.Thumbprint
        & certutil.exe -user -delstore TrustedPeople $thumbprint | Out-Null
        & certutil.exe -user -delstore My $thumbprint | Out-Null
        Write-Output ("   已移除用户级证书 " + $thumbprint)

        $machine = Get-ChildItem Cert:\LocalMachine\TrustedPeople -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $thumbprint }
        if ($machine) {
            & certutil.exe -delstore TrustedPeople $thumbprint | Out-Null
            if (Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object { $_.Thumbprint -eq $thumbprint }) {
                Write-Output '   机器级证书需要在【管理员】PowerShell 里手动删除：'
                Write-Output ("     certutil -delstore TrustedPeople " + $thumbprint)
            }
            else {
                Write-Output '   已移除机器级证书'
            }
        }
    }
    else {
        Write-Output '   没有找到开发证书'
    }
}

# ---- 5. 可选：删除部署目录 ----
if ($All) {
    Write-Output '== 删除部署目录'
    if ((Test-Path $appFolder) -and $appFolder -like '*NanaZip*') {
        $size = [math]::Round(((Get-ChildItem $appFolder -Recurse -File -ErrorAction SilentlyContinue |
            Measure-Object Length -Sum).Sum) / 1MB, 1)
        Write-Output ("   删除 " + $appFolder + "（" + $size + " MB）")
        Remove-Item $appFolder -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path $appFolder) {
            Write-Output '   FAIL: 仍有文件被占用，关闭相关窗口后重试'
        }
    }
    else {
        Write-Output '   路径不像 NanaZip 目录，跳过'
    }
}

Write-Output ''
Write-Output 'UNINSTALL_OK'
Write-Output '保留：HKCU\Software\NanaZip\Options 与 \FM（经典版共用，未删除）'