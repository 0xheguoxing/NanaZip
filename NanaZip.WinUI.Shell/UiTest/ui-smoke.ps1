#requires -Version 7.0
# Main-window UI smoke: opens a folder, exercises the sort / view / more
# controls through UI Automation, and captures before/after screenshots.
# Pure display path - no engine operation is triggered here.
param(
    [string]$Folder = "$env:TEMP\nz_ui\1210"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing

$exe = "D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.WinUI.Shell.exe"
Get-Process NanaZip.WinUI.Shell -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

if (-not ('NanaZipWin32' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class NanaZipWin32
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
}

$proc = Start-Process $exe -ArgumentList @('--open', $Folder) -PassThru
$auto = [System.Windows.Automation.AutomationElement]::RootElement

function Find-Window([int]$processId) {
    for ($i = 0; $i -lt 40; $i++) {
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
        $window = $auto.FindAll([System.Windows.Automation.TreeScope]::Children, $condition) |
            Where-Object { $_.Current.Name -eq 'NanaZip' } | Select-Object -First 1
        if ($window) { return $window }
        Start-Sleep -Milliseconds 400
    }
    return $null
}

function Find-ByName($root, [string]$name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-Element($element, [string]$label) {
    if (-not $element) { Write-Host "MISS: $label"; return }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Write-Host "INVOKE: $label"
    } catch {
        try {
            $point = $element.GetClickablePoint()
            [NanaZipWin32]::ShowWindow([IntPtr]0, 0) | Out-Null
            $element.SetFocus()
            $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            Write-Host "INVOKE-RETRY: $label"
        } catch {
            Write-Host ("FAIL: " + $label + " -> " + $_.Exception.Message)
        }
    }
}

function Save-Shot($window, [string]$path) {
    $hwnd = [IntPtr]$window.Current.NativeWindowHandle
    [NanaZipWin32]::ShowWindow($hwnd, 9) | Out-Null
    [NanaZipWin32]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 700

    $rect = $window.Current.BoundingRectangle
    $bitmap = New-Object System.Drawing.Bitmap([int]$rect.Width, [int]$rect.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bitmap.Size)
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
    Write-Host "SHOT: $path"
}

function Get-RowNames($window) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)
    return @($window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_.Current.Name) } |
        ForEach-Object { $_.Current.Name })
}

$window = Find-Window $proc.Id
if (-not $window) { Write-Host "FAIL: window not found"; exit 1 }
Start-Sleep -Milliseconds 900

Write-Host "--- rows (default: name asc) ---"
$defaultRows = Get-RowNames $window
$defaultRows | ForEach-Object { "  $_" }
Save-Shot $window "$env:TEMP\nz_ui_default.png"

Write-Host "--- sort by size desc ---"
Invoke-Element (Find-ByName $window '排序') '排序'
Start-Sleep -Milliseconds 600
Invoke-Element (Find-ByName $window '大小') '大小'
Start-Sleep -Milliseconds 800
$sortedRows = Get-RowNames $window
$sortedRows | ForEach-Object { "  $_" }
Save-Shot $window "$env:TEMP\nz_ui_sortedsize.png"

Write-Host "--- compact view ---"
Invoke-Element (Find-ByName $window '视图') '视图'
Start-Sleep -Milliseconds 600
Invoke-Element (Find-ByName $window '精简列表') '精简列表'
Start-Sleep -Milliseconds 800
Save-Shot $window "$env:TEMP\nz_ui_compact.png"

Write-Host "--- more menu ---"
$more = Find-ByName $window '更多'
if ($more) {
    $more.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 700
    $menuCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::MenuItem)
    $items = @($window.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants, $menuCondition) |
        ForEach-Object { $_.Current.Name })
    Write-Host ("MENU: " + ($items -join ' | '))
}

Stop-Process -Id $proc.Id -Force
Write-Host "DONE"
