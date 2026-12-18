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

$engineFiles = @(
    "NanaZip.Universal.Console.exe",
    "NanaZip.Codecs.dll",
    "NanaZip.ZS.Codecs.dll",
    "K7Base.dll",
    "NanaZip.Core.dll"
)
foreach ($file in $engineFiles)
{
    $source = Join-Path $engineDir $file
    if (Test-Path $source)
    {
        Copy-Item $source $Destination -Force
    }
}

Write-Host "DEPLOY_OK: $Destination"
Write-Host ("files: " + (Get-ChildItem $Destination -File).Count)
Write-Host ("size : " + [math]::Round((Get-ChildItem $Destination -Recurse -File | Measure-Object Length -Sum).Sum / 1MB, 1) + " MB")
