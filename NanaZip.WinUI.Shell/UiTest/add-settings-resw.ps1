# One-shot helper: append the settings-window resource keys to both .resw files.
$ErrorActionPreference = 'Stop'
$root = 'D:\app\build_all_app\NanaZip\NanaZip.WinUI.Shell\Strings'

$entries = @{
    'zh-Hans' = @(
        @('SettingsNavGeneral.Text', '常规'),
        @('SettingsNavContext.Text', '右键菜单'),
        @('SettingsNavArchive.Text', '压缩与解压'),
        @('SettingsNavSystem.Text', '系统集成'),
        @('SettingsLanguage.Header', '界面语言'),
        @('SettingsLanguageAuto.Content', '跟随系统'),
        @('SettingsLanguageZh.Content', '中文（简体）'),
        @('SettingsLanguageEn.Content', 'English'),
        @('SettingsLanguageHint.Text', '语言同时写入经典引擎的 Lang 与壳的资源语言，重启后生效。'),
        @('SettingsSectionBehavior.Text', '行为'),
        @('SettingsExtractOnOpen.Header', '打开压缩包时自动解压'),
        @('SettingsContextTitle.Text', '右键菜单'),
        @('SettingsContextHint.Text', '这些开关直接写入 HKCU\Software\NanaZip\Options，与经典版共用同一份配置。'),
        @('SettingsContextCommands.Text', '显示的命令'),
        @('SettingsCmdOpen.Content', '打开压缩包'),
        @('SettingsCmdTest.Content', '测试压缩包'),
        @('SettingsCmdExtract.Content', '解压文件…'),
        @('SettingsCmdExtractHere.Content', '解压到当前位置'),
        @('SettingsCmdExtractHereSmart.Content', '智能解压'),
        @('SettingsCmdExtractTo.Content', '解压到指定文件夹'),
        @('SettingsCmdCompress.Content', '添加到压缩包…'),
        @('SettingsCmdCompress7z.Content', '添加到 "*.7z"'),
        @('SettingsCmdCompressZip.Content', '添加到 "*.zip"'),
        @('SettingsCmdHash.Content', '哈希值（CRC-32 / SHA-256…）'),
        @('SettingsContextStyle.Text', '菜单样式'),
        @('SettingsCascaded.Header', '使用级联子菜单'),
        @('SettingsMenuIcons.Header', '菜单项显示图标'),
        @('SettingsElimDup.Header', '解压时消除多余的根目录'),
        @('SettingsResetContext.Content', '恢复默认'),
        @('SettingsContextApplyHint.Text', '改动立即写入注册表；资源管理器若未刷新，右键菜单会在下次刷新时更新。'),
        @('SettingsArchiveTitle.Text', '压缩与解压'),
        @('SettingsSectionCompression.Text', '压缩默认值'),
        @('SettingsLevel.Header', '压缩级别'),
        @('SettingsEncryptHeaders.Header', '加密文件名（仅 7z）'),
        @('SettingsPreserveNtfs.Header', '保留 NTFS 权限与属性'),
        @('SettingsSectionExtraction.Text', '解压默认值'),
        @('SettingsOverwrite.Header', '覆盖策略'),
        @('SettingsOverwriteAsk.Content', '每次询问'),
        @('SettingsOverwriteReplace.Content', '覆盖已有文件'),
        @('SettingsOverwriteSkip.Content', '跳过已有文件'),
        @('SettingsOverwriteRename.Content', '自动重命名'),
        @('SettingsOpenFolder.Header', '解压完成后打开目标文件夹'),
        @('SettingsSplitDest.Header', '分割文件解到独立文件夹'),
        @('SettingsSystemTitle.Text', '系统集成')
    )
    'en-US' = @(
        @('SettingsNavGeneral.Text', 'General'),
        @('SettingsNavContext.Text', 'Context menu'),
        @('SettingsNavArchive.Text', 'Compression'),
        @('SettingsNavSystem.Text', 'Integration'),
        @('SettingsLanguage.Header', 'Language'),
        @('SettingsLanguageAuto.Content', 'Follow system'),
        @('SettingsLanguageZh.Content', '中文（简体）'),
        @('SettingsLanguageEn.Content', 'English'),
        @('SettingsLanguageHint.Text', 'Language is written to both the classic engine and the shell; a restart applies it.'),
        @('SettingsSectionBehavior.Text', 'Behaviour'),
        @('SettingsExtractOnOpen.Header', 'Extract automatically when opening an archive'),
        @('SettingsContextTitle.Text', 'Context menu'),
        @('SettingsContextHint.Text', 'These switches write to HKCU\Software\NanaZip\Options, shared with the classic build.'),
        @('SettingsContextCommands.Text', 'Commands'),
        @('SettingsCmdOpen.Content', 'Open archive'),
        @('SettingsCmdTest.Content', 'Test archive'),
        @('SettingsCmdExtract.Content', 'Extract files…'),
        @('SettingsCmdExtractHere.Content', 'Extract Here'),
        @('SettingsCmdExtractHereSmart.Content', 'Extract Here (Smart)'),
        @('SettingsCmdExtractTo.Content', 'Extract to folder'),
        @('SettingsCmdCompress.Content', 'Add to archive…'),
        @('SettingsCmdCompress7z.Content', 'Add to "*.7z"'),
        @('SettingsCmdCompressZip.Content', 'Add to "*.zip"'),
        @('SettingsCmdHash.Content', 'Checksums (CRC-32 / SHA-256…)'),
        @('SettingsContextStyle.Text', 'Menu style'),
        @('SettingsCascaded.Header', 'Use cascaded submenu'),
        @('SettingsMenuIcons.Header', 'Show icons in the menu'),
        @('SettingsElimDup.Header', 'Eliminate duplicate root folder on extract'),
        @('SettingsResetContext.Content', 'Restore defaults'),
        @('SettingsContextApplyHint.Text', 'Changes are written immediately; File Explorer picks them up on its next refresh.'),
        @('SettingsArchiveTitle.Text', 'Compression'),
        @('SettingsSectionCompression.Text', 'Compression defaults'),
        @('SettingsLevel.Header', 'Compression level'),
        @('SettingsEncryptHeaders.Header', 'Encrypt file names (7z only)'),
        @('SettingsPreserveNtfs.Header', 'Preserve NTFS permissions and attributes'),
        @('SettingsSectionExtraction.Text', 'Extraction defaults'),
        @('SettingsOverwrite.Header', 'Overwrite policy'),
        @('SettingsOverwriteAsk.Content', 'Ask every time'),
        @('SettingsOverwriteReplace.Content', 'Replace existing files'),
        @('SettingsOverwriteSkip.Content', 'Skip existing files'),
        @('SettingsOverwriteRename.Content', 'Auto rename'),
        @('SettingsOpenFolder.Header', 'Open the target folder after extraction'),
        @('SettingsSplitDest.Header', 'Extract split volumes into separate folders'),
        @('SettingsSystemTitle.Text', 'Integration')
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