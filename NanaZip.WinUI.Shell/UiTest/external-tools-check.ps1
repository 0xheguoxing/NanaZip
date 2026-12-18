# Verifies the external-tool path round-trip: type into the viewer box and
# confirm it lands in HKCU\Software\NanaZip\FM\Viewer.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$exe = 'D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.WinUI.Shell.exe'
Get-Process NanaZip.WinUI.Shell -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$proc = Start-Process $exe -PassThru
$auto = [System.Windows.Automation.AutomationElement]::RootElement

function Find-Window([string]$title) {
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 400
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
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

$main = Find-Window 'NanaZip'
(Find-ByName $main '设置').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$settings = Find-Window '设置 - NanaZip'
if (-not $settings) { Write-Host 'FAIL: settings'; exit 1 }
Start-Sleep -Milliseconds 800

(Find-ByName $settings '系统集成').GetCurrentPattern(
    [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 600

$viewer = Find-ByName $settings '查看器路径'
if (-not $viewer) { Write-Host 'FAIL: viewer box'; exit 1 }
$value = $viewer.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
$value.SetValue('D:\tools\demo-viewer.exe')
Start-Sleep -Milliseconds 800

$stored = (Get-ItemProperty 'HKCU:\Software\NanaZip\FM' -ErrorAction SilentlyContinue).Viewer
Write-Host ("registry FM\Viewer = '" + $stored + "'")

# 清空恢复
$value.SetValue('')
Start-Sleep -Milliseconds 600
$after = (Get-ItemProperty 'HKCU:\Software\NanaZip\FM' -ErrorAction SilentlyContinue).Viewer
Write-Host ("after clear           = '" + $after + "' (期望为空)")

Stop-Process -Id $proc.Id -Force
Write-Host 'DONE'