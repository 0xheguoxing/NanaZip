# One-shot recovery for the Win11 context-menu registration.
# Order of attempts, cheapest first:
#   1) if the package is already registered -> just report it
#   2) loose manifest via PackageManager API (the original, working path)
#   3) signed .msix + Add-AppxPackage -ExternalLocation (fallback)
# Prints what to do next when both fail.
param(
    [string]$AppFolder = (Join-Path $PSScriptRoot '..\..\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0'),
    [string]$Publisher = 'CN=NanaZip Dev'
)

$ErrorActionPreference = 'Continue'
$AppFolder = (Resolve-Path $AppFolder).Path
$manifest = Join-Path $AppFolder 'AppxManifest.xml'

Write-Output "app folder : $AppFolder"
Write-Output "manifest   : $manifest (exists: $(Test-Path $manifest))"

$existing = Get-AppxPackage -Name NanaZip.Pkg
if ($existing) {
    Write-Output ("already registered: " + $existing.PackageFullName + " status=" + $existing.Status)
    Write-Output '如果右键菜单仍未出现，重启一次资源管理器即可。'
    exit 0
}

# 自签名包必须让「本地计算机」信任开发证书，否则部署服务（SYSTEM 身份）会拒绝，
# 报 0x800B0109。这个存储需要管理员权限，脚本只能提示。
$cerPath = Join-Path $PSScriptRoot 'NanaZipDev.cer'
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $Publisher } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
$trustedAtMachine = $false
if ($cert) {
    $trustedAtMachine = [bool](Get-ChildItem Cert:\LocalMachine\TrustedPeople -ErrorAction SilentlyContinue |
        Where-Object { $_.Thumbprint -eq $cert.Thumbprint })
}

if ($cert -and -not $trustedAtMachine) {
    Write-Output '提示：开发证书尚未被「本地计算机」信任，签名路径会报 0x800B0109。'
    Write-Output '     请用【管理员】PowerShell 执行一次：'
    Write-Output ("       certutil -addstore TrustedPeople `"$cerPath`"")
    Write-Output '     或双击该 .cer -> 安装证书 -> 本地计算机 -> 受信任的根证书颁发机构。'
    Write-Output ''
}

# ---- attempt 2: loose manifest API ----
Write-Output '--- attempt 1: loose manifest (PackageManager API) ---'
$loose = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'register-sparse.ps1') -AppFolder $AppFolder 2>&1
$loose | ForEach-Object { Write-Output ("  $_") }
if ($loose -match 'SPARSE_REGISTER_OK') {
    Write-Output 'OK：注册成功，重启资源管理器后右键菜单可用。'
    exit 0
}

# ---- attempt 3: signed msix + Add-AppxPackage ----
Write-Output '--- attempt 2: signed msix (Add-AppxPackage) ---'
$signed = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'register-sparse-signed.ps1') -AppFolder $AppFolder -Publisher $Publisher 2>&1
$signed | ForEach-Object { Write-Output ("  $_") }
if ($signed -match 'INSTALL OK') {
    Write-Output 'OK：注册成功（签名路径）。'
    exit 0
}

Write-Output ''
Write-Output '两条路径都失败。错误码含义与处理：'
Write-Output '  0x80070057 / 0x87EA0003  msixvc 清单读取组件卡死 —— 重启系统后可恢复（最常见）'
Write-Output '  0x80073D2C               自签名不被信任 —— 需把 nana.zip.cer 导入“受信任的根证书颁发机构”'
Write-Output '  0x80073D2E               清单缺 uap10:AllowExternalContent'
Write-Output '建议顺序：重启 -> 重跑本脚本；仍失败则在 Microsoft Store 更新/重装“游戏服务”。'
exit 1
