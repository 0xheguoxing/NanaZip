# ============================================================
# 组装免安装便携目录（壳 + 引擎 + 编解码器），可直接 xcopy 使用。
# 用法: powershell -File deploy.ps1 [-Destination <目录>]
# ============================================================
param(
    [string]$Destination = ""
)

$ErrorActionPreference = "Stop"

# ---- 定位仓库根（向上找 NanaZip.slnx）----
$dir = Get-Item $PSScriptRoot
while ($dir -and -not (Test-Path (Join-Path $dir.FullName "NanaZip.slnx")))
{
    $dir = $dir.Parent
}
if (-not $dir)
{
    throw "repo root not found"
}
$root = $dir.FullName

$shellDir = Join-Path $root "Output\Binaries\Release\x64\net8.0-windows10.0.19041.0"
$engineDir = Join-Path $root "Output\Binaries\Release\x64"

if (-not (Test-Path $shellDir))
{
    throw "shell not built: $shellDir"
}
if (-not (Test-Path (Join-Path $engineDir "NanaZip.Universal.Console.exe")))
{
    throw "engine not built: run UiTest or build NanaZip.Universal.Console first"
}

if ($Destination -eq "")
{
    $Destination = Join-Path $root "Deploy\NanaZipShell"
}

# ---- 组装 ----
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Copy-Item (Join-Path $shellDir "*") $Destination -Recurse -Force

# 原生引擎运行时（控制台/GUI 引擎、编解码器、K7 运行库）。
# 经典 FM 的 NanaZip.exe（旧界面）不再分发：同名文件由 WinUI 壳提供，
# 源码仍保留在 NanaZip.UI.Classic。
Get-ChildItem $engineDir -Include "*.exe", "*.dll", "*.xbf" -Recurse -Depth 0 |
    Where-Object { $_.Name -ne "NanaZip.exe" } |
    Copy-Item -Destination $Destination -Force

# 清理旧命名的壳（改名前的产物）
Remove-Item (Join-Path $Destination "NanaZip.WinUI.Shell.exe") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $Destination "NanaZip.WinUI.Shell.dll") -Force -ErrorAction SilentlyContinue

# ---- 自带安装器：签名的 msix + 证书 + install.ps1，整目录可搬到任何位置 ----
Copy-Item (Join-Path $PSScriptRoot "install.ps1") (Join-Path $Destination "install.ps1") -Force
Copy-Item (Join-Path $PSScriptRoot "uninstall.ps1") (Join-Path $Destination "uninstall.ps1") -Force
Copy-Item (Join-Path $PSScriptRoot "README.md") (Join-Path $Destination "工具说明.md") -Force

& (Join-Path $PSScriptRoot "pack-sparse.ps1") -AppFolder $Destination
if (-not (Test-Path (Join-Path $Destination "NanaZip.Pkg.msix")))
{
    throw "pack-sparse.ps1 did not produce NanaZip.Pkg.msix"
}

Write-Host "DEPLOY_OK: $Destination"
Write-Host ("files: " + (Get-ChildItem $Destination -File).Count)
Write-Host ("size : " + [math]::Round((Get-ChildItem $Destination -Recurse -File | Measure-Object Length -Sum).Sum / 1MB, 1) + " MB")
Write-Host "装完这一步即可用：powershell -ExecutionPolicy Bypass -File install.ps1"
