using Microsoft.Win32;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// 一个"可选布尔值"：<see cref="IsStored"/> 为 false 表示注册表里没有这个值，
/// 语义等同经典版 <c>CBoolPair.Def == false</c>，即沿用引擎内置默认。
/// </summary>
public readonly record struct ClassicBool(bool Value, bool IsStored)
{
    public static ClassicBool Default(bool value) => new(value, false);

    public static ClassicBool Stored(bool value) => new(value, true);
}

/// <summary>右键菜单命令位，与 <c>ContextMenuFlags.h</c> 一一对应。</summary>
public static class ContextMenuFlags
{
    public const uint Extract = 1u << 0;
    public const uint ExtractHere = 1u << 1;
    public const uint ExtractTo = 1u << 2;
    public const uint ExtractHereSmart = 1u << 3;
    public const uint Test = 1u << 4;
    public const uint Open = 1u << 5;
    public const uint OpenAs = 1u << 6;
    public const uint Compress = 1u << 8;
    public const uint CompressTo7z = 1u << 9;
    public const uint CompressEmail = 1u << 10;
    public const uint CompressTo7zEmail = 1u << 11;
    public const uint CompressToZip = 1u << 12;
    public const uint CompressToZipEmail = 1u << 13;
    public const uint CrcCascaded = 1u << 30;
    public const uint Crc = 1u << 31;

    /// <summary>未写入注册表时的默认值：全部命令开启。</summary>
    public const uint All = uint.MaxValue;

    /// <summary>邮件相关命令：WinUI 壳接管后默认隐藏。</summary>
    public const uint EmailMask = CompressEmail | CompressTo7zEmail | CompressToZipEmail;
}

/// <summary><c>HKCU\Software\NanaZip\Options</c>：右键菜单配置。</summary>
public sealed class ContextMenuOptions
{
    public uint Flags { get; set; } = ContextMenuFlags.All;
    public bool FlagsStored { get; set; }
    public ClassicBool Cascaded { get; set; } = ClassicBool.Default(true);
    public ClassicBool MenuIcons { get; set; } = ClassicBool.Default(false);
    public ClassicBool ElimDup { get; set; } = ClassicBool.Default(true);
    public ClassicBool ExtractOnOpen { get; set; } = ClassicBool.Default(false);

    public bool IsEnabled(uint flag) => (this.Flags & flag) != 0;

    public void SetEnabled(uint flag, bool enabled)
    {
        this.Flags = enabled
            ? this.Flags | flag
            : this.Flags & ~flag;
        this.FlagsStored = true;
    }
}

/// <summary><c>...\Extraction</c>：解压默认值。</summary>
public sealed class ExtractionOptions
{
    /// <summary>0=询问 1=覆盖 2=跳过 3=重命名，对应 <c>NOverwriteMode</c>。</summary>
    public int OverwriteMode { get; set; }
    public ClassicBool ElimDup { get; set; } = ClassicBool.Default(true);
    public ClassicBool SplitDest { get; set; } = ClassicBool.Default(true);
    public ClassicBool NtSecurity { get; set; } = ClassicBool.Default(true);
    public ClassicBool ShowPassword { get; set; } = ClassicBool.Default(false);
    public ClassicBool OpenFolderAfterExtract { get; set; } = ClassicBool.Default(false);
}

/// <summary><c>...\Compression</c>：压缩默认值。</summary>
public sealed class CompressionOptions
{
    /// <summary>压缩级别 0..9。</summary>
    public int Level { get; set; } = 5;
    public bool LevelStored { get; set; }
    public ClassicBool EncryptHeaders { get; set; } = ClassicBool.Default(false);
    public ClassicBool ShowPassword { get; set; } = ClassicBool.Default(false);
    public ClassicBool NtSecurity { get; set; } = ClassicBool.Default(true);
    public ClassicBool AltStreams { get; set; } = ClassicBool.Default(true);
    public ClassicBool HardLinks { get; set; } = ClassicBool.Default(true);
    public ClassicBool SymLinks { get; set; } = ClassicBool.Default(true);
}

/// <summary><c>...\FM</c>：只保留在 WinUI 里有等价表现的外观项。</summary>
public sealed class FileManagerOptions
{
    public ClassicBool ShowRealFileIcons { get; set; } = ClassicBool.Default(true);
    public ClassicBool ShowGrid { get; set; } = ClassicBool.Default(false);
    public ClassicBool SingleClick { get; set; } = ClassicBool.Default(false);
    public string Language { get; set; } = string.Empty;

    /// <summary>外部"查看器"程序路径（经典版 <c>FM\Viewer</c>）。</summary>
    public string Viewer { get; set; } = string.Empty;

    /// <summary>外部"编辑器"程序路径（经典版 <c>FM\Editor</c>）。</summary>
    public string Editor { get; set; } = string.Empty;

    /// <summary>外部"比较工具"路径（经典版 <c>FM\Diff</c>）。</summary>
    public string Diff { get; set; } = string.Empty;
}

/// <summary>
/// 经典 NanaZip 的配置存储层。<b>只读写注册表</b>，不实现任何行为：
/// 经典引擎、ShellExtension、命令行引擎读到的仍是同一份设置，
/// 这也是"只换界面、不动逻辑"的前提。
/// </summary>
public sealed class ClassicSettings
{
    public const string RootPath = @"Software\NanaZip";

    private const string OptionsKeyName = "Options";
    private const string ExtractionKeyName = "Extraction";
    private const string CompressionKeyName = "Compression";
    private const string FileManagerKeyName = "FM";

    public ContextMenuOptions ContextMenu { get; } = new();
    public ExtractionOptions Extraction { get; } = new();
    public CompressionOptions Compression { get; } = new();
    public FileManagerOptions FileManager { get; } = new();

    /// <summary>从注册表读入全部设置；缺失的值保持内置默认。</summary>
    public static ClassicSettings Load()
    {
        var settings = new ClassicSettings();
        settings.LoadContextMenu();
        settings.LoadExtraction();
        settings.LoadCompression();
        settings.LoadFileManager();
        return settings;
    }

    /// <summary>把当前设置写回注册表（未显式设置的值会被删除，回到默认）。</summary>
    public void Save()
    {
        this.SaveContextMenu();
        this.SaveExtraction();
        this.SaveCompression();
        this.SaveFileManager();
    }

    /// <summary>恢复全部默认值（不写盘，需再调用 <see cref="Save"/>）。</summary>
    public void ResetContextMenu()
    {
        this.ContextMenu.Flags = ContextMenuFlags.All;
        this.ContextMenu.FlagsStored = false;
        this.ContextMenu.Cascaded = ClassicBool.Default(true);
        this.ContextMenu.MenuIcons = ClassicBool.Default(false);
        this.ContextMenu.ElimDup = ClassicBool.Default(true);
        this.ContextMenu.ExtractOnOpen = ClassicBool.Default(false);
    }

    private void LoadContextMenu()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{RootPath}\{OptionsKeyName}");
        if (key is null)
        {
            return;
        }

        var options = this.ContextMenu;
        if (key.GetValue("ContextMenu") is int flags)
        {
            options.Flags = unchecked((uint)flags);
            options.FlagsStored = true;
        }

        options.Cascaded = ReadBool(key, "CascadedMenu", true);
        options.MenuIcons = ReadBool(key, "MenuIcons", false);
        options.ElimDup = ReadBool(key, "ElimDupExtract", true);
        options.ExtractOnOpen = ReadBool(key, "ExtractOnOpen", false);
    }

    private void SaveContextMenu()
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{RootPath}\{OptionsKeyName}");
        var options = this.ContextMenu;
        if (options.FlagsStored)
        {
            key.SetValue("ContextMenu", unchecked((int)options.Flags), RegistryValueKind.DWord);
        }
        else
        {
            key.DeleteValue("ContextMenu", throwOnMissingValue: false);
        }

        WriteBool(key, "CascadedMenu", options.Cascaded);
        WriteBool(key, "MenuIcons", options.MenuIcons);
        WriteBool(key, "ElimDupExtract", options.ElimDup);
        WriteBool(key, "ExtractOnOpen", options.ExtractOnOpen);
    }

    private void LoadExtraction()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{RootPath}\{ExtractionKeyName}");
        if (key is null)
        {
            return;
        }

        var options = this.Extraction;
        if (key.GetValue("OverwriteMode") is int mode && mode is >= 0 and <= 3)
        {
            options.OverwriteMode = mode;
        }

        options.ElimDup = ReadBool(key, "ElimDup", true);
        options.SplitDest = ReadBool(key, "SplitDest", true);
        options.NtSecurity = ReadBool(key, "Security", true);
        options.ShowPassword = ReadBool(key, "ShowPassword", false);
        options.OpenFolderAfterExtract = ReadBool(key, "OpenFolderAfterExtract", false);
    }

    private void SaveExtraction()
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{RootPath}\{ExtractionKeyName}");
        var options = this.Extraction;
        key.SetValue("OverwriteMode", options.OverwriteMode, RegistryValueKind.DWord);
        WriteBool(key, "ElimDup", options.ElimDup);
        WriteBool(key, "SplitDest", options.SplitDest);
        WriteBool(key, "Security", options.NtSecurity);
        WriteBool(key, "ShowPassword", options.ShowPassword);
        WriteBool(key, "OpenFolderAfterExtract", options.OpenFolderAfterExtract);
    }

    private void LoadCompression()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{RootPath}\{CompressionKeyName}");
        if (key is null)
        {
            return;
        }

        var options = this.Compression;
        if (key.GetValue("Level") is int level && level is >= 0 and <= 9)
        {
            options.Level = level;
            options.LevelStored = true;
        }

        options.EncryptHeaders = ReadBool(key, "EncryptHeaders", false);
        options.ShowPassword = ReadBool(key, "ShowPassword", false);
        options.NtSecurity = ReadBool(key, "Security", true);
        options.AltStreams = ReadBool(key, "AltStreams", true);
        options.HardLinks = ReadBool(key, "HardLinks", true);
        options.SymLinks = ReadBool(key, "SymLinks", true);
    }

    private void SaveCompression()
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{RootPath}\{CompressionKeyName}");
        var options = this.Compression;
        if (options.LevelStored)
        {
            key.SetValue("Level", options.Level, RegistryValueKind.DWord);
        }
        else
        {
            key.DeleteValue("Level", throwOnMissingValue: false);
        }

        WriteBool(key, "EncryptHeaders", options.EncryptHeaders);
        WriteBool(key, "ShowPassword", options.ShowPassword);
        WriteBool(key, "Security", options.NtSecurity);
        WriteBool(key, "AltStreams", options.AltStreams);
        WriteBool(key, "HardLinks", options.HardLinks);
        WriteBool(key, "SymLinks", options.SymLinks);
    }

    private void LoadFileManager()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{RootPath}\{FileManagerKeyName}");
        if (key is null)
        {
            return;
        }

        var options = this.FileManager;
        options.ShowRealFileIcons = ReadBool(key, "ShowRealFileIcons", true);
        options.ShowGrid = ReadBool(key, "ShowGrid", false);
        options.SingleClick = ReadBool(key, "SingleClick", false);
        options.Language = key.GetValue("Lang") as string ?? string.Empty;
        options.Viewer = key.GetValue("Viewer") as string ?? string.Empty;
        options.Editor = key.GetValue("Editor") as string ?? string.Empty;
        options.Diff = key.GetValue("Diff") as string ?? string.Empty;
    }

    private void SaveFileManager()
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{RootPath}\{FileManagerKeyName}");
        var options = this.FileManager;
        WriteBool(key, "ShowRealFileIcons", options.ShowRealFileIcons);
        WriteBool(key, "ShowGrid", options.ShowGrid);
        WriteBool(key, "SingleClick", options.SingleClick);
        WriteString(key, "Lang", options.Language);
        WriteString(key, "Viewer", options.Viewer);
        WriteString(key, "Editor", options.Editor);
        WriteString(key, "Diff", options.Diff);
    }

    private static void WriteString(RegistryKey key, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            key.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        key.SetValue(name, value, RegistryValueKind.String);
    }

    private static ClassicBool ReadBool(RegistryKey key, string name, bool fallback)
    {
        if (key.GetValue(name) is int value)
        {
            return ClassicBool.Stored(value != 0);
        }

        return ClassicBool.Default(fallback);
    }

    /// <summary>
    /// 与经典版一致：值被显式设置时写 DWORD，否则删值让引擎用默认。
    /// </summary>
    private static void WriteBool(RegistryKey key, string name, ClassicBool option)
    {
        if (!option.IsStored)
        {
            key.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        key.SetValue(name, option.Value ? 1 : 0, RegistryValueKind.DWord);
    }

    /// <summary>配置写完后广播，让资源管理器重新读取右键菜单。</summary>
    public static void NotifyShell()
    {
        NativeMethods.SendMessage(
            new IntPtr(NativeMethods.HwndBroadcast),
            NativeMethods.WmSettingChange,
            IntPtr.Zero,
            IntPtr.Zero);
    }

    private static class NativeMethods
    {
        public const int HwndBroadcast = 0xFFFF;
        public const int WmSettingChange = 0x001A;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
