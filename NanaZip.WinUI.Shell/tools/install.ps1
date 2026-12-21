# One-shot installer for the NanaZip sparse package identity.
#
# Lives inside the deployment folder together with NanaZip.exe, AppxManifest.xml,
# NanaZip.Pkg.msix and NanaZipDev.cer, so the whole folder can be moved anywhere
# and this script keeps working: the target location is always the folder that
# contains NanaZip.exe next to this script.
#
# What it does:
#   1. locates the app folder (self-locating, no hardcoded paths)
#   2. makes sure the dev certificate is trusted by LocalMachine\TrustedPeople
#   3. removes any previous registration of NanaZip.Pkg
#   4. Add-AppxPackage -ExternalLocation <this folder>
#   5. reports the effective external location and restarts Explorer if asked
param(
    [string]$AppFolder,
    [switch]$RestartExplorer,
    [switch]$KeepExisting
)

$ErrorActionPreference = 'Stop'

function Write-Step([string]$Text) { Write-Output ("== " + $Text) }
function Fail([string]$Text) {
    Write-Output ("FAIL: " + $Text)
    exit 1
}

# ---- 1. 定位安装目录：本脚本所在目录，必须能看到 NanaZip.exe ----
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $AppFolder) {
    if (Test-Path (Join-Path $here 'NanaZip.exe')) {
        $AppFolder = $here
    }
    elseif (Test-Path (Join-Path (Split-Path -Parent $here) 'NanaZip.exe')) {
        $AppFolder = Split-Path -Parent $here
    }
    else {
        Fail "找不到 NanaZip.exe（脚本目录：$here）"
    }
}
$AppFolder = (Resolve-Path $AppFolder).Path

Write-Step "安装目录：$AppFolder"
foreach ($required in @('NanaZip.exe', 'AppxManifest.xml', 'NanaZip.Pkg.msix', 'NanaZipDev.cer', 'NanaZip.ShellExtension.dll')) {
    if (-not (Test-Path (Join-Path $AppFolder $required))) {
        Fail "缺少文件：$required"
    }
}

# ---- 2. 证书必须被本地计算机信任（部署服务以 SYSTEM 身份验签） ----
Write-Step '检查开发证书信任状态'
$cerPath = Join-Path $AppFolder 'NanaZipDev.cer'
$cer = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $cerPath
$thumbprint = $cer.Thumbprint
Write-Output ("   证书：$($cer.Subject)  $thumbprint")

$trusted = $false
foreach ($store in @('Cert:\LocalMachine\TrustedPeople', 'Cert:\LocalMachine\Root')) {
    if (Test-Path $store) {
        $found = Get-ChildItem $store -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $thumbprint }
        if ($found) { $trusted = $true; Write-Output ("   已信任：$store"); break }
    }
}

if (-not $trusted) {
    Write-Output '   未信任，尝试导入到本地计算机（需要管理员）'
    $added = $false
    try {
        Import-Certificate -FilePath $cerPath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' -ErrorAction Stop | Out-Null
        $added = $true
        Write-Output '   导入成功'
    }
    catch {
        Write-Output ("   导入失败：" + $_.Exception.Message.Split("`n")[0])
    }

    if (-not $added) {
        Write-Output ''
        Write-Output '需要用【管理员】PowerShell 执行一次下面这条，然后重新运行本脚本：'
        Write-Output ("  certutil -addstore TrustedPeople `"$cerPath`"")
        Write-Output ''
        Write-Output '或者双击该 .cer -> 安装证书 -> 本地计算机 -> 受信任的根证书颁发机构。'
        exit 2
    }
}

# ---- 3. 清掉旧注册 ----
if (-not $KeepExisting) {
    $existing = Get-AppxPackage -Name NanaZip.Pkg
    if ($existing) {
        Write-Step ("移除旧注册：" + $existing.PackageFullName)
        Get-Process NanaZip -ErrorAction SilentlyContinue | Stop-Process -Force
        Remove-AppxPackage -Package $existing.PackageFullName -ErrorAction Stop
        Start-Sleep -Milliseconds 800
    }
}

# ---- 4. 按当前目录注册 ----
Write-Step '注册稀疏包身份'
$msix = Join-Path $AppFolder 'NanaZip.Pkg.msix'
try {
    Add-AppxPackage -Path $msix -ExternalLocation $AppFolder -ErrorAction Stop
}
catch {
    Fail ("注册失败：" + $_.Exception.Message.Split("`n")[0] + "（若是 0x800B0109，请确认证书已进本地计算机存储）")
}

$package = Get-AppxPackage -Name NanaZip.Pkg
Write-Output ("   包：" + $package.PackageFullName)
Write-Output ("   状态：" + $package.Status)

# ---- 5. 刷新资源管理器 ----
if ($RestartExplorer) {
    Write-Step '重启资源管理器'
    Get-Process explorer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 3
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
}

Write-Output ''
Write-Output 'INSTALL_OK'
Write-Output ("右键菜单现在应指向：" + $AppFolder + '\NanaZip.exe')
if (-not $RestartExplorer) { Write-Output '（若菜单未刷新，重启一次资源管理器即可）' }