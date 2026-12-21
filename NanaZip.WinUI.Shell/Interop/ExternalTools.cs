using System.Diagnostics;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>列表条目的打开方式（对应经典 FM 的 Open / View(F3) / Edit(F4) / Diff）。</summary>
public enum ExternalOpenMode
{
    /// <summary>用系统默认程序打开。</summary>
    SystemDefault,

    /// <summary>用经典设置里的「查看器」打开（F3）。</summary>
    Viewer,

    /// <summary>用经典设置里的「编辑器」打开（F4）。</summary>
    Editor,

    /// <summary>用经典设置里的「比较工具」打开（需要两个文件）。</summary>
    Diff,
}

/// <summary>
/// Resolves and launches the external programs configured in the classic
/// settings (HKCU\Software\NanaZip\FM Viewer/Editor/Diff).
/// </summary>
public static class ExternalTools
{
    /// <summary>
    /// Which executable to launch for the mode. Returns null for SystemDefault
    /// (the shell decides) and when the tool is not configured.
    /// </summary>
    public static string? ResolveTool(ClassicSettings settings, ExternalOpenMode mode)
    {
        var tool = mode switch
        {
            ExternalOpenMode.Viewer => settings.FileManager.Viewer,
            ExternalOpenMode.Editor => settings.FileManager.Editor,
            ExternalOpenMode.Diff => settings.FileManager.Diff,
            _ => string.Empty,
        };

        return string.IsNullOrWhiteSpace(tool) ? null : tool.Trim();
    }

    /// <summary>True when the mode needs a tool and that tool is not configured.</summary>
    public static bool NeedsConfiguration(ClassicSettings settings, ExternalOpenMode mode) =>
        mode != ExternalOpenMode.SystemDefault && ResolveTool(settings, mode) is null;

    /// <summary>Launches the file with the mode's program (or the system default).</summary>
    public static bool Launch(ExternalOpenMode mode, params string[] files)
    {
        if (files.Length == 0)
        {
            return false;
        }

        var settings = ClassicSettings.Load();
        var tool = ResolveTool(settings, mode);
        var startInfo = new ProcessStartInfo
        {
            UseShellExecute = true,
        };

        if (tool is null || mode == ExternalOpenMode.SystemDefault)
        {
            startInfo.FileName = files[0];
        }
        else
        {
            startInfo.FileName = tool;
            startInfo.Arguments = string.Join(' ', files.Select(Quote));
        }

        try
        {
            Process.Start(startInfo);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>是否是内置预览支持的文本类型（其余走外部程序）。</summary>
    public static bool IsTextPreviewable(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension is ".txt" or ".md" or ".json" or ".xml" or ".log" or ".ini"
            or ".csv" or ".yaml" or ".yml" or ".cs" or ".cpp" or ".h" or ".hpp"
            or ".py" or ".js" or ".ts" or ".html" or ".htm" or ".css" or ".bat"
            or ".cmd" or ".ps1" or ".sh" or ".config" or ".props" or ".targets"
            or ".sln" or ".slnx" or ".csproj" or ".vcxproj" or ".txt~";
    }

    private static string Quote(string path) => "\"" + path + "\"";
}