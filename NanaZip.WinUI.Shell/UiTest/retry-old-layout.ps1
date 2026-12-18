# Recreates the exact layout that registered successfully this morning
# (manifest v1.0.0.0, Executable=NanaZip.WinUI.Shell.exe) and retries.
$ErrorActionPreference = 'Stop'
$app = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0'

$old = git -C 'D:\app\build_all_app\NanaZip' show '8d6f7d9~1:NanaZip.WinUI.Shell/Identity/NanaZip.Pkg.appxmanifest'
$text = $old -join "`r`n"
Write-Output ("manifest length: " + $text.Length)

# 用旧清单临时替换包目录里的清单（备份当前版本）
Copy-Item (Join-Path $app 'AppxManifest.xml') (Join-Path $app 'AppxManifest.xml.new') -Force
[System.IO.File]::WriteAllText((Join-Path $app 'AppxManifest.xml'), $text, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item (Join-Path $app 'NanaZip.exe') (Join-Path $app 'NanaZip.WinUI.Shell.exe') -Force

Add-Type -AssemblyName System.Runtime.WindowsRuntime | Out-Null
[void][Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType = WindowsRuntime]
[void][Windows.Management.Deployment.AddPackageOptions, Windows.Management.Deployment, ContentType = WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperationWithProgress`2'
})[0].MakeGenericMethod(@([Windows.Management.Deployment.DeploymentResult], [Windows.Management.Deployment.DeploymentProgress]))

$pm = New-Object Windows.Management.Deployment.PackageManager
$options = New-Object Windows.Management.Deployment.AddPackageOptions
$options.AllowUnsigned = $true
$options.ExternalLocationUri = [uri]('file:///' + ($app -replace '\\', '/') + '/')
try {
    $op = $pm.AddPackageByUriAsync([uri]('file:///' + ($app -replace '\\', '/') + '/AppxManifest.xml'), $options)
    $task = $asTask.Invoke($null, @($op))
    $task.Wait()
    $result = $task.Result
    Write-Output ('OLD-LAYOUT OK=' + $result.IsRegistered + ' err=' + $result.ErrorText)
}
catch {
    Write-Output ('OLD-LAYOUT EX: ' + $_.Exception.Message.Split("`n")[0])
}

# 还原
Remove-Item (Join-Path $app 'NanaZip.WinUI.Shell.exe') -Force -ErrorAction SilentlyContinue
Move-Item (Join-Path $app 'AppxManifest.xml.new') (Join-Path $app 'AppxManifest.xml') -Force
Get-AppxPackage -Name NanaZip.Pkg | Select-Object PackageFullName, Status