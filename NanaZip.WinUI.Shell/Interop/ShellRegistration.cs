using Microsoft.Win32;
using System.IO;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Registers file associations and static context-menu verbs under HKCU
/// (no admin, no package identity). This is the fallback path when the
/// sparse package cannot be registered; Win11 shows these verbs in the
/// classic "显示更多选项" menu.
/// </summary>
public static class ShellRegistration
{
    private const string ProgId = "NanaZip.Shell.Archive";
    private static readonly string[] Extensions =
    {
        ".7z", ".zip", ".xz", ".tar", ".gz", ".bz2", ".zst", ".wim",
    };

    /// <summary>当前进程的可执行文件（即壳本身，改名前是 NanaZip.WinUI.Shell.exe）。</summary>
    private static string ExePath =>
        Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, "NanaZip.exe");

    /// <summary>Registers ProgID, extension links, and static verbs.</summary>
    public static string RegisterAll()
    {
        try
        {
            var exe = ExePath;
            if (!File.Exists(exe))
            {
                return $"注册失败：未找到 {exe}";
            }

            // ProgID: 打开方式列表里显示的名字与命令
            using (var progId = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\{ProgId}"))
            {
                progId.SetValue(null, "NanaZip 压缩包");
                using var icon = progId.CreateSubKey("DefaultIcon");
                icon.SetValue(null, exe);
                using var command = progId.CreateSubKey(@"shell\open\command");
                command.SetValue(null, $"\"{exe}\" \"%1\"");
            }

            // 扩展名 → OpenWithProgids（出现在"打开方式"候选里）
            foreach (var extension in Extensions)
            {
                using var key = Registry.CurrentUser.CreateSubKey(
                    $@"Software\Classes\{extension}\OpenWithProgids");
                key.SetValue(ProgId, string.Empty);
            }

            // 静态右键动词：文件用 NanaZip 打开；目录用 NanaZip 浏览/压缩
            using (var fileVerb = Registry.CurrentUser.CreateSubKey(
                @"Software\Classes\*\shell\NanaZipOpen"))
            {
                fileVerb.SetValue(null, "用 NanaZip 打开");
                fileVerb.SetValue("Icon", exe);
                using var command = fileVerb.CreateSubKey("command");
                command.SetValue(null, $"\"{exe}\" \"%1\"");
            }

            using (var directoryVerb = Registry.CurrentUser.CreateSubKey(
                @"Software\Classes\Directory\shell\NanaZipCompress"))
            {
                directoryVerb.SetValue(null, "用 NanaZip 压缩");
                directoryVerb.SetValue("Icon", exe);
                using var command = directoryVerb.CreateSubKey("command");
                command.SetValue(null, $"\"{exe}\" \"%1\"");
            }

            return "注册成功（HKCU）：关联 8 种扩展名 + 经典右键菜单已生效。";
        }
        catch (Exception ex)
        {
            return "注册失败：" + ex.Message;
        }
    }

    /// <summary>Removes all registrations written by RegisterAll.</summary>
    public static string UnregisterAll()
    {
        try
        {
            foreach (var extension in Extensions)
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    $@"Software\Classes\{extension}\OpenWithProgids", false);
            }

            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Classes\*\shell\NanaZipOpen", false);
            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Classes\Directory\shell\NanaZipCompress", false);
            Registry.CurrentUser.DeleteSubKeyTree(
                $@"Software\Classes\{ProgId}", false);
            return "已注销全部关联与右键菜单。";
        }
        catch (Exception ex)
        {
            return "注销失败：" + ex.Message;
        }
    }
}
