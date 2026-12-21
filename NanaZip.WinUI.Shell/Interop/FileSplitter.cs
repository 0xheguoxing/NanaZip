namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// 拆分 / 合并文件（经典 FM 的 Split file… / Combine files…）。
/// 7-Zip 没有独立的拆分命令：经典版做法是按固定大小切成 .001/.002…，
/// 合并就是把它们按序号拼回去。这里用纯文件 IO 实现，便于无头自测。
/// </summary>
public static class FileSplitter
{
    public const int DefaultPartSizeMb = 100;

    public static string PartPath(string sourcePath, int index) =>
        sourcePath + "." + index.ToString("D3");

    /// <summary>
    /// Splits <paramref name="sourcePath"/> into parts of <paramref name="partSizeBytes"/>.
    /// Returns the produced part paths in order.
    /// </summary>
    public static IReadOnlyList<string> Split(string sourcePath, long partSizeBytes)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("找不到要拆分的文件。", sourcePath);
        }

        if (partSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(partSizeBytes));
        }

        var parts = new List<string>();
        using var input = File.OpenRead(sourcePath);
        var buffer = new byte[Math.Min(partSizeBytes, 8 * 1024 * 1024)];
        var index = 1;
        while (input.Position < input.Length)
        {
            var partPath = PartPath(sourcePath, index);
            using (var output = File.Create(partPath))
            {
                long written = 0;
                while (written < partSizeBytes && input.Position < input.Length)
                {
                    var want = (int)Math.Min(buffer.Length, partSizeBytes - written);
                    var read = input.Read(buffer, 0, want);
                    if (read <= 0)
                    {
                        break;
                    }

                    output.Write(buffer, 0, read);
                    written += read;
                }
            }

            parts.Add(partPath);
            ++index;
        }

        return parts;
    }

    /// <summary>所有同名前缀的分卷，按序号排序（.001 → .002 → …）。</summary>
    public static IReadOnlyList<string> FindParts(string firstPartPath)
    {
        var directory = Path.GetDirectoryName(firstPartPath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = ".";
        }

        var stem = Path.GetFileName(firstPartPath);
        var dot = stem.LastIndexOf('.');
        if (dot > 0)
        {
            stem = stem[..dot];
        }

        return Directory
            .EnumerateFiles(directory, stem + ".*")
            .Where(path => int.TryParse(Path.GetExtension(path).TrimStart('.'), out _))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>按序号把分卷拼成一个文件，返回输出路径与总字节数。</summary>
    public static (string OutputPath, long TotalBytes) Combine(
        IReadOnlyList<string> parts,
        string outputPath)
    {
        if (parts.Count == 0)
        {
            throw new ArgumentException("没有可合并的分卷。", nameof(parts));
        }

        using var output = File.Create(outputPath);
        long total = 0;
        foreach (var part in parts)
        {
            using var input = File.OpenRead(part);
            input.CopyTo(output);
            total += input.Length;
        }

        return (outputPath, total);
    }

    /// <summary>合并前先按序号排好（名字里带 .001 的那种）。</summary>
    public static IReadOnlyList<string> OrderParts(IEnumerable<string> parts) =>
        parts.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList();
}