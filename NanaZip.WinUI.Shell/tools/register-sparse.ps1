# Registers the sparse package identity for NanaZip.WinUI.Shell.
# Run on a normal desktop (needs the MSIX deployment stack; the DSH sandbox
# lacks the Msixvc support service and cannot stage packages).
# Usage: powershell.exe -File register-sparse.ps1 [app-folder]
param(
    [string]$AppFolder = "D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0"
)

$ErrorActionPreference = "Stop"
try {
    Add-Type -AssemblyName System.Runtime.WindowsRuntime | Out-Null
    [void][Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType = WindowsRuntime]
    [void][Windows.Management.Deployment.AddPackageOptions, Windows.Management.Deployment, ContentType = WindowsRuntime]

    $pm = New-Object Windows.Management.Deployment.PackageManager
    $manifest = Join-Path $AppFolder "NanaZip.Pkg.appxmanifest"
    if (-not (Test-Path $manifest)) { throw "manifest not found: $manifest" }

    $options = New-Object Windows.Management.Deployment.AddPackageOptions
    $options.AllowUnsigned = $true
    $options.ExternalLocationUri = New-Object Uri($AppFolder + "\")
    $op = $pm.AddPackageByUriAsync((New-Object Uri($manifest)), $options)

    $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
        $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
        $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperationWithProgress`2'
    })[0].MakeGenericMethod(@([Windows.Management.Deployment.DeploymentResult], [Windows.Management.Deployment.DeploymentProgress]))
    $task = $asTask.Invoke($null, @($op))
    $task.Wait()
    $result = $task.Result
    if ($result.IsRegistered) {
        Write-Output "SPARSE_REGISTER_OK (NanaZip.Pkg, Win11 modern context menu available)"
    } else {
        Write-Output ("SPARSE_REGISTER_FAIL: " + $result.ErrorText)
    }
    $pkg = Get-AppxPackage -Name "NanaZip.Pkg" -ErrorAction SilentlyContinue
    if ($pkg) { Write-Output ("QUERY_OK: " + $pkg.PackageFullName + " / " + $pkg.Status) }
} catch {
    Write-Output ("SPARSE_REGISTER_FAIL: " + $_.Exception.Message)
    $e = $_.Exception
    $depth = 0
    while ($e.InnerException -and $depth -lt 4) {
        $e = $e.InnerException
        Write-Output ("INNER" + $depth + ": " + $e.Message + " | HResult=0x" + ('{0:X8}' -f $e.HResult))
        $depth++
    }
}
