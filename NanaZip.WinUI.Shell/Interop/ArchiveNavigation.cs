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
}
