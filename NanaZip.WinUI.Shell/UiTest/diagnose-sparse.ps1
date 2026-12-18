# Diagnose which manifest shape the sparse registration accepts.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime | Out-Null
[void][Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType = WindowsRuntime]
[void][Windows.Management.Deployment.AddPackageOptions, Windows.Management.Deployment, ContentType = WindowsRuntime]

$app = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0'
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperationWithProgress`2'
})[0].MakeGenericMethod(@([Windows.Management.Deployment.DeploymentResult], [Windows.Management.Deployment.DeploymentProgress]))

function Try-Register([string]$manifestPath, [string]$label) {
    $pm = New-Object Windows.Management.Deployment.PackageManager
    $options = New-Object Windows.Management.Deployment.AddPackageOptions
    $options.AllowUnsigned = $true
    $options.ExternalLocationUri = [uri]("file:///" + ($app -replace '\\', '/') + "/")
    try {
        $op = $pm.AddPackageByUriAsync([uri]("file:///" + ($manifestPath -replace '\\', '/')), $options)
        $task = $asTask.Invoke($null, @($op))
        $task.Wait()
        $result = $task.Result
        Write-Output ("[{0}] OK={1} err={2}" -f $label, $result.IsRegistered, $result.ErrorText)
    }
    catch {
        $message = $_.Exception.Message.Split("`n")[0]
        Write-Output ("[{0}] EX: {1}" -f $label, $message)
    }
}

# A: 当前清单（AllowExternalContent + NanaZip.exe）
Try-Register (Join-Path $app 'AppxManifest.xml') 'A-current'

# B: 去掉 AllowExternalContent
$dirB = Join-Path $env:TEMP 'nz_varB'
New-Item -ItemType Directory -Force -Path $dirB | Out-Null
$textB = Get-Content (Join-Path $app 'AppxManifest.xml') -Raw
$textB = $textB -replace '\s*<uap10:AllowExternalContent>true</uap10:AllowExternalContent>\s*', "`r`n"
[System.IO.File]::WriteAllText((Join-Path $dirB 'AppxManifest.xml'), $textB, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item (Join-Path $app 'Assets') (Join-Path $dirB 'Assets') -Recurse -Force
Try-Register (Join-Path $dirB 'AppxManifest.xml') 'B-no-external-flag'

# C: 旧清单形态（NanaZip.WinUI.Shell.exe），并临时造一个同名的壳副本
$dirC = Join-Path $env:TEMP 'nz_varC'
New-Item -ItemType Directory -Force -Path $dirC | Out-Null
$oldManifest = git -C 'D:\app\build_all_app\NanaZip' show 'HEAD~1:NanaZip.WinUI.Shell/Identity/NanaZip.Pkg.appxmanifest'
$oldText = ($oldManifest -join "`r`n")
[System.IO.File]::WriteAllText((Join-Path $dirC 'AppxManifest.xml'), $oldText, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item (Join-Path $app 'Assets') (Join-Path $dirC 'Assets') -Recurse -Force
Copy-Item (Join-Path $app 'NanaZip.exe') (Join-Path $app 'NanaZip.WinUI.Shell.exe') -Force
Try-Register (Join-Path $dirC 'AppxManifest.xml') 'C-old-shape'
Remove-Item (Join-Path $app 'NanaZip.WinUI.Shell.exe') -Force -ErrorAction SilentlyContinue