# Signs the sparse identity package with a per-user dev certificate and installs it
# with -ExternalLocation. Works around the broken loose-manifest API on build 28000.
param(
    [string]$AppFolder = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0',
    [string]$Publisher = 'CN=NanaZip Dev'
)

$ErrorActionPreference = 'Stop'
$makeappx = 'D:\CSharp_packages\nuget\microsoft.windows.sdk.buildtools\10.0.26100.9457\bin\10.0.26100.0\x64\makeappx.exe'
$signtool = 'D:\CSharp_packages\nuget\microsoft.windows.sdk.buildtools\10.0.26100.9457\bin\10.0.26100.0\x64\signtool.exe'

if (-not (Test-Path $makeappx)) { throw "makeappx not found: $makeappx" }
if (-not (Test-Path $signtool)) { throw "signtool not found: $signtool" }

$tempRoot = if ($env:TEMP) { $env:TEMP } else { [System.IO.Path]::GetTempPath() }
$work = Join-Path $tempRoot 'nz_sparse_sign'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $work 'stage\Assets') -Force | Out-Null

Copy-Item (Join-Path $AppFolder 'AppxManifest.xml') (Join-Path $work 'stage\AppxManifest.xml')
# 清单里引用的所有图标都要进包，否则资源缺失、系统会退回默认图标
$assetsDir = Join-Path $AppFolder 'Assets'
Write-Output ("DEBUG assetsDir=" + $assetsDir + " exists=" + (Test-Path $assetsDir))
Write-Output ("DEBUG entries=" + @(Get-ChildItem $assetsDir).Count)
$logos = @(Get-ChildItem -Path $assetsDir -File | Where-Object { $_.Name -like 'PackageLogo*.png' })
if (-not $logos) { throw "no PackageLogo*.png found under $AppFolder\Assets" }
foreach ($logo in $logos) {
    Copy-Item $logo.FullName (Join-Path $work ('stage\Assets\' + $logo.Name))
    Write-Output ("logo: " + $logo.Name + " (" + $logo.Length + " bytes)")
}

# ---- 1. 开发用自签名证书（当前用户，无需管理员）----
$cert = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq $Publisher } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    Write-Output "creating self-signed certificate for $Publisher"
    $cert = New-SelfSignedCertificate `
        -Type Custom `
        -Subject $Publisher `
        -KeyUsage DigitalSignature `
        -FriendlyName 'NanaZip Sparse Dev' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}

Write-Output ("certificate: " + $cert.Thumbprint)

# 公钥导入「受信任人」，否则 Add-AppxPackage 会拒绝自签名包
$cerPath = Join-Path $work 'nana.zip.cer'
Export-Certificate -Cert $cert -FilePath $cerPath -Force | Out-Null
Import-Certificate -FilePath $cerPath -CertStoreLocation 'Cert:\CurrentUser\TrustedPeople' | Out-Null
Write-Output 'certificate imported into CurrentUser\TrustedPeople'

# ---- 2. 打包 ----
$msix = Join-Path $work 'NanaZip.Pkg.msix'
& $makeappx pack /o /nv /d (Join-Path $work 'stage') /p $msix | Out-Null
if (-not (Test-Path $msix)) { throw 'makeappx failed' }
Write-Output ("package: " + (Get-Item $msix).Length + ' bytes')

# ---- 3. 签名 ----
$pfxPath = Join-Path $work 'nana.zip.pfx'
$password = ConvertTo-SecureString -String 'NanaZip!' -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $password | Out-Null
& $signtool sign /fd SHA256 /f $pfxPath /p 'NanaZip!' $msix | Out-Null
Write-Output 'package signed'

# ---- 4. 安装（外部位置）----
try {
    Add-AppxPackage -Path $msix -ExternalLocation $AppFolder -ErrorAction Stop
    Write-Output 'INSTALL OK'
}
catch {
    Write-Output ('INSTALL FAIL: ' + $_.Exception.Message.Split("`n")[0])
}

Get-AppxPackage -Name NanaZip.Pkg | Select-Object PackageFullName, Status, InstallLocation | Format-List
