using System.IO;
using System.Text.Json;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Lightweight persisted settings (LocalAppData json). Best effort: corrupt
/// or unwritable settings fall back to defaults.
/// </summary>
public static class AppSettings
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NanaZipShell", "settings.json");

    /// <summary>"light" / "dark" / "auto".</summary>
    public static string Theme { get; private set; } = "auto";

    public static bool Mica { get; private set; } = true;

    public static void Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
            if (document.RootElement.TryGetProperty("theme", out var theme))
            {
                Theme = theme.GetString() ?? "auto";
            }

            if (document.RootElement.TryGetProperty("mica", out var mica))
            {
                Mica = mica.GetBoolean();
            }
        }
        catch
        {
            // 损坏的设置文件回退默认值
        }
    }

    public static void Save(string theme, bool mica)
    {
        Theme = theme;
        Mica = mica;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath,
                "{\"theme\":\"" + theme + "\",\"mica\":" + (mica ? "true" : "false") + "}");
        }
        catch
        {
            // 尽力而为: 写入失败不影响运行
        }
    }
}
