# Decisive test: can this machine register ANY sparse package right now?
# Uses Microsoft's minimal identity-only manifest (no shell extensions).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime | Out-Null
[void][Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType = WindowsRuntime]
[void][Windows.Management.Deployment.AddPackageOptions, Windows.Management.Deployment, ContentType = WindowsRuntime]

$dir = 'C:\Temp\nz_minimal_sparse'
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $dir 'Assets') -Force | Out-Null

$manifest = @'
<?xml version="1.0" encoding="utf-8"?>
<Package
  xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
  xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
  xmlns:uap10="http://schemas.microsoft.com/appx/manifest/uap/windows10/10"
  xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
  IgnorableNamespaces="uap uap10 rescap">
  <Identity Name="NanaZip.SparseProbe" Publisher="CN=NanaZip Dev" Version="1.0.0.0" />
  <Properties>
    <DisplayName>NanaZip Sparse Probe</DisplayName>
    <PublisherDisplayName>NanaZip Dev</PublisherDisplayName>
    <Logo>Assets\logo.png</Logo>
    <uap10:AllowExternalContent>true</uap10:AllowExternalContent>
  </Properties>
  <Resources>
    <Resource Language="en-us" />
  </Resources>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
    <rescap:Capability Name="unvirtualizedResources" />
  </Capabilities>
  <Applications>
    <Application Id="Probe" Executable="NanaZip.exe" uap10:TrustLevel="mediumIL" uap10:RuntimeBehavior="win32App">
      <uap:VisualElements AppListEntry="none" DisplayName="Probe" Description="Probe" BackgroundColor="transparent" Square150x150Logo="Assets\logo.png" Square44x44Logo="Assets\logo.png" />
    </Application>
  </Applications>
</Package>
'@
[System.IO.File]::WriteAllText((Join-Path $dir 'AppxManifest.xml'), $manifest, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\Assets\PackageLogo.png' (Join-Path $dir 'Assets\logo.png')
Copy-Item 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.exe' (Join-Path $dir 'NanaZip.exe')

$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperationWithProgress`2'
})[0].MakeGenericMethod(@([Windows.Management.Deployment.DeploymentResult], [Windows.Management.Deployment.DeploymentProgress]))

$pm = New-Object Windows.Management.Deployment.PackageManager
$options = New-Object Windows.Management.Deployment.AddPackageOptions
$options.AllowUnsigned = $true
$options.ExternalLocationUri = [uri]('file:///' + ($dir -replace '\\', '/') + '/')
try {
    $op = $pm.AddPackageByUriAsync([uri]('file:///' + ($dir -replace '\\', '/') + '/AppxManifest.xml'), $options)
    $task = $asTask.Invoke($null, @($op))
    $task.Wait()
    $result = $task.Result
    Write-Output ('PROBE OK=' + $result.IsRegistered + ' err=' + $result.ErrorText)
}
catch {
    Write-Output ('PROBE EX: ' + $_.Exception.Message.Split("`n")[0])
}

Get-AppxPackage -Name NanaZip.SparseProbe | Select-Object PackageFullName, Status | Format-List