# Diagnostic: does double-click navigation still work after the list styling change?
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$exe = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.WinUI.Shell.exe'
$archive = "$env:TEMP\NanaZipShellSmoke\sample.7z"

Get-Process NanaZip.WinUI.Shell -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$proc = Start-Process $exe -ArgumentList @('--open', $archive) -PassThru
$auto = [System.Windows.Automation.AutomationElement]::RootElement

$window = $null
for ($i = 0; $i -lt 40 -and -not $window; $i++) {
    Start-Sleep -Milliseconds 400
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $window = $auto.FindAll([System.Windows.Automation.TreeScope]::Children, $condition) |
        Where-Object { $_.Current.Name -eq 'NanaZip' } | Select-Object -First 1
}
if (-not $window) { Write-Host 'FAIL: window'; exit 1 }
Start-Sleep -Milliseconds 1200

function Dump-List($w) {
    $listCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'FileList')
    $list = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $listCondition)
    if (-not $list) { Write-Host 'no FileList'; return }
    Write-Host ("--- list children (" + $list.Current.ControlType.ProgrammaticName + ") ---")
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $child = $walker.GetFirstChild($list)
    $count = 0
    while ($child -and $count -lt 10) {
        Write-Host ("  [{0}] '{1}' class={2}" -f $child.Current.ControlType.ProgrammaticName, $child.Current.Name, $child.Current.ClassName)
        $child = $walker.GetNextSibling($child)
        $count++
    }
    Write-Host ("list item count (by ListItem type): " + $list.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))).Count)
}

function Get-Address($w) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'AddressBox')
    $box = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if (-not $box) { return '<none>' }
    try { return $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return $box.Current.Name }
}

Write-Host ("address before: " + (Get-Address $window))
Dump-List $window

# double-click the "src" row
$nameCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::NameProperty, 'src')
$row = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)
if (-not $row) { Write-Host 'FAIL: src row not found'; Stop-Process -Id $proc.Id -Force; exit 1 }
Write-Host ("src element: " + $row.Current.ControlType.ProgrammaticName + " rect=" + $row.Current.BoundingRectangle)
$row.SetFocus()
Start-Sleep -Milliseconds 300
$rect = $row.Current.BoundingRectangle
$point = New-Object System.Windows.Point(($rect.X + $rect.Width / 2), ($rect.Y + $rect.Height / 2))
# ListItem 不支持 Invoke，直接双击
# 用鼠标双击（UIA 没有双击模式）
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class NzMouse { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e); }'
[NzMouse]::ShowWindow([IntPtr]$window.Current.NativeWindowHandle, 9) | Out-Null
[NzMouse]::SetForegroundWindow([IntPtr]$window.Current.NativeWindowHandle) | Out-Null
Start-Sleep -Milliseconds 700
[NzMouse]::SetCursorPos([int]$point.X, [int]$point.Y) | Out-Null
Start-Sleep -Milliseconds 200
[NzMouse]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
[NzMouse]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 80
[NzMouse]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
[NzMouse]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 1200

Write-Host ("address after: " + (Get-Address $window))
Dump-List $window

Stop-Process -Id $proc.Id -Force
Write-Host 'DONE'