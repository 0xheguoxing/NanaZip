using System.Diagnostics;
using Microsoft.Win32;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Registers NanaZip as a handler for archive formats (HKCU only, no admin).
///
/// Windows 10/11 不允许程序静默修改默认关联：UserChoice 由系统加哈希保护。
/// 因此这里做三件事：
///   1. 写 ProgID 与 Capabilities，让 NanaZip 出现在「默认应用」和「打开方式」里；
///   2. 把各扩展名的 OpenWithProgids 指向该 ProgID（“打开方式”列表可见）；
///   3. 尽力写扩展名默认值（老式关联）；UserChoice 存在时由系统决定，改不动就如实报告。
/// </summary>
public static class FileAssociationService
{
    public const string ProgId = "NanaZip.Archive";
    private const string FriendlyName = "NanaZip 压缩包";
    private const string ApplicationName = "NanaZip";

    /// <summary>推荐关联的格式（7-Zip 常见集合）。</summary>
    public static readonly string[] RecommendedExtensions =
    {
        ".7z", ".zip", ".rar", ".tar", ".gz", ".tgz", ".xz", ".txz",
        ".bz2", ".tbz2", ".zst", ".tzst", ".lzma", ".cab", ".iso",
        ".wim", ".swm", ".esd", ".001", ".cpio", ".arj", ".lzh",
    };

    /// <summary>其余可关联格式（体积不大，主要是可执行/镜像容器）。</summary>
    public static readonly string[] ExtraExtensions =
    {
        ".jar", ".apk", ".nupkg", ".msix", ".appx", ".msi", ".dmg",
        ".rpm", ".deb", ".z", ".lz", ".br", ".lz4", ".sz", ".zstd",
        ".img", ".vhd", ".vhdx", ".squashfs", ".udf", ".chm", ".xar",
    };

    public static IReadOnlyList<string> AllExtensions =>
        RecommendedExtensions.Concat(ExtraExtensions).ToArray();

    private static string ExePath =>
        Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, "NanaZip.exe");

    private static string IconPath
    {
        get
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "NanaZip.ico");
            return File.Exists(icon) ? icon : ExePath;
        }
    }

    /// <summary>该扩展名是否已经出现在「打开方式」候选里。</summary>
    public static bool IsRegistered(string extension)
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            $@"Software\Classes\{extension}\OpenWithProgids");
        return key?.GetValue(ProgId) is not null;
    }

    /// <summary>该扩展名当前是否默认由 NanaZip 打开（UserChoice 或老式默认值）。</summary>
    public static bool IsDefault(string extension)
    {
        using (var userChoice = Registry.CurrentUser.OpenSubKey(
            $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{extension}\UserChoice"))
        {
            if (userChoice?.GetValue("ProgId") is string progId)
            {
                return string.Equals(progId, ProgId, StringComparison.OrdinalIgnoreCase);
            }
        }

        using var legacy = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}");
        var value = legacy?.GetValue(null) as string;
        return string.Equals(value, ProgId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>注册给定的扩展名（幂等，可重复调用）。</summary>
    public static string Register(IEnumerable<string> extensions)
    {
        try
        {
            var exe = ExePath;
            if (!File.Exists(exe))
            {
                return $"注册失败：未找到 {exe}";
            }

            var icon = IconPath;

            // ---- ProgID：显示名 / 图标 / 打开命令 / Application 段（默认应用页要用）----
            using (var progId = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progId.SetValue(null, FriendlyName);
                progId.SetValue("FriendlyTypeName", FriendlyName);
                using (var iconKey = progId.CreateSubKey("DefaultIcon"))
                {
                    iconKey.SetValue(null, icon);
                }

                using (var command = progId.CreateSubKey(@"shell\open\command"))
                {
                    command.SetValue(null, $"\"{exe}\" --open \"%1\"");
                }

                using (var application = progId.CreateSubKey("Application"))
                {
                    application.SetValue("ApplicationName", ApplicationName);
                    application.SetValue("ApplicationIcon", icon);
                    application.SetValue("ApplicationCompany", "M2-Team and Contributors");
                }
            }

            // ---- Capabilities：让 NanaZip 出现在「默认应用」列表 ----
            using (var capabilities = Registry.CurrentUser.CreateSubKey(
                @"Software\NanaZip\Capabilities"))
            {
                capabilities.SetValue("ApplicationName", ApplicationName);
                capabilities.SetValue("ApplicationDescription", "NanaZip 压缩包管理器");
                capabilities.SetValue("ApplicationIcon", icon);
                using var fileAssociations = capabilities.CreateSubKey("FileAssociations");
                foreach (var extension in extensions)
                {
                    fileAssociations.SetValue(extension, ProgId);
                }
            }

            using (var registered = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                registered.SetValue(ApplicationName, @"Software\NanaZip\Capabilities");
            }

            var applied = new List<string>();
            foreach (var extension in extensions)
            {
                using (var openWith = Registry.CurrentUser.CreateSubKey(
                    $@"Software\Classes\{extension}\OpenWithProgids"))
                {
                    openWith.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.Binary);
                }

                // 老式默认值：没有 UserChoice 时资源管理器会用它
                using var classes = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{extension}");
                if (classes.GetValue(null) is not string || classes.GetValue(null) is string s
                    && (s.Length == 0 || s.StartsWith("NanaZip", StringComparison.OrdinalIgnoreCase)))
                {
                    classes.SetValue(null, ProgId);
                }

                applied.Add(extension);
            }

            NotifyShell();
            return $"已注册 {applied.Count} 种格式的「打开方式」；" +
                   "设为默认请在 Windows「默认应用」里选择 NanaZip（系统禁止程序静默改默认）。";
        }
        catch (Exception ex)
        {
            return "注册失败：" + ex.Message;
        }
    }

    /// <summary>移除某个扩展名的 NanaZip 关联（不动其它程序）。</summary>
    public static string Unregister(IEnumerable<string> extensions)
    {
        try
        {
            var removed = 0;
            foreach (var extension in extensions)
            {
                using (var openWith = Registry.CurrentUser.OpenSubKey(
                    $@"Software\Classes\{extension}\OpenWithProgids", writable: true))
                {
                    if (openWith?.GetValue(ProgId) is not null)
                    {
                        openWith.DeleteValue(ProgId, throwOnMissingValue: false);
                        removed++;
                    }
                }

                using var classes = Registry.CurrentUser.OpenSubKey(
                    $@"Software\Classes\{extension}", writable: true);
                if (classes?.GetValue(null) is string value
                    && string.Equals(value, ProgId, StringComparison.OrdinalIgnoreCase))
                {
                    classes.DeleteValue(string.Empty, throwOnMissingValue: false);
                }
            }

            NotifyShell();
            return $"已移除 {removed} 种格式的关联。";
        }
        catch (Exception ex)
        {
            return "移除失败：" + ex.Message;
        }
    }

    /// <summary>统计已注册/已默认的数量，用于设置页显示。</summary>
    public static (int Registered, int Default, int Total) GetSummary()
    {
        var all = AllExtensions;
        return (all.Count(IsRegistered), all.Count(IsDefault), all.Count);
    }

    /// <summary>打开 Windows 的默认应用设置页。</summary>
    public static void OpenDefaultAppsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "ms-settings:defaultapps",
                UseShellExecute = true,
            });
        }
        catch
        {
            // 设置页打不开不影响其它功能
        }
    }

    /// <summary>尝试把某个扩展名的默认程序改成 NanaZip（UserChoice 受保护，多半需要用户手动）。</summary>
    public static bool TrySetDefault(string extension)
    {
        try
        {
            using (var classes = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{extension}"))
            {
                classes.SetValue(null, ProgId);
            }

            // UserChoice 带哈希校验：删掉它，系统下次会按老式默认值重新走一遍
            Registry.CurrentUser.DeleteSubKeyTree(
                $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{extension}\UserChoice",
                throwOnMissingSubKey: false);

            NotifyShell();
            return IsDefault(extension);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>通知资源管理器刷新关联（SHCNE_ASSOCCHANGED）。</summary>
    private static void NotifyShell()
    {
        try
        {
            NativeShell.SHChangeNotify(
                NativeShell.ShcneAssocChanged,
                NativeShell.ShcnfIdList,
                IntPtr.Zero,
                IntPtr.Zero);
        }
        catch
        {
            // 通知失败不影响注册结果
        }
    }

    private static class NativeShell
    {
        public const int ShcneAssocChanged = 0x08000000;
        public const uint ShcnfIdList = 0x0000;

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}