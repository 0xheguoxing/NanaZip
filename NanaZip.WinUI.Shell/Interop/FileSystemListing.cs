using System.IO;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Lists file-system locations in the same EntryInfo shape as archive
/// listings, so the browser grid and navigation model work in both modes.
/// Paths use "/" separators; the empty folder means the drive roots page.
/// </summary>
public static class FileSystemListing
{
    public static IReadOnlyList<EngineLauncher.EntryInfo> Children(string folder)
    {
        var results = new List<EngineLauncher.EntryInfo>();
        if (string.IsNullOrEmpty(folder))
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                var name = drive.Name.TrimEnd('\\');
                results.Add(new EngineLauncher.EntryInfo(
                    name, 0, 0, string.Empty, string.Empty, true));
            }
        }
        else
        {
            var directory = folder.Replace('/', '\\');
            if (directory.Length == 2 && directory[1] == ':')
            {
                directory += "\\";
            }

            if (!Directory.Exists(directory))
            {
                return results;
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var fileInfo = new FileInfo(entry);
                var isFolder = (fileInfo.Attributes & FileAttributes.Directory) != 0;
                results.Add(new EngineLauncher.EntryInfo(
                    entry.Replace('\\', '/'),
                    isFolder ? 0UL : (ulong)fileInfo.Length,
                    0UL,
                    fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                    isFolder ? "D" : "A",
                    isFolder));
            }
        }

        return results
            .OrderByDescending(entry => entry.IsFolder)
            .ThenBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
