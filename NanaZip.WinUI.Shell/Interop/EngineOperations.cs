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
        bool solid = true)
    {
        var args = $"a -t{format} -mx={Math.Clamp(level, 0, 9)} -y";
        if (format == "7z" && solid)
        {
            args += " -ms=on";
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
        string overwriteSwitch = "-y")
    {
        var args = $"x {overwriteSwitch} -o\"{outputDirectory}\"";
        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
        }

        args += $" \"{archivePath}\"";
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
        var args = $"x -y -o\"{outputDirectory}\"";
        if (!string.IsNullOrEmpty(password))
        {
            args += $" -p{password}";
        }

        args += $" \"{archivePath}\" \"{entryPath}\"";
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

    public static async Task<OperationResult> RunAsync(
        string engine,
        string args,
        string workDirectory,
        Action<int>? reportPercent,
        Action<string>? reportStatus,
        CancellationToken cancellationToken)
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

            var percent = TryParsePercent(e.Data);
            if (percent is not null)
            {
                reportPercent?.Invoke(percent.Value);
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

    /// <summary>Parses leading "NN%" progress lines from the 7z console output.</summary>
    private static int? TryParsePercent(string line)
    {
        var t = line.TrimStart();
        var i = 0;
        while (i < t.Length && char.IsDigit(t[i]))
        {
            ++i;
        }

        if (i > 0 && i < t.Length && t[i] == '%' && int.TryParse(t[..i], out var value))
        {
            return value;
        }

        return null;
    }
}
