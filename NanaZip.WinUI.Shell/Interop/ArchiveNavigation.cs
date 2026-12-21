using System.Globalization;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Pure navigation model over a parsed archive entry list. No UI and no
/// process calls, so it is fully testable headless (see --selftest TC3).
/// Paths inside the model always use "/" separators.
/// </summary>
public static class ArchiveNavigation
{
    private static string ToSlash(string path) => path.Replace('\\', '/');

    private static string Normalize(string folder) => ToSlash(folder).Trim().Trim('/');

    private static string ParentOf(string path)
    {
        path = Normalize(path);
        var index = path.LastIndexOf('/');
        return index < 0 ? string.Empty : path[..index];
    }

    /// <summary>Direct children (folders first, then files) of the folder.</summary>
    public static IReadOnlyList<EngineLauncher.EntryInfo> ChildrenOf(
        IReadOnlyList<EngineLauncher.EntryInfo> entries, string folder)
    {
        var target = Normalize(folder);
        return entries
            .Where(entry => ParentOf(entry.Name) == target)
            .OrderByDescending(entry => entry.IsFolder)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Adds the folder rows that the archive itself did not store. ZIP (and most
    /// streaming formats) only record file paths, so "a/b/c.txt" implies "a" and
    /// "a/b"; without these rows the archive root would list as empty.
    /// Already-present folders (7z/tar store them explicitly) are left untouched.
    /// </summary>
    public static List<EngineLauncher.EntryInfo> SynthesizeFolders(
        IReadOnlyList<EngineLauncher.EntryInfo> entries)
    {
        var result = new List<EngineLauncher.EntryInfo>(entries);
        var known = new HashSet<string>(
            entries.Where(entry => entry.IsFolder).Select(entry => Normalize(entry.Name)),
            StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            var path = Normalize(entry.Name);
            var index = path.LastIndexOf('/');
            while (index > 0)
            {
                var candidate = path[..index];
                if (known.Add(candidate))
                {
                    result.Add(new EngineLauncher.EntryInfo(
                        candidate,
                        0,
                        0,
                        string.Empty,
                        "D",
                        true));
                }

                index = candidate.LastIndexOf('/');
            }
        }

        return result;
    }

    /// <summary>Descends into a child folder ("src" → "src/core").</summary>
    public static string Descend(string folder, string childName) =>
        Normalize(folder).Length == 0
            ? Normalize(childName)
            : $"{Normalize(folder)}/{Normalize(childName)}";

    /// <summary>
    /// Ascends one level; returns the parent folder, or null when already
    /// at the archive root.
    /// </summary>
    public static string? Ascend(string folder)
    {
        var current = Normalize(folder);
        return current.Length == 0 ? null : ParentOf(current);
    }

    /// <summary>压缩包根目录（空字符串，所有路径都相对它）。</summary>
    public static string Root => string.Empty;

    /// <summary>扩展名（小写，含点）；目录与无扩展名返回空串。</summary>
    public static string ExtensionOf(EngineLauncher.EntryInfo entry) =>
        entry.IsFolder
            ? string.Empty
            : Path.GetExtension(entry.DisplayName).ToLowerInvariant();

    /// <summary>反选：当前可见行里未被选中的那些。</summary>
    public static IReadOnlyList<EngineLauncher.EntryInfo> Invert(
        IReadOnlyList<EngineLauncher.EntryInfo> visible,
        ISet<string> selectedNames) =>
        visible.Where(entry => !selectedNames.Contains(entry.Name)).ToList();

    /// <summary>按类型选择：扩展名匹配的行（传空串表示"无扩展名"）。</summary>
    public static IReadOnlyList<EngineLauncher.EntryInfo> ByExtension(
        IReadOnlyList<EngineLauncher.EntryInfo> visible,
        string extension)
    {
        var target = extension.StartsWith('.') || extension.Length == 0
            ? extension.ToLowerInvariant()
            : "." + extension.ToLowerInvariant();
        return visible.Where(entry => ExtensionOf(entry) == target).ToList();
    }

    /// <summary>当前可见行里出现过的扩展名，按出现次数倒序（给"按类型选择"做候选）。</summary>
    public static IReadOnlyList<string> DistinctExtensions(
        IReadOnlyList<EngineLauncher.EntryInfo> visible) =>
        visible
            .Select(ExtensionOf)
            .Where(extension => extension.Length > 0)
            .GroupBy(extension => extension, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Key)
            .ToList();
}
