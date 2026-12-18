# One-shot helper: append missing x:Uid resource keys to both .resw files.
$ErrorActionPreference = 'Stop'
$root = 'D:\app\build_all_app\NanaZip\NanaZip.WinUI.Shell\Strings'

$entries = @{
    'zh-Hans' = @(
        @('AboutAppName.Text', 'NanaZip'),
        @('CopyPathTitle.Text', '复制路径'),
        @('PasswordTitle.Text', '需要密码'),
        @('PasswordHint.Text', '该压缩包已加密，请输入密码后重试。'),
        @('PasswordBox.Header', '密码'),
        @('ProgressTitle.Text', '正在处理'),
        @('ProgressPreparing.Text', '准备中…'),
        @('LevelStore.Content', '存储（最快）'),
        @('LevelFast.Content', '快速'),
        @('LevelNormal.Content', '标准'),
        @('LevelBetter.Content', '较好'),
        @('LevelUltra.Content', '极限（最慢）'),
        @('OverwriteReplace.Content', '覆盖已有文件'),
        @('OverwriteSkip.Content', '跳过已有文件'),
        @('OverwriteRename.Content', '自动重命名'),
        @('SortByName.Text', '名称'),
        @('SortBySize.Text', '大小'),
        @('SortByPacked.Text', '压缩后'),
        @('SortByRatio.Text', '比率'),
        @('SortByModified.Text', '修改时间'),
        @('SortAscending.Text', '升序'),
        @('SortDescending.Text', '降序'),
        @('ViewDetails.Text', '详细信息'),
        @('ViewCompact.Text', '精简列表'),
        @('MoreRefresh.Text', '刷新'),
        @('MoreSelectAll.Text', '全选'),
        @('MoreReveal.Text', '在资源管理器中显示'),
        @('MoreAbout.Text', '关于'),
        @('MoreSettings.Text', '设置')
    )
    'en-US' = @(
        @('AboutAppName.Text', 'NanaZip'),
        @('CopyPathTitle.Text', 'Copy Path'),
        @('PasswordTitle.Text', 'Password required'),
        @('PasswordHint.Text', 'This archive is encrypted. Enter the password to continue.'),
        @('PasswordBox.Header', 'Password'),
        @('ProgressTitle.Text', 'Working'),
        @('ProgressPreparing.Text', 'Preparing…'),
        @('LevelStore.Content', 'Store (fastest)'),
        @('LevelFast.Content', 'Fast'),
        @('LevelNormal.Content', 'Normal'),
        @('LevelBetter.Content', 'Better'),
        @('LevelUltra.Content', 'Ultra (slowest)'),
        @('OverwriteReplace.Content', 'Replace existing files'),
        @('OverwriteSkip.Content', 'Skip existing files'),
        @('OverwriteRename.Content', 'Auto rename'),
        @('SortByName.Text', 'Name'),
        @('SortBySize.Text', 'Size'),
        @('SortByPacked.Text', 'Packed'),
        @('SortByRatio.Text', 'Ratio'),
        @('SortByModified.Text', 'Modified'),
        @('SortAscending.Text', 'Ascending'),
        @('SortDescending.Text', 'Descending'),
        @('ViewDetails.Text', 'Details'),
        @('ViewCompact.Text', 'Compact list'),
        @('MoreRefresh.Text', 'Refresh'),
        @('MoreSelectAll.Text', 'Select all'),
        @('MoreReveal.Text', 'Show in File Explorer'),
        @('MoreAbout.Text', 'About'),
        @('MoreSettings.Text', 'Settings')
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