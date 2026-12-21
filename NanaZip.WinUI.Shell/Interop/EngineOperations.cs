using System.Diagnostics;
using System.Text;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>Result of one engine operation.</summary>
public sealed record OperationResult(
    bool Ok,
    bool Cancelled,
    bool NeedsPassword,
    int ExitCode,
    string Output);

/// <summary>
/// Generic engine operation layer: builds 7-Zip command-line arguments and
/// runs them against the untouched engine with progress, status and
/// cancellation support. Dialogs collect parameters; this layer runs them.
/// </summary>
public static class EngineOperations
{
    public static string BuildCompressArgs(
        string archivePath,
        IReadOnlyList<string> inputs,
        string format = "7z",
        int level = 5,
        string? password = null,
        bool encryptNames = false,
        bool solid = true,
        string? method = null,
        string? dictionary = null,
        string? updateMode = null,
        long volumeBytes = 0,
        IReadOnlyList<string>? excludes = null)
    {
        // -bsp1: 把百分比进度写到 stdout，否则重定向输出时引擎不报进度
        var args = $"a -t{format} -mx={Math.Clamp(level, 0, 9)} -y -bsp1";
        if (format == "7z" && solid)
        {
            args += " -ms=on";
        }

        // 方法（LZMA2 / Deflate / BZip2 / PPMd / Copy …）
        if (!string.IsNullOrWhiteSpace(method))
        {
            args += $" -m0={method.Trim()}";
        }

        // 字典大小（例如 64m、256k）
        if (!string.IsNullOrWhiteSpace(dictionary))
        {
            args += $" -md={dictionary.Trim()}";
        }

        // 分卷：-v<size>b
        if (volumeBytes > 0)
        {
            args += $" -v{volumeBytes}b";
        }

        // 更新模式：添加并替换 / 仅更新 / 同步 / 刷新
        args += updateMode?.Trim().ToLowerInvariant() switch
        {
            "update" => " -up0q3r2x1y2z1w2",
            "freshen" => " -up0q3r2x1y2z1w2",
            "sync" => " -u- -up0q0r2x2y2z2w2",
            _ => string.Empty,
        };

        if (excludes is not null)
        {
            foreach (var exclude in excludes.Where(e => !string.IsNullOrWhiteSpace(e)))
            {
                args += $" -x!\"{exclude.Trim()}\"";
            }
        }

        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
            if (encryptNames && format == "7z")
            {
                args += " -mhe=on";
            }
        }

        args += $" \"{archivePath}\"";
        foreach (var input in inputs)
        {
            args += $" \"{input}\"";
        }

        return args;
    }

    public static string BuildExtractArgs(
        string archivePath,
        string outputDirectory,
        string? password = null,
        string overwriteSwitch = "-y",
        bool eliminateRoot = false,
        bool intoSubfolder = false,
        string? mask = null)
    {
        var args = $"x -bsp1 {overwriteSwitch} -o\"{outputDirectory}\"";

        // 消除多余根目录（经典版的 e 开关语义：只保留一层文件夹结构）
        if (eliminateRoot)
        {
            args += " -spe";
        }

        if (intoSubfolder)
        {
            // 解到以压缩包名命名的子目录（引擎自己建）
            args += " -ad";
        }

        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
        }

        args += $" \"{archivePath}\"";

        if (!string.IsNullOrWhiteSpace(mask))
        {
            foreach (var pattern in mask.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                args += $" \"{pattern.Trim()}\"";
            }
        }

        return args;
    }

    /// <summary>Extracts a single entry (include-filter by archive path).</summary>
    public static string BuildExtractFileArgs(
        string archivePath,
        string outputDirectory,
        string entryPath,
        string? password = null)
    {
        // 7z 语法: x [switches] <archive> <include masks...>
        var args = $"x -bsp1 -y -o\"{outputDirectory}\"";
        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
        }

        args += $" \"{archivePath}\" \"{entryPath}\"";
        return args;
    }

    /// <summary>Archive integrity test (t command).</summary>
    public static string BuildTestArgs(
        IReadOnlyList<string> archivePaths,
        string? password = null)
    {
        var args = "t -bsp1 -y";
        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
        }

        foreach (var archive in archivePaths)
        {
            args += $" \"{archive}\"";
        }

        return args;
    }

    /// <summary>Deletes entries from an existing archive (d command).</summary>
    public static string BuildDeleteArgs(
        string archivePath,
        IReadOnlyList<string> entryPaths)
    {
        var args = $"d -y \"{archivePath}\"";
        foreach (var path in entryPaths)
        {
            args += $" \"{path}\"";
        }

        return args;
    }

    /// <summary>Renames an entry inside an existing archive (rn command).</summary>
    public static string BuildRenameArgs(
        string archivePath,
        string oldPath,
        string newPath) =>
        $"rn -y \"{archivePath}\" \"{oldPath}\" \"{newPath}\"";

    /// <summary>Computes hashes of archive contents (h command).</summary>
    public static string BuildHashArgs(string archivePath) =>
        $"h -y \"{archivePath}\"";

    /// <summary>写入压缩包注释（-z 需要一个存放注释文本的文件）。</summary>
    public static string BuildCommentArgs(string archivePath, string commentFile) =>
        $"a -y -z\"{commentFile}\" \"{archivePath}\"";

    /// <summary>
    /// 在压缩包内新建空文件/空文件夹：7-Zip 只能把磁盘上的实体加进去，
    /// 因此先在临时目录造一个同名空项再 a 进包。
    /// </summary>
    public static string BuildCreateEntryArgs(
        string archivePath,
        string workingDirectory,
        string entryName) =>
        $"a -y -spf2 \"{archivePath}\" \"{Path.Combine(workingDirectory, entryName)}\"";

    /// <summary>基准测试（b 命令），用于「工具 → 基准测试」。</summary>
    public static string BuildBenchmarkArgs(int threads = 1, string dictionary = "24") =>
        $"b -mmt{Math.Max(1, threads)} -md={dictionary}";

    public static async Task<OperationResult> RunAsync(
        string engine,
        string args,
        string workDirectory,
        Action<int>? reportPercent,
        Action<string>? reportStatus,
        CancellationToken cancellationToken,
        Action<string>? reportItem = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = engine,
            Arguments = args,
            WorkingDirectory = workDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // 关闭 stdin: 加密包若无密码会提示输入, 立即 EOF 失败而非挂起
            RedirectStandardInput = true,
            // 引擎按 UTF-8 输出进度行（含条目路径），避免中文条目别名乱码
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var process = new Process { StartInfo = psi };
        var output = new StringBuilder();
        process.OutputDataReceived += (sender, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (output)
            {
                output.AppendLine(e.Data);
            }

            var (percent, item) = TryParseProgress(e.Data);
            if (percent is not null)
            {
                reportPercent?.Invoke(percent.Value);
                if (item is not null)
                {
                    reportItem?.Invoke(item);
                }
            }
        };
        process.ErrorDataReceived += (sender, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (output)
            {
                output.AppendLine(e.Data);
            }
        };
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { /* already gone */ }
            try { await process.WaitForExitAsync(); } catch { }
            return new OperationResult(false, true, false, -1, "已取消");
        }

        process.WaitForExit();
        string text;
        lock (output)
        {
            text = output.ToString();
        }

        var needsPassword = text.Contains("Wrong password", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Enter password", StringComparison.OrdinalIgnoreCase);
        return new OperationResult(
            process.ExitCode == 0,
            false,
            needsPassword,
            process.ExitCode,
            text.Length > 600 ? text[^600..] : text);
    }

    /// <summary>
    /// Parses a 7z progress line (" 55% 12 - path\to\file" / "100%") into the
    /// percentage plus the item name the engine is working on.
    /// </summary>
    private static (int? Percent, string? Item) TryParseProgress(string line)
    {
        var t = line.TrimStart();
        var i = 0;
        while (i < t.Length && char.IsDigit(t[i]))
        {
            ++i;
        }

        if (i > 0 && i < t.Length && t[i] == '%' && int.TryParse(t[..i], out var value))
        {
            // 形如 " 55% 12 - 1210\a.zip"：取破折号之后的条目名
            var rest = t[(i + 1)..].TrimStart();
            var dash = rest.IndexOf(" - ", StringComparison.Ordinal);
            var item = dash >= 0 ? rest[(dash + 3)..].Trim() : null;
            return (value, string.IsNullOrEmpty(item) ? null : item);
        }

        return (null, null);
    }
}
