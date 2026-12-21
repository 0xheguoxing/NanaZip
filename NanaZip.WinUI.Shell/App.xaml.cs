using Microsoft.UI.Xaml;
using NanaZip.WinUI.Shell.Interop;
using System.IO;

namespace NanaZip.WinUI.Shell;

/// <summary>
/// Phase 0 spike entry point for the WinUI 3 shell.
/// Supports a headless "--selftest" mode that runs the engine smoke flow
/// without creating any window (used for CI-style verification).
/// </summary>
public partial class App : Application
{
    private MainWindow? _window;

    /// <summary>
    /// True while the app runs a File Explorer context-menu command. The classic
    /// NanaZip interaction shows only the windows that command needs (parameter
    /// dialog and/or the single progress window) - never the file manager window -
    /// so the shell keeps the main window hidden and exits when the work is done.
    /// </summary>
    public static bool HeadlessCommand { get; private set; }

    /// <summary>主窗口句柄，文件/文件夹选择器需要它做 owner 初始化。</summary>
    public static IntPtr ActiveWindowHandle
    {
        get
        {
            try
            {
                var window = Current is App { _window: { } main } ? main : null;
                return window is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(window);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }
    }

    private static int s_pendingWork;
    private static int s_openCommandWindows;

    public App()
    {
        this.InitializeComponent();
        this.UnhandledException += (_, args) => LogCrash("XamlUnhandled", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCrash("AppDomain", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
            LogCrash("UnobservedTask", args.Exception);
    }

    /// <summary>
    /// Writes unexpected exceptions to %TEMP%\NanaZipShellCrash.log. Without this
    /// a WinUI shell that dies in a dialog leaves no trace at all.
    /// </summary>
    private static void LogCrash(string source, Exception? exception)
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "NanaZipShellCrash.log");
            File.AppendAllText(path,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {exception}{Environment.NewLine}");
        }
        catch
        {
            // 日志写不进去也不能影响主流程
        }
    }

    /// <summary>
    /// Registers a window that belongs to one command flow (dialogs, progress).
    /// In headless command mode the app quits as soon as the last one closes,
    /// which mirrors the classic behaviour of a context-menu command exiting.
    /// </summary>
    public static void TrackCommandWindow(Window window)
    {
        Interlocked.Increment(ref s_openCommandWindows);
        window.Closed += (sender, args) =>
        {
            Interlocked.Decrement(ref s_openCommandWindows);
            MaybeExit();
        };
    }

    /// <summary>Marks the start of one engine operation.</summary>
    public static void BeginWork() => Interlocked.Increment(ref s_pendingWork);

    /// <summary>Marks the end of one engine operation.</summary>
    public static void EndWork()
    {
        Interlocked.Decrement(ref s_pendingWork);
        MaybeExit();
    }

    /// <summary>Quits a headless command once nothing is left on screen or running.</summary>
    public static void MaybeExit()
    {
        if (!HeadlessCommand)
        {
            return;
        }

        if (Volatile.Read(ref s_pendingWork) <= 0 && Volatile.Read(ref s_openCommandWindows) <= 0)
        {
            Current?.Exit();
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var commandLine = Environment.GetCommandLineArgs();
        if (commandLine.Contains("--selftest"))
        {
            _ = RunSelfTestAsync();
            return;
        }

        // 解析命令行契约: --flag [value]（可重复）与位置参数
        var options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string? positional = null;
        for (var i = 1; i < commandLine.Length; ++i)
        {
            var arg = commandLine[i];
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var name = arg[2..];
                var valueIndex = i + 1;
                if (valueIndex < commandLine.Length
                    && !commandLine[valueIndex].StartsWith("--", StringComparison.Ordinal))
                {
                    if (!options.TryGetValue(name, out var list))
                    {
                        list = new List<string>();
                        options[name] = list;
                    }
                    list.Add(commandLine[valueIndex]);
                    ++i;
                }
                else
                {
                    if (!options.TryGetValue(name, out var list))
                    {
                        list = new List<string>();
                        options[name] = list;
                    }
                    list.Add(string.Empty);
                }
            }
            else if (positional is null)
            {
                positional = arg;
            }
        }

        string? GetOption(string name) =>
            options.TryGetValue(name, out var list) && list.Count > 0
                ? SanitizeValue(list[^1])
                : null;
        IReadOnlyList<string> GetAll(string name) =>
            options.TryGetValue(name, out var list)
                ? list.Select(SanitizeValue)
                    .Where(value => value.Length > 0)
                    .ToList()
                : Array.Empty<string>();

        // 防御性处理：外部工具拼接命令行时若留下多余引号，路径会带上引号，
        // 直接 CreateDirectory 会失败。Windows 路径本身不允许引号。
        static string SanitizeValue(string value) =>
            value.Replace("\"", string.Empty).Trim();

        // 右键菜单命令契约（ShellExtension → WinUI 壳）。
        // 经典交互：这些命令只显示自己需要的窗口，不显示文件管理器主窗口。
        var isShellCommand =
            options.ContainsKey("compress")
            || options.ContainsKey("compress-dialog")
            || options.ContainsKey("extract")
            || options.ContainsKey("extract-dialog")
            || options.ContainsKey("test")
            || options.ContainsKey("hash");
        if (isShellCommand)
        {
            HeadlessCommand = true;
        }

        this._window = new MainWindow();
        if (!HeadlessCommand)
        {
            this._window.Activate();
        }

        if (options.ContainsKey("open") && GetOption("open") is { } openTarget)
        {
            _ = this._window.OpenPathAsync(openTarget);
            return;
        }

        if (options.ContainsKey("compress-dialog"))
        {
            var inputs = GetAll("input");
            if (inputs.Count > 0)
            {
                this._window.ShowCompressDialogFor(inputs);
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (options.ContainsKey("compress"))
        {
            var archive = GetOption("archive");
            var inputs = GetAll("input");
            if (archive is not null && inputs.Count > 0)
            {
                _ = RunCommandAsync(() => this._window!.RunCompressionAsync(
                    new Dialogs.CompressRequest(
                        archive,
                        inputs,
                        GetOption("format") ?? "7z",
                        5,
                        GetOption("password"),
                        false)));
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (options.ContainsKey("extract-dialog"))
        {
            var archives = GetAll("archive");
            if (archives.Count > 0)
            {
                this._window.ShowExtractDialogFor(archives, GetOption("default-dir"));
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (options.ContainsKey("extract"))
        {
            var archives = GetAll("archive");
            if (archives.Count > 0)
            {
                var outDir = GetOption("out")
                    ?? Path.GetDirectoryName(archives[0])
                    ?? Environment.CurrentDirectory;
                _ = RunCommandAsync(() => this._window!.RunExtractionAsync(
                    new Dialogs.ExtractRequest(
                        archives[0],
                        outDir,
                        GetOption("password"),
                        "-y",
                        archives),
                    options.ContainsKey("smart")));
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (options.ContainsKey("test"))
        {
            var archives = GetAll("archive");
            if (archives.Count > 0)
            {
                _ = RunCommandAsync(() => this._window!.RunTestAsync(archives));
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (options.ContainsKey("hash"))
        {
            var files = GetAll("file");
            if (files.Count > 0)
            {
                _ = RunCommandAsync(() => this._window!.RunHashAsync(
                    GetOption("hash") ?? "ALL", files));
            }
            else
            {
                MaybeExit();
            }
            return;
        }

        if (commandLine.Contains("--demo") && positional is null)
        {
            this._window.RunDemoOnLaunch();
            return;
        }

        if (positional is not null)
        {
            _ = this._window.OpenPathAsync(positional);
        }
    }

    /// <summary>
    /// Runs one command flow as tracked work so a headless context-menu command
    /// keeps the process alive until the operation (and its windows) finish.
    /// </summary>
    private static async Task RunCommandAsync(Func<Task> flow)
    {
        BeginWork();
        try
        {
            await flow();
        }
        catch (Exception ex)
        {
            Dialogs.PreviewWindow.FromText("操作失败", ex.Message).Activate();
        }
        finally
        {
            EndWork();
        }
    }

    /// <summary>
    /// Headless self-test: drives the real engine binary through the same
    /// code paths the UI dialogs use (argument builders + runner), then
    /// asserts expected outcomes. No window is created.
    /// Exit code: 0 = all assertions passed, 1 = at least one failed.
    /// </summary>
    private static async Task RunSelfTestAsync()
    {
        var logPath = Path.Combine(Path.GetTempPath(), "NanaZipShellSelfTest.log");
        var lines = new List<string> { $"selftest start {DateTime.Now:HH:mm:ss}" };
        var checks = new List<(string Name, bool Passed, string Detail)>();

        void Check(string name, bool passed, string detail) =>
            checks.Add((name, passed, detail));
        void Info(string text) => lines.Add($"INFO: {text}");
        static string Tail(string text, int length) =>
            text.ReplaceLineEndings(" § ")[^Math.Min(length, text.Length)..];

        try
        {
            // ---------- TC1 基础冒烟：压缩 → 校验 → 列表解析 ----------
            Info("TC1: 冒烟流程（a → t → l -slt），经 CompressSmokeAsync");
            var smokeCts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var percentLog = new List<int>();
            var result = await EngineLauncher.CompressSmokeAsync(
                null,
                status => lines.Add($"STATUS: {status}"),
                percent => percentLog.Add(percent),
                smokeCts.Token);
            Check("TC1.1 压缩+校验成功", result.Success, result.Summary);
            Check("TC1.2 进度回调被触发", percentLog.Count > 0,
                $"回调 {percentLog.Count} 次，首末值 {percentLog.FirstOrDefault()}%→{percentLog.LastOrDefault()}%");
            Check("TC1.3 网格行已解析(≥3)", result.Entries.Count >= 3,
                $"实际 {result.Entries.Count} 行");
            Check("TC1.4 无杂行(压缩包自身不入列表)", result.Success
                && !result.Entries.Any(e => e.Name.Contains(':')),
                "首块(压缩包头)已被跳过");
            var folderRow = result.Entries.FirstOrDefault(e => e.IsFolder);
            Check("TC1.5 文件夹行:大小占位—/标记D", folderRow is not null
                && folderRow.SizeText == "—", folderRow?.Attributes ?? "无文件夹行");
            var fileRow = result.Entries.FirstOrDefault(e => !e.IsFolder);
            Check("TC1.6 文件行:人类可读大小", fileRow is not null
                && fileRow.SizeText.EndsWith("KB"), fileRow?.SizeText ?? "无文件行");
            foreach (var entry in result.Entries)
            {
                lines.Add(
                    $"ROW: {entry.Name} | size={entry.SizeText} | packed={entry.PackedText}"
                    + $" | ratio={entry.RatioText} | modified={entry.ModifiedText}"
                    + $" | attr={entry.Attributes} | folder={entry.IsFolder}");
            }

            // ---------- TC3 导航模型（纯函数，无 UI） ----------
            Info("TC3: ChildrenOf / Descend / Ascend（阶段 3 浏览器导航）");
            var rootChildren = ArchiveNavigation.ChildrenOf(result.Entries, string.Empty);
            Check("TC3.1 根目录仅列直接子项",
                rootChildren.Count == 1 && rootChildren[0].Name == "src",
                $"实际 {rootChildren.Count} 项: {string.Join(", ", rootChildren.Select(e => e.Name))}");
            var childFolder = ArchiveNavigation.Descend(string.Empty, "src");
            Check("TC3.2 Descend 计算子路径", childFolder == "src", childFolder ?? "null");
            var subChildren = ArchiveNavigation.ChildrenOf(result.Entries, childFolder!);
            Check("TC3.3 子目录列出全部文件",
                subChildren.Count == 2 && subChildren.All(e => !e.IsFolder),
                $"实际 {subChildren.Count} 项");
            Check("TC3.4 列表显示用叶子名",
                subChildren.All(e => e.DisplayName is "a.txt" or "b.txt"),
                string.Join(", ", subChildren.Select(e => e.DisplayName)));
            var ascended = ArchiveNavigation.Ascend(childFolder!);
            Check("TC3.5 Ascend 返回根", ascended == string.Empty, ascended ?? "null");
            Check("TC3.6 根目录无法再上级", ArchiveNavigation.Ascend(string.Empty) is null,
                "根目录 Ascend 返回 null");
            var deep = ArchiveNavigation.Descend(childFolder!, "core");
            Check("TC3.7 多级 Descend", deep == "src/core", deep);

            // ---------- TC2 阶段2管线：加密压缩 → 错误密码 → 正确密码解压 ----------
            Info("TC2: zip(带密码+级别5) → 错误密码拒绝 → 正确密码解压+文件核对");
            var engine = EngineLauncher.FindEngine();
            Check("TC2.0 引擎可定位", engine is not null, engine ?? "未找到");
            if (engine is not null)
            {
                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                var work = Path.Combine(Path.GetTempPath(), "NanaZipShellPhase2Test");
                Directory.CreateDirectory(work);
                var inputs = new[] { EngineLauncher.EnsureSamples() };
                var zipPath = Path.Combine(work, "protected.zip");

                var compressArgs = EngineOperations.BuildCompressArgs(
                    zipPath, inputs, "zip", 5, "test123");
                Info($"压缩参数: {compressArgs}");
                var compress = await EngineOperations.RunAsync(
                    engine, compressArgs, work, null, null, cts.Token);
                Check("TC2.1 带密码压缩成功", compress.Ok, $"exit={compress.ExitCode}");
                Check("TC2.2 加密包落盘", File.Exists(zipPath),
                    $"{(File.Exists(zipPath) ? new FileInfo(zipPath).Length : 0)} 字节");

                var wrong = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractArgs(
                        zipPath, Path.Combine(work, "out-wrong"), "badpwd", "-y"),
                    work, null, null, cts.Token);
                Check("TC2.3 错误密码被拒绝", !wrong.Ok, $"exit={wrong.ExitCode}");
                Check("TC2.4 UI能识别需要密码", wrong.NeedsPassword,
                    Tail(wrong.Output, 200));

                var right = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractArgs(
                        zipPath, Path.Combine(work, "out-ok"), "test123", "-y"),
                    work, null, null, cts.Token);
                var filesVerified = File.Exists(Path.Combine(work, "out-ok", "src", "a.txt"))
                    && File.Exists(Path.Combine(work, "out-ok", "src", "b.txt"));
                Check("TC2.5 正确密码解压成功", right.Ok, $"exit={right.ExitCode}");
                Check("TC2.6 解压产物文件核对", filesVerified,
                    "out-ok\\src\\a.txt 与 b.txt 均存在");

                var sampleArchive = Path.Combine(
                    Path.GetTempPath(), "NanaZipShellSmoke", "sample.7z");
                var extract7z = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractArgs(
                        sampleArchive, Path.Combine(work, "out-7z"), null, "-y"),
                    work, null, null, cts.Token);
                Check("TC2.7 7z 无密码解压", extract7z.Ok, $"exit={extract7z.ExitCode}");

                // ---------- TC4 单文件提取（阶段 4 预览管线, 无 UI） ----------
                var single = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractFileArgs(
                        sampleArchive, Path.Combine(work, "out-single"), "src\\a.txt"),
                    work, null, null, cts.Token);
                var singleVerified = File.Exists(
                    Path.Combine(work, "out-single", "src", "a.txt"));
                Check("TC4.1 单文件提取成功",
                    single.Ok && singleVerified, $"exit={single.ExitCode}");
                var protectedListing = EngineLauncher.ListArchiveEntries(engine, zipPath);
                Check("TC4.2 列表标记加密条目",
                    protectedListing.Any(e => e.IsEncrypted),
                    $"{protectedListing.Count(e => e.IsEncrypted)}/"
                    + $"{protectedListing.Count} 条标记 Encrypted=+");
                var encEntry = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractFileArgs(
                        zipPath,
                        Path.Combine(work, "out-enc"),
                        "src\\a.txt",
                        "test123"),
                    work, null, null, cts.Token);
                var encVerified = File.Exists(Path.Combine(work, "out-enc", "src", "a.txt"));
                Check("TC4.3 带密码提取加密条目",
                    encEntry.Ok && encVerified, $"exit={encEntry.ExitCode}");

                // ---------- TC5 压缩包修改操作（添加/删除/重命名/哈希, 无 UI） ----------
                var modifyArchive = Path.Combine(work, "modify.7z");
                var modifyBase = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildCompressArgs(modifyArchive, inputs, "7z", 5),
                    work, null, null, cts.Token);
                Check("TC5.1 创建基底压缩包", modifyBase.Ok, $"exit={modifyBase.ExitCode}");

                var extraInput = Path.Combine(work, "extra");
                Directory.CreateDirectory(extraInput);
                File.WriteAllText(Path.Combine(extraInput, "c.txt"), "extra-content");
                var add = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildCompressArgs(modifyArchive, new[] { extraInput }, "7z", 5),
                    work, null, null, cts.Token);
                var modifyListing = EngineLauncher.ListArchiveEntries(engine, modifyArchive);
                Check("TC5.2 添加条目进已有压缩包",
                    add.Ok && modifyListing.Any(e => e.Name.EndsWith("c.txt")),
                    $"条目数={modifyListing.Count}");

                var deleteOp = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildDeleteArgs(modifyArchive, new[] { "src\\a.txt" }),
                    work, null, null, cts.Token);
                modifyListing = EngineLauncher.ListArchiveEntries(engine, modifyArchive);
                Check("TC5.3 删除条目",
                    deleteOp.Ok && !modifyListing.Any(e => e.Name == "src\\a.txt"),
                    $"条目数={modifyListing.Count}");

                var renameOp = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildRenameArgs(
                        modifyArchive, "src\\b.txt", "src\\renamed.txt"),
                    work, null, null, cts.Token);
                modifyListing = EngineLauncher.ListArchiveEntries(engine, modifyArchive);
                Check("TC5.4 重命名条目",
                    renameOp.Ok && modifyListing.Any(e => e.Name == "src\\renamed.txt"),
                    $"条目数={modifyListing.Count}");

                var hashOp = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildHashArgs(modifyArchive),
                    work, null, null, cts.Token);
                Check("TC5.5 哈希计算", hashOp.Ok, Tail(hashOp.Output, 120));

                // ---------- TC6 文件系统浏览（阶段 4, 无 UI） ----------
                var fsRoot = Path.Combine(work, "fsroot");
                Directory.CreateDirectory(Path.Combine(fsRoot, "sub"));
                File.WriteAllText(Path.Combine(fsRoot, "sub", "f.txt"), "fs-content");
                File.WriteAllText(Path.Combine(fsRoot, "top.txt"), "top");
                var fsListing = FileSystemListing.Children(fsRoot.Replace('\\', '/'));
                Check("TC6.1 目录仅列直接子项",
                    fsListing.Count == 2
                    && fsListing.Any(e => e.DisplayName == "sub")
                    && fsListing.Any(e => e.DisplayName == "top.txt"),
                    $"实际 {fsListing.Count} 项");
                var fsSub = ArchiveNavigation.Descend(fsRoot.Replace('\\', '/'), "sub");
                var fsChildren = FileSystemListing.Children(fsSub);
                Check("TC6.2 进入子目录",
                    fsChildren.Count == 1 && fsChildren[0].DisplayName == "f.txt",
                    $"实际 {fsChildren.Count} 项");
                var fsParent = ArchiveNavigation.Ascend(fsSub);
                Check("TC6.3 上级返回原目录",
                    fsParent == fsRoot.Replace('\\', '/'), fsParent ?? "null");
            }

            // ---------- TC7 ZIP 缺目录条目时补全 + 内层压缩包识别 ----------
            Info("TC7: 目录合成与内层压缩包");
            var zipLike = new List<EngineLauncher.EntryInfo>
            {
                new(@"报告\config.json", 10, 5, string.Empty, "A", false),
                new(@"报告\README.md", 20, 8, string.Empty, "A", false),
                new(@"报告\失败用例\case.json", 30, 9, string.Empty, "A", false),
            };
            var synthesized = ArchiveNavigation.SynthesizeFolders(zipLike);
            var zipRoot = ArchiveNavigation.ChildrenOf(synthesized, string.Empty);
            Check("TC7.1 ZIP 根目录不为空", zipRoot.Count == 1 && zipRoot[0].IsFolder,
                $"根目录 {zipRoot.Count} 项：{string.Join(",", zipRoot.Select(r => r.DisplayName))}");
            Check("TC7.2 补出两级目录",
                synthesized.Any(e => e.IsFolder && e.DisplayName == "报告")
                && synthesized.Any(e => e.IsFolder && e.DisplayName == "失败用例"),
                $"共 {synthesized.Count(e => e.IsFolder)} 个目录行");
            var reportChildren = ArchiveNavigation.ChildrenOf(synthesized, "报告");
            Check("TC7.3 进入合成目录后列出 3 项", reportChildren.Count == 3,
                $"实际 {reportChildren.Count} 项");
            Check("TC7.4 重复合成不产生重复行",
                ArchiveNavigation.SynthesizeFolders(synthesized).Count == synthesized.Count,
                $"{synthesized.Count} → {ArchiveNavigation.SynthesizeFolders(synthesized).Count}");
            Check("TC7.5 识别内层压缩包扩展名",
                EngineLauncher.IsArchiveName("inner.zip")
                && EngineLauncher.IsArchiveName("A.7Z")
                && !EngineLauncher.IsArchiveName("readme.md")
                && !EngineLauncher.IsArchiveName("noext"),
                "zip/7Z 命中，md/无扩展名不命中");

            // ---------- TC8 参数构造器（压缩/解压高级选项） ----------
            Info("TC8: 高级参数构造");
            var advancedCompressArgs = EngineOperations.BuildCompressArgs(
                @"C:\out.7z",
                new[] { @"C:\in" },
                format: "7z",
                level: 9,
                password: "pw",
                encryptNames: true,
                solid: true,
                method: "LZMA2",
                dictionary: "64m",
                updateMode: "update",
                volumeBytes: 100L * 1024 * 1024,
                excludes: new[] { "*.tmp", "bin" });
            Check("TC8.1 压缩参数含方法/字典", advancedCompressArgs.Contains("-m0=LZMA2") && advancedCompressArgs.Contains("-md=64m"),
                advancedCompressArgs);
            Check("TC8.2 压缩参数含分卷与排除",
                advancedCompressArgs.Contains("-v104857600b") && advancedCompressArgs.Contains("-x!\"*.tmp\""),
                advancedCompressArgs);
            Check("TC8.3 压缩参数含更新模式与加密头",
                advancedCompressArgs.Contains("-up0q3r2x1y2z1w2") && advancedCompressArgs.Contains("-mhe=on"),
                "update + mhe");

            var extractArgs = EngineOperations.BuildExtractArgs(
                @"C:\a.7z", @"C:\out", "pw", "-aos", eliminateRoot: true, intoSubfolder: true, mask: "*.txt;*.md");
            Check("TC8.4 解压参数含 -spe/-ad/掩码",
                extractArgs.Contains(" -spe") && extractArgs.Contains(" -ad")
                && extractArgs.Contains("\"*.txt\"") && extractArgs.Contains("\"*.md\"")
                && extractArgs.Contains("-aos"),
                extractArgs);
            Check("TC8.5 注释/新建条目参数",
                EngineOperations.BuildCommentArgs(@"C:\a.zip", @"C:\c.txt").Contains("-z\"C:\\c.txt\"")
                && EngineOperations.BuildCreateEntryArgs(@"C:\a.zip", @"C:\tmp", "new.txt").Contains("-spf2"),
                "comment/create");
            Check("TC8.6 基准测试参数", EngineOperations.BuildBenchmarkArgs(4, "24").Contains("-mmt4"),
                EngineOperations.BuildBenchmarkArgs(4, "24"));

            // ---------- TC9 拆分 / 合并 ----------
            Info("TC9: 拆分与合并");
            var splitDir = Path.Combine(Path.GetTempPath(), "NanaZipShellPhase2Test", "split");
            Directory.CreateDirectory(splitDir);
            var bigFile = Path.Combine(splitDir, "big.bin");
            var payload = new byte[1000];
            for (var i = 0; i < payload.Length; ++i)
            {
                payload[i] = (byte)(i % 251);
            }

            File.WriteAllBytes(bigFile, payload);
            var parts = FileSplitter.Split(bigFile, 300);
            Check("TC9.1 拆分为 4 卷", parts.Count == 4,
                string.Join(",", parts.Select(Path.GetFileName)));
            Check("TC9.2 分卷大小正确",
                new FileInfo(parts[0]).Length == 300 && new FileInfo(parts[3]).Length == 100,
                $"{new FileInfo(parts[0]).Length}/{new FileInfo(parts[3]).Length}");
            var mergedFile = Path.Combine(splitDir, "merged.bin");
            var (outputPath, total) = FileSplitter.Combine(parts, mergedFile);
            Check("TC9.3 合并后长度一致", total == 1000 && new FileInfo(outputPath).Length == 1000, $"{total}");
            Check("TC9.4 合并后内容逐字节相同",
                File.ReadAllBytes(mergedFile).SequenceEqual(payload), "content");
            Check("TC9.5 能找到全部分卷", FileSplitter.FindParts(parts[0]).Count == 4,
                $"{FileSplitter.FindParts(parts[0]).Count} 个");

            // ---------- TC10 密码缓存 ----------
            Info("TC10: 密码缓存");
            PasswordCache.Clear();
            PasswordCache.Remember(@"C:\a.7z", "secret");
            Check("TC10.1 记住后可取回", PasswordCache.TryGet(@"C:\a.7z") == "secret",
                PasswordCache.TryGet(@"C:\a.7z") ?? "<null>");
            Check("TC10.2 未记录返回 null", PasswordCache.TryGet(@"C:\b.7z") is null, "null");
            Check("TC10.3 LastUsed 记录最后一次", PasswordCache.LastUsed == "secret",
                PasswordCache.LastUsed ?? "<null>");
            PasswordCache.Forget(@"C:\a.7z");
            Check("TC10.4 Forget 后清除", PasswordCache.TryGet(@"C:\a.7z") is null, "null");

            // ---------- TC11 选择辅助 / 外部工具 ----------
            Info("TC11: 选择与外部工具");
            var rows = new List<EngineLauncher.EntryInfo>
            {
                new("a.txt", 1, 1, "", "A", false),
                new("b.txt", 1, 1, "", "A", false),
                new("c.zip", 1, 1, "", "A", false),
                new("dir", 0, 0, "", "D", true),
            };
            var inverted = ArchiveNavigation.Invert(rows, new HashSet<string>(new[] { "a.txt" }));
            Check("TC11.1 反选排除已选", inverted.Count == 3 && inverted.All(e => e.Name != "a.txt"),
                string.Join(",", inverted.Select(e => e.Name)));
            Check("TC11.2 按类型选择 .txt",
                ArchiveNavigation.ByExtension(rows, "txt").Count == 2,
                $"{ArchiveNavigation.ByExtension(rows, "txt").Count} 个");
            Check("TC11.3 类型候选列表",
                ArchiveNavigation.DistinctExtensions(rows).SequenceEqual(new[] { ".txt", ".zip" }),
                string.Join(",", ArchiveNavigation.DistinctExtensions(rows)));
            Check("TC11.4 文本类型判定",
                ExternalTools.IsTextPreviewable("a.txt") && ExternalTools.IsTextPreviewable("A.JSON")
                && !ExternalTools.IsTextPreviewable("a.png"),
                "txt/json 命中，png 不命中");
            var settings = ClassicSettings.Load();
            Check("TC11.5 未配置外部工具时提示配置",
                ExternalTools.NeedsConfiguration(
                    new ClassicSettings(), ExternalOpenMode.Viewer),
                "Viewer 为空 → 需要配置");
            Check("TC11.6 系统默认打开不需要工具",
                !ExternalTools.NeedsConfiguration(settings, ExternalOpenMode.SystemDefault),
                "SystemDefault");

            // ---------- TC12 压缩包级信息 ----------
            Info("TC12: 压缩包信息（Type/Solid/方法）");
            if (result.ArchivePath is { Length: > 0 } infoArchive && File.Exists(infoArchive))
            {
                var summary = EngineLauncher.ReadArchiveSummary(
                    EngineLauncher.FindEngine()!, infoArchive);
                Check("TC12.1 读到压缩包信息", summary is not null,
                    summary?.Type ?? "<null>");
                Check("TC12.2 类型与条目数", summary is not null
                    && summary.Type.Length > 0 && summary.EntryCount > 0,
                    $"{summary?.Type} / {summary?.EntryCount} 项");
                Check("TC12.3 方法字段非空", summary is not null && summary.Method.Length > 0,
                    summary?.Method ?? "<空>");
            }
            else
            {
                Check("TC12 压缩包信息（跳过：无样例包）", true, "skipped");
            }
        }
        catch (Exception ex)
        {
            checks.Add(("自测流程异常", false, ex.Message));
        }

        lines.Add("--- assertions ---");
        foreach (var check in checks)
        {
            lines.Add(
                $"[{(check.Passed ? "PASS" : "FAIL")}] {check.Name} | {check.Detail}");
        }

        var passed = checks.Count(check => check.Passed);
        lines.Add($"CHECK-SUMMARY: {passed}/{checks.Count} passed");
        lines.Add("selftest done");
        await File.WriteAllLinesAsync(logPath, lines);
        Environment.Exit(passed == checks.Count && checks.Count > 0 ? 0 : 1);
    }
}
