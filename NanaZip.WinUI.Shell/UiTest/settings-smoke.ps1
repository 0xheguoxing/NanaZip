# Settings window smoke: opens settings, walks all four pages, toggles one
# context-menu command and verifies the registry round-trip, then restores it.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing

$exe = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.WinUI.Shell.exe'
$optionsKey = 'HKCU:\Software\NanaZip\Options'

if (-not ('NzWin32' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class NzWin32
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
}

Get-Process NanaZip.WinUI.Shell -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$before = $null
if (Test-Path $optionsKey) { $before = (Get-ItemProperty $optionsKey -ErrorAction SilentlyContinue).ContextMenu }
Write-Host ("registry ContextMenu before: " + $(if ($null -eq $before) { '<absent>' } else { "0x{0:X8}" -f $before }))

$proc = Start-Process $exe -PassThru
$auto = [System.Windows.Automation.AutomationElement]::RootElement

function Find-Window([string]$title, [int]$processId, [int]$tries = 40) {
    for ($i = 0; $i -lt $tries; $i++) {
        Start-Sleep -Milliseconds 400
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
        $found = $auto.FindAll([System.Windows.Automation.TreeScope]::Children, $condition) |
            Where-Object { $_.Current.Name -eq $title } | Select-Object -First 1
        if ($found) { return $found }
    }
    return $null
}

function Find-ByName($root, [string]$name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-El($element, [string]$label) {
    if (-not $element) { Write-Host "MISS: $label"; return }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Write-Host "INVOKE: $label"
    } catch { Write-Host ("FAIL: $label -> " + $_.Exception.Message) }
}

function Shot($window, [string]$path) {
    $hwnd = [IntPtr]$window.Current.NativeWindowHandle
    [NzWin32]::ShowWindow($hwnd, 9) | Out-Null
    [NzWin32]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 600
    $rect = $window.Current.BoundingRectangle
    $bitmap = New-Object System.Drawing.Bitmap([int]$rect.Width, [int]$rect.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bitmap.Size)
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
    Write-Host "SHOT: $path"
}

$main = Find-Window 'NanaZip' $proc.Id
if (-not $main) { Write-Host 'FAIL: main window'; exit 1 }
Invoke-El (Find-ByName $main '设置') '设置'

$settings = Find-Window '设置 - NanaZip' $proc.Id
if (-not $settings) { Write-Host 'FAIL: settings window'; exit 1 }
Start-Sleep -Milliseconds 800
Shot $settings "$env:TEMP\nz_settings_general.png"

foreach ($page in @('右键菜单', '压缩与解压', '系统集成')) {
    $item = Find-ByName $settings $page
    if (-not $item) { Write-Host "MISS page: $page"; continue }
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 700
    $name = switch ($page) { '右键菜单' { 'context' } '压缩与解压' { 'archive' } default { 'system' } }
    Shot $settings "$env:TEMP\nz_settings_$name.png"
}

# 回到右键菜单页，取消"测试压缩包"，验证注册表变化
$item = Find-ByName $settings '右键菜单'
$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 600
$test = Find-ByName $settings '测试压缩包'
if ($test) {
    $toggle = $test.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    Write-Host ("toggle before: " + $toggle.Current.ToggleState)
    $toggle.Toggle()
    Start-Sleep -Milliseconds 700
    Write-Host ("toggle after: " + $toggle.Current.ToggleState)
} else { Write-Host 'MISS: 测试压缩包' }

$after = (Get-ItemProperty $optionsKey -ErrorAction SilentlyContinue).ContextMenu
if ($null -eq $after) { Write-Host 'registry ContextMenu after: <absent>' }
else {
    Write-Host ("registry ContextMenu after: 0x{0:X8}" -f $after)
    Write-Host ("test-archive bit(0x10) enabled: " + ((([uint32]$after) -band 0x10) -ne 0))
}

# 还原
if ($test) {
    $test.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 500
}

Invoke-El (Find-ByName $settings '关闭') '关闭'
Start-Sleep -Milliseconds 500
Stop-Process -Id $proc.Id -Force
Write-Host 'DONE'