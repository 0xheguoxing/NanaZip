# Packs and signs the sparse identity package for a deployment folder.
# Runs on the build machine only (needs makeappx + signtool from the Windows SDK
# build tools). The produced NanaZip.Pkg.msix + NanaZipDev.cer are shipped inside
# the deployment folder so install.ps1 needs nothing but Windows itself.
param(
    [Parameter(Mandatory = $true)][string]$AppFolder,
    [string]$Publisher = 'CN=NanaZip Dev'
)

$ErrorActionPreference = 'Stop'
$AppFolder = (Resolve-Path $AppFolder).Path

$makeappx = 'D:\CSharp_packages\nuget\microsoft.windows.sdk.buildtools\10.0.26100.9457\bin\10.0.26100.0\x64\makeappx.exe'
$signtool = 'D:\CSharp_packages\nuget\microsoft.windows.sdk.buildtools\10.0.26100.9457\bin\10.0.26100.0\x64\signtool.exe'

if (-not (Test-Path $makeappx)) {
    $found = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -First 1
    if ($found) { $makeappx = $found.FullName }
}
if (-not (Test-Path $signtool)) {
    $found = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -First 1
    if ($found) { $signtool = $found.FullName }
}
if (-not (Test-Path $makeappx)) { throw 'makeappx.exe not found (install Windows SDK build tools)' }
if (-not (Test-Path $signtool)) { throw 'signtool.exe not found (install Windows SDK build tools)' }

$tempRoot = if ($env:TEMP) { $env:TEMP } else { [System.IO.Path]::GetTempPath() }
$work = Join-Path $tempRoot ('nz_pack_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path (Join-Path $work 'stage\Assets') -Force | Out-Null

try {
    Copy-Item (Join-Path $AppFolder 'AppxManifest.xml') (Join-Path $work 'stage\AppxManifest.xml')
    $logos = @(Get-ChildItem (Join-Path $AppFolder 'Assets') -File |
        Where-Object { $_.Name -like 'PackageLogo*.png' })
    if (-not $logos) { throw "no PackageLogo*.png in $AppFolder\Assets" }
    foreach ($logo in $logos) {
        Copy-Item $logo.FullName (Join-Path $work ('stage\Assets\' + $logo.Name))
    }

    # 开发证书：没有就建一个（当前用户，无需管理员）
    $cert = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object { $_.Subject -eq $Publisher } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type Custom -Subject $Publisher `
            -KeyUsage DigitalSignature -FriendlyName 'NanaZip Sparse Dev' `
            -CertStoreLocation 'Cert:\CurrentUser\My' `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    }

    $cerPath = Join-Path $AppFolder 'NanaZipDev.cer'
    Export-Certificate -Cert $cert -FilePath $cerPath -Force | Out-Null

    $msix = Join-Path $AppFolder 'NanaZip.Pkg.msix'
    Remove-Item $msix -Force -ErrorAction SilentlyContinue
    & $makeappx pack /o /nv /d (Join-Path $work 'stage') /p $msix | Out-Null
    if (-not (Test-Path $msix)) { throw 'makeappx failed' }

    $pfx = Join-Path $work 'dev.pfx'
    $password = ConvertTo-SecureString -String 'NanaZip!' -Force -AsPlainText
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $password | Out-Null
    & $signtool sign /fd SHA256 /f $pfx /p 'NanaZip!' $msix | Out-Null

    Write-Output ("PACK_OK msix=" + (Get-Item $msix).Length + " bytes cer=" + (Get-Item $cerPath).Length + " bytes")
    Write-Output ("cert thumbprint=" + $cert.Thumbprint)
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}