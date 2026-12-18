# Opens a folder, right-clicks a file, and screenshots the desktop so we can see
# whether the NanaZip group is present in the Windows 11 context menu.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing

if (-not ('NzInput' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class NzInput
{
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
}

$folder = Join-Path $env:TEMP 'nz_ctx_verify'
$target = Join-Path $folder '1210.zip'
if (-not (Test-Path $target)) { throw "missing $target" }

Start-Process explorer.exe $folder
Start-Sleep -Seconds 3

$auto = [System.Windows.Automation.AutomationElement]::RootElement
$window = $null
for ($i = 0; $i -lt 30 -and -not $window; $i++) {
    Start-Sleep -Milliseconds 400
    $window = $auto.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ClassName -eq 'CabinetWClass' -and $_.Current.Name -like '*nz_ctx_verify*' } |
        Select-Object -First 1
}
if (-not $window) { throw 'explorer window not found' }

$hwnd = [IntPtr]$window.Current.NativeWindowHandle
[NzInput]::ShowWindow($hwnd, 9) | Out-Null
[NzInput]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 800

$nameCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::NameProperty, '1210.zip')
$item = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)
if (-not $item) { throw 'item not found' }
$rect = $item.Current.BoundingRectangle
$point = New-Object System.Drawing.Point([int]($rect.X + 60), [int]($rect.Y + $rect.Height / 2))
Write-Output ("right-click at " + $point)

[NzInput]::SetCursorPos($point.X, $point.Y) | Out-Null
Start-Sleep -Milliseconds 200
[NzInput]::mouse_event(0x0008, 0, 0, 0, [IntPtr]::Zero)   # right down
[NzInput]::mouse_event(0x0010, 0, 0, 0, [IntPtr]::Zero)   # right up
Start-Sleep -Milliseconds 1500

$bitmap = New-Object System.Drawing.Bitmap(1920, 1080)

$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.CopyFromScreen(0, 0, 0, 0, $bitmap.Size)
$out = Join-Path $env:TEMP 'nz_ctx_verify.png'
$bitmap.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$graphics.Dispose(); $bitmap.Dispose()
Write-Output "SHOT: $out"

# 打印菜单里找到的项，便于确认
$menuItems = $auto.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::MenuItem)))
foreach ($menuItem in $menuItems) {
    try { Write-Output ("  MENU: " + $menuItem.Current.Name) } catch { }
}

[NzInput]::mouse_event(0x0008, 0, 0, 0, [IntPtr]::Zero)
[NzInput]::mouse_event(0x0010, 0, 0, 0, [IntPtr]::Zero)   # 关掉菜单
Write-Output 'DONE'