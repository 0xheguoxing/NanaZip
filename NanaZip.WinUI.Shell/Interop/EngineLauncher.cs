using System.Diagnostics;
using System.IO;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Drives the untouched NanaZip engine through its command-line contract.
/// The engine is the same one the shell extension drives today, so the core
/// (NanaZip.Core / codecs / dialogs) stays exactly as-is (phase 0 rule).
/// </summary>
public static class EngineLauncher
{
    /// <summary>Engine executable candidates, probed in order.</summary>
    private static readonly string[] EngineCandidates =
    {
        "NanaZip.Universal.Console.exe",
        "NanaZip.Modern.FileManager.exe",
        "NanaZip.exe",
    };

    /// <summary>扩展名用于判断“列表里的这一项本身也是压缩包”。</summary>
    private static readonly string[] ArchiveExtensions =
    {
        ".7z", ".zip", ".rar", ".tar", ".gz", ".tgz", ".xz", ".txz", ".bz2", ".tbz2",
        ".zst", ".tzst", ".lzma", ".cab", ".iso", ".wim", ".swm", ".esd", ".jar",
        ".apk", ".nupkg", ".msix", ".appx", ".msi", ".dmg", ".cpio", ".z", ".lz",
        ".001", ".rpm", ".deb", ".arj", ".lzh",
    };

    /// <summary>True when the file name looks like an archive we can browse.</summary>
    public static bool IsArchiveName(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Length > 0
            && ArchiveExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Sample input folder used by the smoke and demo flows.</summary>
    public static string DefaultSampleDirectory =>
        Path.Combine(Path.GetTempPath(), "NanaZipShellSmoke", "src");

    /// <summary>Default output archive for the compress dialog.</summary>
    public static string DefaultCompressOutput =>
        Path.Combine(Path.GetTempPath(), "NanaZipShellSmoke", "custom.7z");

    /// <summary>Creates the sample files if missing; returns the folder.</summary>
    public static string EnsureSamples()
    {
        var dir = DefaultSampleDirectory;
        Directory.CreateDirectory(dir);
        var a = Path.Combine(dir, "a.txt");
        if (!File.Exists(a))
        {
            File.WriteAllText(a, new string('A', 100_000));
        }

        var b = Path.Combine(dir, "b.txt");
        if (!File.Exists(b))
        {
            File.WriteAllText(b, new string('B', 40_000));
        }

        return dir;
    }

    public sealed record SmokeResult(
        bool Success,
        string Summary,
        string ArchivePath,
        long SizeBytes,
        IReadOnlyList<EntryInfo> Entries);

    /// <summary>压缩包级信息（-slt 的第一个块），用于「信息」窗口。</summary>
    public sealed record ArchiveSummary(
        string Path,
        string Type,
        string Method,
        string Solid,
        string Encrypted,
        ulong PhysicalSize,
        int EntryCount,
        string Comment)
    {
        public string SolidText => this.Solid == "+" ? "是" : "否";

        public string EncryptedText => this.Encrypted == "+" ? "是" : "否";
    }

    /// <summary>One row of the archive listing, parsed from `l -slt` output.</summary>
    public sealed record EntryInfo(
        string Name,
        ulong Size,
        ulong PackedSize,
        string Modified,
        string Attributes,
        bool IsFolder,
        bool IsEncrypted = false,
        string Method = "",
        string Crc = "")
    {
        /// <summary>列表「方法」列（-slt 的 Method 字段，缺失时留空）。</summary>
        public string MethodText => this.IsFolder
            ? "—"
            : string.IsNullOrEmpty(this.Method) ? "—" : this.Method;

        /// <summary>列表「CRC」列。</summary>
        public string CrcText => string.IsNullOrEmpty(this.Crc) ? "—" : this.Crc;

        /// <summary>属性列：目录 D / 加密 E / 只读 R …（与经典版一致）。</summary>
        public string AttributeText
        {
            get
            {
                var text = this.Attributes;
                if (this.IsEncrypted && !text.Contains('E'))
                {
                    text += "E";
                }

                return string.IsNullOrEmpty(text) ? "—" : text;
            }
        }

        public string SizeText => this.IsFolder ? "—" : FormatSize(this.Size);
        public string PackedText => this.IsFolder ? "—" : FormatSize(this.PackedSize);
        public string RatioText => (!this.IsFolder && this.Size > 0)
            ? $"{(int)Math.Round(this.PackedSize * 100.0 / this.Size)}%"
            : "—";

        public string ModifiedText => DateTime.TryParse(
            this.Modified,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var value)
            ? value.ToString("yyyy-MM-dd HH:mm")
            : this.Modified;

        /// <summary>Leaf name only (no folder prefix) for list display.</summary>
        public string DisplayName
        {
            get
            {
                var name = this.Name.Replace('\\', '/');
                var index = name.LastIndexOf('/');
                return index < 0 ? name : name[(index + 1)..];
            }
        }

        internal static string FormatSize(ulong value)
        {
            if (value >= 1024UL * 1024UL * 1024UL)
            {
                return $"{value / 1024.0 / 1024 / 1024:0.##} GB";
            }

            if (value >= 1024UL * 1024UL)
            {
                return $"{value / 1024.0 / 1024:0.##} MB";
            }

            if (value >= 1024UL)
            {
                return $"{value / 1024.0:0.#} KB";
            }

            return $"{value} B";
        }
    }

    /// <summary>
    /// Locates the engine executable: beside the shell first, then the
    /// NANAZIP_ENGINE environment variable, then by walking up the directory
    /// tree (handles the repo Output\Binaries layout).
    /// </summary>
    public static string? FindEngine()
    {
        var baseDir = AppContext.BaseDirectory;
        foreach (var candidate in EngineCandidates)
        {
            var path = Path.Combine(baseDir, candidate);
            if (File.Exists(path))
            {
                return path;
            }
        }

        var env = Environment.GetEnvironmentVariable("NANAZIP_ENGINE");
        if (!string.IsNullOrEmpty(env) && File.Exists(env))
        {
            return env;
        }

        var dir = new DirectoryInfo(baseDir);
        for (var i = 0; i < 10 && dir is not null; ++i)
        {
            dir = dir.Parent;
            if (dir is null)
            {
                break;
            }

            foreach (var candidate in EngineCandidates)
            {
                var path = Path.Combine(dir.FullName, candidate);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Smoke test: create sample files, compress them with the engine
    /// (7z command-line contract) while reporting progress, then list the
    /// archive to verify integrity. Cancellation kills the engine process.
    /// </summary>
    public static async Task<SmokeResult> CompressSmokeAsync(
        string[]? inputs,
        Action<string>? reportStatus,
        Action<int>? reportPercent,
        CancellationToken cancellationToken)
    {
        var engine = FindEngine();
        if (engine is null)
        {
            return new SmokeResult(
                false,
                "未找到引擎（设 NANAZIP_ENGINE 指向 NanaZip.Universal.Console.exe 后重试）。",
                string.Empty,
                0,
                Array.Empty<EntryInfo>());
        }

        reportStatus?.Invoke($"引擎：{engine}");

        var workDir = Path.Combine(Path.GetTempPath(), "NanaZipShellSmoke");
        Directory.CreateDirectory(workDir);
        var sampleDir = Path.Combine(workDir, "src");
        Directory.CreateDirectory(sampleDir);
        await File.WriteAllTextAsync(Path.Combine(sampleDir, "a.txt"), new string('A', 100_000));
        await File.WriteAllTextAsync(Path.Combine(sampleDir, "b.txt"), new string('B', 40_000));

        var inputs2 = inputs is { Length: > 0 } ? inputs : new[] { sampleDir };
        var archivePath = Path.Combine(workDir, "sample.7z");
        if (File.Exists(archivePath))
        {
            File.Delete(archivePath);
        }

        reportPercent?.Invoke(0);
        var compressArgs = BuildArgs($"a -t7z -y -bsp1 \"{archivePath}\"", inputs2);
        var op = await EngineOperations.RunAsync(
            engine, compressArgs, workDir, reportPercent, null, cancellationToken);
        if (op.Cancelled)
        {
            return new SmokeResult(false, "已取消。", string.Empty, 0, Array.Empty<EntryInfo>());
        }
        if (!op.Ok)
        {
            return new SmokeResult(false, $"压缩失败：{op.Output}", string.Empty, 0, Array.Empty<EntryInfo>());
        }

        reportStatus?.Invoke("压缩完成，正在验证（t）…");
        op = await EngineOperations.RunAsync(
            engine, $"t -bsp1 -y \"{archivePath}\"", workDir, null, null, cancellationToken);
        if (op.Cancelled)
        {
            return new SmokeResult(false, "已取消。", string.Empty, 0, Array.Empty<EntryInfo>());
        }
        if (!op.Ok)
        {
            return new SmokeResult(false, $"测试失败：{op.Output}", string.Empty, 0, Array.Empty<EntryInfo>());
        }

        var entries = ListArchiveEntries(engine, archivePath);
        var size = new FileInfo(archivePath).Length;
        reportPercent?.Invoke(100);
        return new SmokeResult(
            true,
            $"冒烟 OK：{inputs2.Length} 项 → {Path.GetFileName(archivePath)}（{size} 字节），{entries.Count} 个条目",
            archivePath,
            size,
            entries);
    }

    private static string BuildArgs(string prefix, string[] paths)
    {
        var args = prefix;
        foreach (var p in paths)
        {
            args += $" \"{p}\"";
        }

        return args;
    }

    private static async Task<(bool Ok, string Output, bool Cancelled)> RunEngineAsync(
        string engine,
        string args,
        string workDir,
        Action<int>? reportPercent,
        CancellationToken cancellationToken)
    {
        var operation = await EngineOperations.RunAsync(
            engine, args, workDir, reportPercent, null, cancellationToken);
        return (operation.Ok, operation.Output, operation.Cancelled);
    }

    /// <summary>
    /// Parses `l -slt` output into structured rows. The first block describes
    /// the archive itself and is skipped so it does not show up as a row.
    /// </summary>
    public static List<EntryInfo> ListArchiveEntries(string engine, string archivePath)
    {
        var entries = new List<EntryInfo>();
        var psi = new ProcessStartInfo
        {
            FileName = engine,
            Arguments = $"l -slt -y -sccUTF-8 \"{archivePath}\"",
            WorkingDirectory = Path.GetDirectoryName(archivePath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            // 引擎用 -sccUTF-8 输出，这里必须按 UTF-8 解码，否则中文名变乱码
            StandardOutputEncoding = new System.Text.UTF8Encoding(false),
        };
        using var process = Process.Start(psi)!;
        var blocks = new List<Dictionary<string, string>>();
        var current = new Dictionary<string, string>(StringComparer.Ordinal);
        string? line;
        while ((line = process.StandardOutput.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (current.Count > 0)
                {
                    blocks.Add(current);
                    current = new Dictionary<string, string>(StringComparer.Ordinal);
                }

                continue;
            }

            var separator = line.IndexOf(" = ", StringComparison.Ordinal);
            if (separator > 0)
            {
                current[line[..separator]] = line[(separator + 3)..];
            }
        }

        if (current.Count > 0)
        {
            blocks.Add(current);
        }

        process.WaitForExit();

        for (var blockIndex = 1; blockIndex < blocks.Count; ++blockIndex)
        {
            var block = blocks[blockIndex];
            if (!block.TryGetValue("Path", out var path))
            {
                continue;
            }

            block.TryGetValue("Size", out var sizeText);
            block.TryGetValue("Packed Size", out var packedText);
            block.TryGetValue("Modified", out var modified);
            block.TryGetValue("Attributes", out var attributes);
            block.TryGetValue("Encrypted", out var encrypted);
            block.TryGetValue("Method", out var method);
            block.TryGetValue("CRC", out var crc);
            entries.Add(new EntryInfo(
                path,
                ulong.TryParse(sizeText, out var size) ? size : 0UL,
                ulong.TryParse(packedText, out var packed) ? packed : 0UL,
                modified ?? string.Empty,
                attributes ?? string.Empty,
                attributes is not null && attributes.Contains('D'),
                encrypted == "+",
                method ?? string.Empty,
                crc ?? string.Empty));
        }

        // ZIP 只存文件路径、不存父目录条目：补出缺失的目录行，否则根目录为空
        return ArchiveNavigation.SynthesizeFolders(entries);
    }

    /// <summary>
    /// Reads the archive-level block of `l -slt` (Type/Method/Solid/Encrypted/
    /// Physical Size/Comment) so the info window can show real values instead of
    /// hardcoded text.
    /// </summary>
    public static ArchiveSummary? ReadArchiveSummary(string engine, string archivePath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = engine,
                Arguments = $"l -slt -y -sccUTF-8 \"{archivePath}\"",
                WorkingDirectory = Path.GetDirectoryName(archivePath) ?? ".",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = new System.Text.UTF8Encoding(false),
            };

            using var process = Process.Start(psi)!;
            var first = new Dictionary<string, string>(StringComparer.Ordinal);
            var entries = 0;
            string? line;
            var inArchiveBlock = true;
            while ((line = process.StandardOutput.ReadLine()) is not null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    inArchiveBlock = first.Count == 0;
                    continue;
                }

                if (!inArchiveBlock)
                {
                    if (line.StartsWith("Path = ", StringComparison.Ordinal))
                    {
                        ++entries;
                    }

                    continue;
                }

                var separator = line.IndexOf(" = ", StringComparison.Ordinal);
                if (separator > 0)
                {
                    first[line[..separator]] = line[(separator + 3)..];
                }
            }

            process.WaitForExit();
            if (first.Count == 0)
            {
                return null;
            }

            return new ArchiveSummary(
                first.GetValueOrDefault("Path") ?? archivePath,
                first.GetValueOrDefault("Type") ?? string.Empty,
                first.GetValueOrDefault("Method") ?? string.Empty,
                first.GetValueOrDefault("Solid") ?? string.Empty,
                first.GetValueOrDefault("Encrypted") ?? string.Empty,
                ulong.TryParse(first.GetValueOrDefault("Physical Size"), out var size) ? size : 0UL,
                Math.Max(0, entries - 1),
                first.GetValueOrDefault("Comment") ?? string.Empty);
        }
        catch
        {
            return null;
        }
    }
}
