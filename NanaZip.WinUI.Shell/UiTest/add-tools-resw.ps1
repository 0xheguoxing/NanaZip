# One-shot helper: append the external-tools resource keys to both .resw files.
$ErrorActionPreference = 'Stop'
$root = 'D:\app\build_all_app\NanaZip\NanaZip.WinUI.Shell\Strings'

$entries = @{
    'zh-Hans' = @(
        @('SettingsSectionTools.Text', '外部工具'),
        @('SettingsToolsHint.Text', '与经典版共用 HKCU\Software\NanaZip\FM 下的 Viewer / Editor / Diff 设置。'),
        @('SettingsViewer.Header', '查看器'),
        @('SettingsEditor.Header', '编辑器'),
        @('SettingsDiff.Header', '比较工具'),
        @('SettingsBrowse.Content', '浏览…')
    )
    'en-US' = @(
        @('SettingsSectionTools.Text', 'External tools'),
        @('SettingsToolsHint.Text', 'Viewer / Editor / Diff are shared with the classic build at HKCU\Software\NanaZip\FM.'),
        @('SettingsViewer.Header', 'Viewer'),
        @('SettingsEditor.Header', 'Editor'),
        @('SettingsDiff.Header', 'Diff tool'),
        @('SettingsBrowse.Content', 'Browse…')
    )
}

foreach ($language in $entries.Keys) {
    $path = Join-Path (Join-Path $root $language) 'Resources.resw'
    $content = Get-Content $path -Raw
    $added = 0
    foreach ($pair in $entries[$language]) {
        $key = $pair[0]
        $value = $pair[1]
        if ($content -match [regex]::Escape('name="' + $key + '"')) {
            continue
        }

        $line = '  <data name="{0}" xml:space="preserve"><value>{1}</value></data>' -f $key, $value
        $content = $content.Replace('</root>', $line + "`r`n" + '</root>')
        $added++
    }

    if ($added -gt 0) {
        Set-Content -Path $path -Value $content -NoNewline
    }

    Write-Output ("{0}: added {1} keys" -f $language, $added)
}