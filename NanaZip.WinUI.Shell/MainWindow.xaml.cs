using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NanaZip.WinUI.Shell.Interop;
using NanaZip.WinUI.Shell.Identity;
using System.IO;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;

namespace NanaZip.WinUI.Shell;

/// <summary>
/// Main window: single-page browser per the design mockup. No navigation view.
/// </summary>
public sealed partial class MainWindow : Window
{
    private string? _lastArchivePath;
    private string _archivePath = string.Empty;
    private IReadOnlyList<EngineLauncher.EntryInfo> _entries =
        Array.Empty<EngineLauncher.EntryInfo>();
    private List<EngineLauncher.EntryInfo> _visibleRows = new();
    private string _currentFolder = string.Empty;
    private readonly Stack<string> _backStack = new();
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _autoRefreshTimer;
    private string? _autoRefreshPath;
    private DateTime _autoRefreshStamp;
    private bool _busy;
    /// <summary>嵌套压缩包返回栈：外层压缩包的路径/条目/当前位置。</summary>
    private readonly Stack<(string Path, IReadOnlyList<EngineLauncher.EntryInfo> Entries, string Folder)> _archiveStack = new();
    private string _themeSetting = "auto";
    private bool _micaEnabled = true;
    private bool _browseMode;
    private string _fsFolder = string.Empty;
    private int _sortColumn;
    private bool _sortDescending;
    private bool _compactView;

    public MainWindow()
    {
        this.InitializeComponent();

        // Mica backdrop + extended custom title bar.
        this.SystemBackdrop = new MicaBackdrop();
        this.ExtendsContentIntoTitleBar = true;
        this.SetTitleBar(this.AppTitleBar);
        this.Title = "NanaZip";

        // Reuse the original NanaZip icons.
        this.AppLogo.Source = new BitmapImage(new Uri(
            Path.Combine(AppContext.BaseDirectory, "Assets", "NanaZip.png")));

        if (this.AppWindow is not null)
        {
            // Pin the caption buttons to the standard 32px height so they share
            // the same geometry as the custom title bar row below.
            this.AppWindow.TitleBar.PreferredHeightOption =
                Microsoft.UI.Windowing.TitleBarHeightOption.Standard;
            this.AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            this.AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 1200, Height = 800 });
        }

        if (this.Content is FrameworkElement root)
        {
            root.ActualThemeChanged += (sender, args) => this.UpdateCaptionButtonColors();
        }

        this.UpdateCaptionButtonColors();

        this.Closed += this.OnClosed;
    }

    private async void OnClosed(object sender, WindowEventArgs args)
    {
        // Phase 0 convenience: try registering the sparse package identity on close
        // so the Win11 modern context menu keeps working for unpackaged builds.
        await SparsePackageRegistrar.TryRegisterAsync();
    }

    /// <summary>
    /// Caption button glyphs follow the theme: near-black on light, near-white
    /// on dark, with reduced alpha for the inactive state.
    /// </summary>
    private void UpdateCaptionButtonColors()
    {
        if (this.AppWindow is null)
        {
            return;
        }

        var isDark = (this.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark;
        this.AppWindow.TitleBar.ButtonForegroundColor = isDark
            ? Color.FromArgb(230, 255, 255, 255)
            : Color.FromArgb(230, 0, 0, 0);
        this.AppWindow.TitleBar.ButtonInactiveForegroundColor = isDark
            ? Color.FromArgb(153, 255, 255, 255)
            : Color.FromArgb(153, 0, 0, 0);
    }

    /// <summary>Opens an archive (or browses a folder) from a command-line path.</summary>
    public async Task OpenPathAsync(string path)
    {
        try
        {
            var engine = EngineLauncher.FindEngine();
            if (engine is null)
            {
                this.SetStatus("未找到引擎，无法打开。");
                return;
            }

            if (File.Exists(path))
            {
                this.SetStatus($"正在打开 {path}…");
                var entries = EngineLauncher.ListArchiveEntries(engine, path);
                var size = new FileInfo(path).Length;
                this.ShowList(new EngineLauncher.SmokeResult(
                    true,
                    $"已打开：{path}（{entries.Count} 项）",
                    path,
                    size,
                    entries));
                return;
            }

            if (Directory.Exists(path))
            {
                this._browseMode = true;
                this._fsFolder = path.Replace('\\', '/');
                this._backStack.Clear();
                this.EmptyState.Visibility = Visibility.Collapsed;
                this.ArchiveList.Visibility = Visibility.Visible;
                this.RefreshFsRows();
                return;
            }

            this.SetStatus($"路径不存在：{path}");
        }
        catch (Exception ex)
        {
            this.SetStatus($"打开失败：{ex.Message}");
        }
    }

    private async void AboutButtonClick(object sender, RoutedEventArgs e)
    {
        new Dialogs.AboutWindow().Activate();
    }

    private void SettingsButtonClick(object sender, RoutedEventArgs e)
    {
        var settings = new Dialogs.SettingsWindow();
        settings.ThemeChangeRequested += theme => this.DispatcherQueue.TryEnqueue(
            () =>
            {
                this.ApplyTheme(theme);
                AppSettings.Save(this._themeSetting, this._micaEnabled);
            });
        settings.MicaChangeRequested += enabled => this.DispatcherQueue.TryEnqueue(
            () =>
            {
                this.SetMica(enabled);
                AppSettings.Save(this._themeSetting, this._micaEnabled);
            });
        settings.RegisterSparseRequested += () => this.DispatcherQueue.TryEnqueue(
            async () => settings.SetSparseStatus(await SparsePackageRegistrar.TryRegisterAsync()));
        settings.RegisterAssociationsRequested += () => this.DispatcherQueue.TryEnqueue(
            () => settings.SetAssociationsStatus(ShellRegistration.RegisterAll()));
        settings.Activate();
    }

    private void ApplyTheme(ElementTheme theme)
    {
        if (this.Content is FrameworkElement root)
        {
            root.RequestedTheme = theme;
        }

        this._themeSetting = theme switch
        {
            ElementTheme.Light => "light",
            ElementTheme.Dark => "dark",
            _ => "auto",
        };
    }

    private void SetMica(bool enabled)
    {
        this._micaEnabled = enabled;
        this.SystemBackdrop = enabled ? new MicaBackdrop() : null;
    }

    private void CopyPathClick(object sender, RoutedEventArgs e)
    {
        if (this._lastArchivePath is null)
        {
            this.SetStatus("尚无可复制的路径，先执行一次压缩冒烟。");
            return;
        }

        new Dialogs.CopyPathWindow(this._lastArchivePath).Activate();
    }

    private void NewArchiveClick(object sender, RoutedEventArgs e)
    {
        if (this._browseMode)
        {
            var selected = this.FileList.SelectedItems
                .Cast<FrameworkElement>()
                .Select(item => (item.Tag as EngineLauncher.EntryInfo)?.Name)
                .Where(path => path is not null)
                .Select(path => path!.Replace('/', '\\'))
                .ToList();
            if (selected.Count == 0 && this._fsFolder.Length > 0)
            {
                selected.Add(this._fsFolder.Replace('/', '\\'));
            }

            if (selected.Count == 0)
            {
                this.SetStatus("请先进入一个文件夹，或选中要压缩的条目。");
                return;
            }

            var anchor = selected[0];
            var anchorDirectory = Directory.Exists(anchor)
                ? anchor
                : Path.GetDirectoryName(anchor) ?? Environment.CurrentDirectory;
            var browseDialog = new Dialogs.CompressDialogWindow(
                selected.ToArray(),
                Path.Combine(anchorDirectory, "archive.7z"));
            browseDialog.CompressRequested += request => this.DispatchOperation(
                () => this.RunCompressionAsync(request));
            browseDialog.Activate();
            return;
        }

        var addToExisting = this._lastArchivePath is not null;
        var hint = addToExisting
            ? "将添加到已打开的压缩包并合并同名内容。"
            : null;
        var dialog = new Dialogs.CompressDialogWindow(
            new[] { EngineLauncher.EnsureSamples() },
            this._lastArchivePath ?? EngineLauncher.DefaultCompressOutput,
            hint);
        dialog.CompressRequested += request => this.DispatchOperation(
            () => this.RunCompressionAsync(request));
        dialog.Activate();
    }

    /// <summary>为右键菜单打开压缩对话框（阶段 2 WinUI 对话框）。</summary>
    public void ShowCompressDialogFor(IReadOnlyList<string> inputs)
    {
        var first = inputs.Count > 0 ? inputs[0] : null;
        var anchorDirectory = first is not null
            ? (Directory.Exists(first) ? first : Path.GetDirectoryName(first) ?? ".")
            : Environment.CurrentDirectory;
        var dialog = new Dialogs.CompressDialogWindow(
            inputs.ToArray(),
            Path.Combine(anchorDirectory, "archive.7z"));
        dialog.CompressRequested += request => this.DispatchOperation(
            () => this.RunCompressionAsync(request));
        dialog.Activate();
    }

    /// <summary>为右键菜单打开解压对话框（阶段 2 WinUI 对话框）。</summary>
    public void ShowExtractDialogFor(
        IReadOnlyList<string> archives,
        string? outputDirectory = null)
    {
        var dialog = new Dialogs.ExtractDialogWindow(archives, outputDirectory);
        dialog.ExtractRequested += request => this.DispatchOperation(
            () => this.RunExtractionAsync(request));
        dialog.Activate();
    }

    /// <summary>为右键菜单打开解压对话框（单压缩包重载）。</summary>
    public void ShowExtractDialogFor(string archivePath, string? outputDirectory = null) =>
        this.ShowExtractDialogFor(new[] { archivePath }, outputDirectory);

    /// <summary>
    /// 把「对话框确认后启动的操作」串到 UI 线程，并登记为进行中的工作：
    /// 无窗口的命令流程要在此保持进程存活，直到进度窗口关闭。
    /// </summary>
    private void DispatchOperation(Func<Task> flow)
    {
        App.BeginWork();
        this.DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await flow();
            }
            finally
            {
                App.EndWork();
            }
        });
    }

    /// <summary>校验压缩包完整性（右键「测试压缩包」入口）。</summary>
    public async Task RunTestAsync(IReadOnlyList<string> archives)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.ReportFailure("未找到引擎，无法测试。");
            return;
        }

        // 经典交互：测试也只有一个进度窗口。
        var progress = new Dialogs.ProgressWindow(
            "正在测试",
            archives.Count == 1
                ? Path.GetFileName(archives[0])
                : $"{archives.Count} 个压缩包");
        progress.Activate();

        OperationResult operation;
        try
        {
            operation = await EngineOperations.RunAsync(
                engine,
                EngineOperations.BuildTestArgs(archives),
                Path.GetDirectoryName(archives[0]) ?? ".",
                progress.SetProgress,
                null,
                progress.Token,
                progress.SetStatus);
        }
        finally
        {
            progress.Close();
        }

        if (operation.Cancelled)
        {
            this.SetStatus("测试已取消。");
            return;
        }

        if (!operation.Ok)
        {
            this.ReportFailure(
                $"测试发现问题（退出码 {operation.ExitCode}）。{operation.Output}");
            return;
        }

        this.SetStatus($"测试通过：{archives.Count} 个压缩包完整。");
    }

    /// <summary>计算文件哈希（右键「计算哈希值」入口），结果窗口展示。</summary>
    public async Task RunHashAsync(string algorithm, IReadOnlyList<string> files)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.ReportFailure("未找到引擎，无法计算哈希。");
            return;
        }

        var args = "h -y";
        if (algorithm != "ALL")
        {
            args += $" -scrc{algorithm}";
        }

        foreach (var file in files)
        {
            args += $" \"{file}\"";
        }

        var operation = await EngineOperations.RunAsync(
            engine,
            args,
            Path.GetDirectoryName(files[0]) ?? ".",
            null, null, CancellationToken.None);
        if (!operation.Ok)
        {
            this.ReportFailure($"哈希计算失败（退出码 {operation.ExitCode}）。{operation.Output}");
            return;
        }

        this.SetStatus($"哈希计算完成（{algorithm}）。");
        Dialogs.PreviewWindow.FromText($"哈希值 ({algorithm})", operation.Output).Activate();
    }

    /// <summary>执行压缩（对话框确认后的入口，供命令行契约复用）。</summary>
    public async Task RunCompressionAsync(Dialogs.CompressRequest request)
    {
        try
        {
            await this.RunCompressionCoreAsync(request);
        }
        catch (Exception ex)
        {
            this.SetStatus($"压缩出错：{ex.Message}");
        }
    }

    /// <summary>执行解压（对话框确认后的入口，供命令行契约复用）。</summary>
    public async Task RunExtractionAsync(
        Dialogs.ExtractRequest request,
        bool smartMode = false)
    {
        try
        {
            await this.RunExtractionCoreAsync(request, smartMode);
        }
        catch (Exception ex)
        {
            this.ReportFailure($"解压出错：{ex.Message}");
        }
    }

    /// <summary>
    /// Classic error reporting: the operation window closes and a message window
    /// explains what went wrong (7-Zip behaves the same way).
    /// </summary>
    private void ReportFailure(string message)
    {
        this.SetStatus(message);
        Dialogs.PreviewWindow.FromText("NanaZip", message).Activate();
    }

    /// <summary>移动：压缩选中项，成功核验后删除原始条目（仅文件系统模式）。</summary>
    private async void MoveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!this._browseMode)
            {
                this.SetStatus("移动仅在文件系统浏览模式下可用（压缩包内请使用重命名/删除）。");
                return;
            }

            var selected = this.FileList.SelectedItems
                .Cast<FrameworkElement>()
                .Select(item => (item.Tag as EngineLauncher.EntryInfo)?.Name)
                .Where(path => path is not null)
                .Select(path => path!.Replace('/', '\\'))
                .ToList();
            if (selected.Count == 0)
            {
                this.SetStatus("请先选中要移动的条目。");
                return;
            }

            var anchor = selected[0];
            var anchorDirectory = Directory.Exists(anchor)
                ? anchor
                : Path.GetDirectoryName(anchor) ?? Environment.CurrentDirectory;
            var dialog = new Dialogs.CompressDialogWindow(
                selected.ToArray(),
                Path.Combine(anchorDirectory, $"moved-{DateTime.Now:HHmmss}.7z"),
                "移动模式：压缩成功并核验后，将删除选中的原始条目。",
                moveMode: true);
            dialog.CompressRequested += request => this.DispatchOperation(
                () => this.RunCompressionAsync(request));
            dialog.Activate();
        }
        catch (Exception ex)
        {
            this.SetStatus($"移动出错：{ex.Message}");
        }
    }

    private async void TestClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (this._lastArchivePath is null)
            {
                this.SetStatus("尚无压缩包可测试。");
                return;
            }

            var engine = EngineLauncher.FindEngine();
            if (engine is null)
            {
                this.SetStatus("未找到引擎。");
                return;
            }

            var operation = await EngineOperations.RunAsync(
                engine,
                $"t -y \"{this._lastArchivePath}\"",
                Path.GetDirectoryName(this._lastArchivePath) ?? ".",
                null, null, CancellationToken.None);
            this.SetStatus(operation.Ok
                ? "测试通过：所有条目完整。"
                : $"测试发现问题（退出码 {operation.ExitCode}）。");
        }
        catch (Exception ex)
        {
            this.SetStatus($"测试出错：{ex.Message}");
        }
    }

    private void InfoClick(object sender, RoutedEventArgs e)
    {
        if (this._lastArchivePath is null)
        {
            this.SetStatus("尚无压缩包信息可查看。");
            return;
        }

        var size = File.Exists(this._lastArchivePath)
            ? new FileInfo(this._lastArchivePath).Length
            : 0;
        var engine = EngineLauncher.FindEngine();
        var summary = engine is null
            ? null
            : EngineLauncher.ReadArchiveSummary(engine, this._lastArchivePath);
        new Dialogs.InfoWindow(this._lastArchivePath, size, this._entries.Count, summary).Activate();
    }

    private async void HashClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (this._lastArchivePath is null)
            {
                this.SetStatus("尚无压缩包可计算哈希。");
                return;
            }

            var engine = EngineLauncher.FindEngine();
            if (engine is null)
            {
                this.SetStatus("未找到引擎。");
                return;
            }

            var operation = await EngineOperations.RunAsync(
                engine,
                EngineOperations.BuildHashArgs(this._lastArchivePath),
                Path.GetDirectoryName(this._lastArchivePath) ?? ".",
                null, null, CancellationToken.None);
            if (!operation.Ok)
            {
                this.SetStatus($"哈希计算失败（退出码 {operation.ExitCode}）。");
                return;
            }

            new Dialogs.PreviewWindow("哈希值", operation.Output).Activate();
        }
        catch (Exception ex)
        {
            this.SetStatus($"哈希出错：{ex.Message}");
        }
    }

    private async void RenameClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var index = this.FileList.SelectedIndex;
            if (index < 0 || index >= this._visibleRows.Count)
            {
                this.SetStatus("请先选中一个条目（仅支持单选重命名）。");
                return;
            }

            var row = this._visibleRows[index];
            var newName = await Dialogs.RenameDialogWindow.PromptAsync(row.DisplayName);
            if (string.IsNullOrEmpty(newName) || newName == row.DisplayName)
            {
                return;
            }

            if (this._browseMode)
            {
                var oldPath = row.Name.Replace('/', '\\');
                var newPath = Path.Combine(
                    Path.GetDirectoryName(oldPath) ?? ".", newName);
                if (Directory.Exists(oldPath))
                {
                    Directory.Move(oldPath, newPath);
                }
                else
                {
                    File.Move(oldPath, newPath);
                }

                this.RefreshFsRows();
                this.SetStatus($"已重命名为 {newName}。");
                return;
            }

            var engine = EngineLauncher.FindEngine();
            if (engine is null)
            {
                this.SetStatus("未找到引擎。");
                return;
            }

            var prefix = row.Name[..(row.Name.Length - row.DisplayName.Length)];
            var operation = await EngineOperations.RunAsync(
                engine,
                EngineOperations.BuildRenameArgs(
                    this._archivePath, row.Name, prefix + newName),
                Path.GetDirectoryName(this._archivePath) ?? ".",
                null, null, CancellationToken.None);
            if (!operation.Ok)
            {
                this.SetStatus($"重命名失败（退出码 {operation.ExitCode}）。");
                return;
            }

            this._entries = EngineLauncher.ListArchiveEntries(engine, this._archivePath);
            this.RefreshRows();
            this.SetStatus($"已重命名为 {newName}。");
        }
        catch (Exception ex)
        {
            this.SetStatus($"重命名出错：{ex.Message}");
        }
    }

    private async void DeleteClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await this.RunDeleteAsync();
        }
        catch (Exception ex)
        {
            this.SetStatus($"删除出错：{ex.Message}");
        }
    }

    private async Task RunDeleteAsync()
    {
        if (this._lastArchivePath is null)
        {
            this.SetStatus("尚无压缩包。");
            return;
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.SetStatus("未找到引擎。");
            return;
        }

        var paths = this.FileList.SelectedItems
            .Cast<FrameworkElement>()
            .Select(item => item.Tag as EngineLauncher.EntryInfo)
            .Where(entry => entry is not null)
            .Select(entry => entry!.Name)
            .ToList();
        if (paths.Count == 0)
        {
            this.SetStatus("请先在列表中选中要删除的条目。");
            return;
        }

        var operation = await EngineOperations.RunAsync(
            engine,
            EngineOperations.BuildDeleteArgs(this._lastArchivePath, paths),
            Path.GetDirectoryName(this._lastArchivePath) ?? ".",
            null, null, CancellationToken.None);
        if (!operation.Ok)
        {
            this.SetStatus($"删除失败（退出码 {operation.ExitCode}）。");
            return;
        }

        this._entries = EngineLauncher.ListArchiveEntries(engine, this._lastArchivePath);
        this.RefreshRows();
        this.SetStatus($"已删除 {paths.Count} 项。");
    }


    private async Task RunCompressionCoreAsync(Dialogs.CompressRequest request)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.ReportFailure("未找到引擎，无法压缩。");
            return;
        }

        // 经典交互：一次压缩只显示一个进度窗口，结束后直接关闭，
        // 不再追加「信息」窗口（7-Zip 压缩完就是这么收尾的）。
        var progressWindow = new Dialogs.ProgressWindow(
            "正在压缩",
            $"{Path.GetFileName(request.ArchivePath)}（{request.Format}）");
        progressWindow.Activate();
        var args = EngineOperations.BuildCompressArgs(
            request.ArchivePath,
            request.Inputs,
            request.Format,
            request.Level,
            request.Password,
            request.EncryptNames,
            solid: true,
            method: string.IsNullOrWhiteSpace(request.Method) ? null : request.Method,
            dictionary: string.IsNullOrWhiteSpace(request.Dictionary) ? null : request.Dictionary,
            updateMode: string.IsNullOrWhiteSpace(request.UpdateMode) ? null : request.UpdateMode,
            volumeBytes: request.VolumeMb > 0 ? request.VolumeMb * 1024L * 1024L : 0,
            excludes: string.IsNullOrWhiteSpace(request.Exclude)
                ? null
                : request.Exclude.Split(';', StringSplitOptions.RemoveEmptyEntries));

        OperationResult operation;
        try
        {
            operation = await EngineOperations.RunAsync(
                engine,
                args,
                Path.GetDirectoryName(request.ArchivePath) ?? ".",
                progressWindow.SetProgress,
                null,
                progressWindow.Token,
                progressWindow.SetStatus);
        }
        finally
        {
            progressWindow.Close();
        }

        if (operation.Cancelled)
        {
            this.SetStatus("压缩已取消。");
            return;
        }

        if (!operation.Ok)
        {
            this.ReportFailure($"压缩失败（退出码 {operation.ExitCode}）。{operation.Output}");
            return;
        }

        this._lastArchivePath = request.ArchivePath;
        var size = File.Exists(request.ArchivePath)
            ? new FileInfo(request.ArchivePath).Length
            : 0;

        if (request.DeleteInputsAfter)
        {
            var failures = new List<string>();
            foreach (var input in request.Inputs)
            {
                try
                {
                    if (Directory.Exists(input))
                    {
                        Directory.Delete(input, recursive: true);
                    }
                    else if (File.Exists(input))
                    {
                        File.Delete(input);
                    }
                }
                catch (Exception deleteError)
                {
                    failures.Add($"{Path.GetFileName(input)}：{deleteError.Message}");
                }
            }

            this.SetStatus(failures.Count == 0
                ? $"移动完成：{request.ArchivePath}（原始条目已删除）"
                : $"压缩完成，但部分原始条目删除失败：{string.Join("；", failures)}");
            return;
        }

        this.SetStatus($"压缩完成：{request.ArchivePath}（{size} 字节）");
    }

    private void ExtractToClick(object sender, RoutedEventArgs e)
    {
        if (this._lastArchivePath is null)
        {
            this.SetStatus("尚无已打开的压缩包：先点「打开压缩包」执行一次冒烟。");
            return;
        }

        var dialog = new Dialogs.ExtractDialogWindow(this._lastArchivePath);
        dialog.ExtractRequested += request => this.DispatchOperation(
            () => this.RunExtractionAsync(request));
        dialog.Activate();
    }


    /// <summary>
    /// Extraction flow. Classic interaction: exactly one progress window for the
    /// whole run (also across the password retry and multi-archive selections),
    /// and nothing else afterwards - no result window.
    /// </summary>
    private async Task RunExtractionCoreAsync(
        Dialogs.ExtractRequest request,
        bool smartMode)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.ReportFailure("未找到引擎，无法解压。");
            return;
        }

        var archives = request.Archives;
        var progressWindow = new Dialogs.ProgressWindow(
            "正在解压",
            archives.Count == 1
                ? Path.GetFileName(archives[0])
                : $"{archives.Count} 个压缩包");
        progressWindow.Activate();

        var password = request.Password;
        var cancelled = false;
        string? failure = null;
        try
        {
            foreach (var archive in archives)
            {
                // 智能解压：每个压缩包解到以自己的名字命名的子目录。
                var outputDirectory = smartMode
                    ? Path.Combine(
                        request.OutputDirectory,
                        Path.GetFileNameWithoutExtension(archive))
                    : request.OutputDirectory;
                Directory.CreateDirectory(outputDirectory);
                progressWindow.BeginNextArchive(
                    $"{Path.GetFileName(archive)} → {outputDirectory}");

                var operation = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractArgs(
                        archive,
                        outputDirectory,
                        password,
                        request.OverwriteSwitch,
                        eliminateRoot: request.EliminateRoot,
                        intoSubfolder: request.IntoSubfolder,
                        mask: string.IsNullOrWhiteSpace(request.Mask) ? null : request.Mask),
                    outputDirectory,
                    progressWindow.SetProgress,
                    null,
                    progressWindow.Token,
                    progressWindow.SetStatus);

                // 需要密码时在同一个进度窗口内重试，不新开窗口。
                if (!operation.Ok
                    && !operation.Cancelled
                    && operation.NeedsPassword
                    && string.IsNullOrEmpty(password))
                {
                    progressWindow.SetStatus("需要密码");
                    var entered = await Dialogs.PasswordDialogWindow.PromptAsync();
                    if (string.IsNullOrEmpty(entered))
                    {
                        failure = "未提供密码，已取消解压。";
                        break;
                    }

                    // 记住密码：同一个包后面再解压/预览就不用再输
                    PasswordCache.Remember(archive, entered);

                    password = entered;
                    operation = await EngineOperations.RunAsync(
                        engine,
                        EngineOperations.BuildExtractArgs(
                            archive,
                            outputDirectory,
                            password,
                            request.OverwriteSwitch),
                        outputDirectory,
                        progressWindow.SetProgress,
                        null,
                        progressWindow.Token,
                        progressWindow.SetStatus);
                }

                if (operation.Cancelled)
                {
                    cancelled = true;
                    break;
                }

                if (!operation.Ok)
                {
                    failure = $"解压失败（退出码 {operation.ExitCode}）。{operation.Output}";
                    break;
                }
            }
        }
        finally
        {
            progressWindow.Close();
        }

        if (cancelled)
        {
            this.SetStatus("解压已取消。");
            return;
        }

        if (failure is not null)
        {
            this.ReportFailure(failure);
            return;
        }

        this.SetStatus($"解压完成：{request.OutputDirectory}");
    }

    private async void OpenArchiveClick(object sender, RoutedEventArgs e)
    {
        await this.RunSmokeAsync();
    }

    private async void DropZoneDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        await Task.CompletedTask;
    }

    private async void DropZoneDrop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var items = await e.DataView.GetStorageItemsAsync();
            if (items.Count > 0)
            {
                await this.RunSmokeAsync(items.Select(i => i.Path).ToArray());
            }
        }
    }

    private async void AddButtonClick(object sender, RoutedEventArgs e)
    {
        this.NewArchiveClick(sender, e);
    }

    /// <summary>Runs the smoke flow automatically after launch (--demo mode).</summary>
    public async void RunDemoOnLaunch()
    {
        await Task.Delay(800);
        await this.RunSmokeAsync();
    }

    private async Task RunSmokeAsync(string[]? inputs = null)
    {
        var progressWindow = new Dialogs.ProgressWindow(
            "正在压缩",
            inputs is { Length: > 0 } ? Path.GetFileName(inputs[0]) : "示例文件");
        progressWindow.Activate();

        var result = await EngineLauncher.CompressSmokeAsync(
            inputs,
            status => this.DispatcherQueue.TryEnqueue(() => this.SetStatus(status)),
            percent => progressWindow.SetProgress(percent),
            progressWindow.Token);

        progressWindow.Close();

        if (!result.Success)
        {
            this.ReportFailure(result.Summary);
            return;
        }

        this._lastArchivePath = result.ArchivePath;
        this.ShowList(result);
    }

    private void ShowList(EngineLauncher.SmokeResult result)
    {
        this._browseMode = false;
        this._archivePath = result.ArchivePath;
        // 解压到/信息/测试/重命名/删除等命令都读这个字段：
        // 从命令行 --open 打开时也必须同步，否则会提示"尚无已打开的压缩包"
        this._lastArchivePath = result.ArchivePath;
        this._entries = result.Entries;
        this._currentFolder = string.Empty;
        this._backStack.Clear();
        this.EmptyState.Visibility = Visibility.Collapsed;
        this.ArchiveList.Visibility = Visibility.Visible;
        this.RefreshRows();
        this.StartAutoRefresh();
    }

    /// <summary>Enters file-system browse mode starting at the drive roots.</summary>
    private void BrowseComputerClick(object sender, RoutedEventArgs e)
    {
        this._browseMode = true;
        this._fsFolder = string.Empty;
        this._backStack.Clear();
        this.EmptyState.Visibility = Visibility.Collapsed;
        this.ArchiveList.Visibility = Visibility.Visible;
        this.RefreshFsRows();
    }

    /// <summary>Rebuilds rows for the current file-system folder.</summary>
    private void RefreshFsRows()
    {
        this._visibleRows = FileSystemListing.Children(this._fsFolder).ToList();
        this.RenderRows();

        var location = this._fsFolder.Length == 0
            ? "此电脑"
            : this._fsFolder.Replace('/', '\\');
        this.AddressBox.Text = location;
        this.UpButton.IsEnabled = this._fsFolder.Length > 0;
        this.BackButton.IsEnabled = this._backStack.Count > 0;
        this.SetStatus($"共 {this._visibleRows.Count} 项 · 当前位置：{location}");
    }

    /// <summary>Rebuilds rows for the current folder and syncs chrome state.</summary>
    private void RefreshRows()
    {
        this._visibleRows = ArchiveNavigation.ChildrenOf(
            this._entries, this._currentFolder).ToList();
        this.RenderRows();

        var location = this._archivePath
            + (this._currentFolder.Length == 0
                ? string.Empty
                : "\\" + this._currentFolder.Replace('/', '\\'));
        this.AddressBox.Text = location;
        this.UpButton.IsEnabled = this._currentFolder.Length > 0;
        this.BackButton.IsEnabled = this._backStack.Count > 0;
        this.SetStatus($"共 {this._visibleRows.Count} 项 · 当前位置：{location}");
    }

    /// <summary>
    /// Sorts the current rows and pushes them into the list. Purely presentational:
    /// the row list order is the only thing that changes, indexes stay in sync.
    /// </summary>
    private void RenderRows()
    {
        this.SortRows();
        this.FileList.Items.Clear();
        foreach (var row in this._visibleRows)
        {
            this.FileList.Items.Add(this.BuildRow(row));
        }

        this.UpdateStatusRight();
    }

    /// <summary>Applies the sort column/direction chosen in the command bar.</summary>
    private void SortRows()
    {
        if (this._visibleRows.Count < 2)
        {
            return;
        }

        var direction = this._sortDescending ? -1 : 1;
        var comparer = Comparer<EngineLauncher.EntryInfo>.Create((left, right) =>
        {
            var result = this._sortColumn switch
            {
                1 => left.Size.CompareTo(right.Size),
                2 => left.PackedSize.CompareTo(right.PackedSize),
                3 => Ratio(left).CompareTo(Ratio(right)),
                4 => string.Compare(
                    left.Modified, right.Modified, StringComparison.OrdinalIgnoreCase),
                _ => string.Compare(
                    left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase),
            };

            // 同值时按名称收敛，避免顺序抖动
            if (result == 0 && this._sortColumn != 0)
            {
                result = string.Compare(
                    left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase);
            }

            return result * direction;
        });

        // 文件夹始终排在文件前面（与经典版一致）
        this._visibleRows = this._visibleRows
            .OrderBy(entry => entry.IsFolder ? 0 : 1)
            .ThenBy(entry => entry, comparer)
            .ToList();

        static double Ratio(EngineLauncher.EntryInfo entry) =>
            entry.Size == 0 ? 0 : entry.PackedSize * 100.0 / entry.Size;
    }

    private void SortItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out var column))
        {
            return;
        }

        if (column == this._sortColumn)
        {
            this._sortDescending = !this._sortDescending;
        }
        else
        {
            this._sortColumn = column;
            // 名称默认升序，其余列（大小/时间等）默认降序
            this._sortDescending = column != 0;
        }

        this.UpdateSortIndicator();
        this.RefreshCurrentView();
    }

    private void SortDirectionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag })
        {
            return;
        }

        this._sortDescending = tag == "desc";
        this.UpdateSortIndicator();
        this.RefreshCurrentView();
    }

    private void UpdateSortIndicator() =>
        this.SortDirectionIcon.Glyph = this._sortDescending ? "\uE70D" : "\uE70E";

    /// <summary>Switches between the detailed columns and the compact list.</summary>
    private void ViewModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag })
        {
            return;
        }

        this._compactView = tag == "compact";
        this.ApplyViewMode();
        this.RefreshCurrentView();
    }

    private void ApplyViewMode()
    {
        var details = !this._compactView;
        var visibility = details ? Visibility.Visible : Visibility.Collapsed;
        this.ColSizeHeader.Visibility = visibility;
        this.ColPackedHeader.Visibility = visibility;
        this.ColRatioHeader.Visibility = visibility;
        this.ColModifiedHeader.Visibility = visibility;
        this.ColAttrHeader.Visibility = visibility;
        this.ColMethodHeader.Visibility = visibility;
        this.ColCrcHeader.Visibility = visibility;

        this.ColSizeDef.Width = new GridLength(details ? 90 : 0);
        this.ColPackedDef.Width = new GridLength(details ? 90 : 0);
        this.ColRatioDef.Width = new GridLength(details ? 56 : 0);
        this.ColModifiedDef.Width = new GridLength(details ? 140 : 0);
        this.ColAttrDef.Width = new GridLength(details ? 40 : 0);
        this.ColMethodDef.Width = new GridLength(details ? 110 : 0);
        this.ColCrcDef.Width = new GridLength(details ? 90 : 0);
    }

    /// <summary>Re-renders whatever the list currently shows (archive or folder).</summary>
    private void RefreshCurrentView()
    {
        if (this.ArchiveList.Visibility != Visibility.Visible)
        {
            return;
        }

        if (this._browseMode)
        {
            this.RefreshFsRows();
        }
        else
        {
            this.RefreshRows();
        }
    }

    private void RefreshClick(object sender, RoutedEventArgs e)
    {
        if (this._browseMode || this.ArchiveList.Visibility == Visibility.Visible)
        {
            this.RefreshCurrentView();
            this.SetStatus("已刷新。");
        }
    }

    private void SelectAllClick(object sender, RoutedEventArgs e)
    {
        if (this.FileList.Items.Count > 0)
        {
            this.FileList.SelectAll();
        }
    }

    /// <summary>Reveals the current location in File Explorer (display only).</summary>
    private void RevealClick(object sender, RoutedEventArgs e)
    {
        var path = this._browseMode
            ? this._fsFolder.Replace('/', '\\')
            : this._archivePath;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                System.Diagnostics.Process.Start(
                    "explorer.exe", $"/select,\"{path}\"");
            }
            else if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
            }
        }
        catch (Exception ex)
        {
            this.SetStatus($"无法打开资源管理器：{ex.Message}");
        }
    }

    private void FileListSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        this.UpdateStatusRight();

    private void UpdateStatusRight()
    {
        var selected = this.FileList.SelectedItems.Count;
        this.StatusRight.Text = selected > 0
            ? $"已选 {selected} / {this._visibleRows.Count} 项"
            : $"{this._visibleRows.Count} 项";
    }

    private void BackButtonClick(object sender, RoutedEventArgs e)
    {
        if (this._backStack.Count == 0)
        {
            // 已在内层压缩包的根目录：退回外层压缩包
            if (!this._browseMode && this._archiveStack.Count > 0
                && this._currentFolder.Length == 0)
            {
                var outer = this._archiveStack.Pop();
                this._archivePath = outer.Path;
                this._entries = outer.Entries;
                this._currentFolder = outer.Folder;
                this.RefreshRows();
                this.SetStatus($"已返回外层压缩包：{outer.Path}");
                return;
            }

            return;
        }

        this._currentFolder = this._backStack.Pop();
        this.RefreshRows();
    }

    private void UpButtonClick(object sender, RoutedEventArgs e)
    {
        if (this._currentFolder.Length == 0)
        {
            return;
        }

        this._backStack.Push(this._currentFolder);
        this._currentFolder = ArchiveNavigation.Ascend(this._currentFolder)
            ?? string.Empty;
        this.RefreshRows();
    }

    private async void FileListDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        try
        {
            // 优先按双击到的行定位，避免依赖"先选中再双击"的顺序
            await this.HandleFileListDoubleTappedAsync(IndexFromSource(e.OriginalSource));
        }
        catch (Exception ex)
        {
            this.SetStatus($"操作失败：{ex.Message}");
        }
    }

    /// <summary>Maps a visual element inside a row back to its row index.</summary>
    private int IndexFromSource(object? source)
    {
        var element = source as DependencyObject;
        while (element is not null)
        {
            if (element is FrameworkElement { Tag: EngineLauncher.EntryInfo entry })
            {
                return this._visibleRows.IndexOf(entry);
            }

            element = VisualTreeHelper.GetParent(element);
        }

        return this.FileList.SelectedIndex;
    }

    private async Task HandleFileListDoubleTappedAsync(int index)
    {
        if (index < 0 || index >= this._visibleRows.Count)
        {
            return;
        }

        var row = this._visibleRows[index];

        if (this._browseMode)
        {
            if (row.IsFolder)
            {
                this._backStack.Push(this._fsFolder);
                this._fsFolder = ArchiveNavigation.Descend(
                    this._fsFolder, row.DisplayName);
                this.RefreshFsRows();
            }
            else
            {
                var diskPath = row.Name.Replace('/', '\\');
                this.SetStatus($"预览：{row.DisplayName}");
                new Dialogs.PreviewWindow(row.DisplayName, diskPath).Activate();
            }

            return;
        }

        if (row.IsFolder)
        {
            this._backStack.Push(this._currentFolder);
            this._currentFolder = ArchiveNavigation.Descend(
                this._currentFolder, row.DisplayName);
            this.RefreshRows();
            return;
        }

        // 阶段 4: 双击文件 → 提取到临时目录 → 文本预览
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.SetStatus("未找到引擎，无法预览。");
            return;
        }

        this.SetStatus($"正在提取 {row.DisplayName}…");
        var tempDir = Path.Combine(Path.GetTempPath(), "NanaZipShellPreview");
        Directory.CreateDirectory(tempDir);

        string? password = this._archivePath is null ? null : PasswordCache.TryGet(this._archivePath);
        // 会话内已记住密码就不再弹框
        if (row.IsEncrypted && password is null)
        {
            password = await Dialogs.PasswordDialogWindow.PromptAsync();
            if (string.IsNullOrEmpty(password))
            {
                this.SetStatus("未提供密码，已取消预览。");
                return;
            }

            PasswordCache.Remember(this._archivePath!, password);
        }

        var args = EngineOperations.BuildExtractFileArgs(
            this._archivePath, tempDir, row.Name, password);
        var operation = await EngineOperations.RunAsync(
            engine, args, tempDir, null, null, CancellationToken.None);
        if (!operation.Ok)
        {
            this.SetStatus(operation.NeedsPassword
                ? "密码不正确，预览失败。"
                : $"提取失败（退出码 {operation.ExitCode}）。");
            return;
        }

        var extracted = Path.Combine(tempDir, row.Name.Replace('/', '\\'));
        if (!File.Exists(extracted))
        {
            this.SetStatus("提取后未找到文件（可能为不支持的条目）。");
            return;
        }

        // 内部压缩包：按压缩包打开（继续浏览），而不是当二进制文件预览
        if (EngineLauncher.IsArchiveName(row.DisplayName))
        {
            this.SetStatus($"正在打开内层压缩包 {row.DisplayName}…");
            await this.OpenNestedArchiveAsync(extracted, row.DisplayName);
            return;
        }

        this.SetStatus($"预览：{row.DisplayName}");
        new Dialogs.PreviewWindow(row.DisplayName, extracted).Activate();
    }

    /// <summary>
    /// Opens an archive that lives inside the current one. The current archive is
    /// pushed onto the archive stack so "后退" returns to it.
    /// </summary>
    private async Task OpenNestedArchiveAsync(string path, string displayName)
    {
        this._archiveStack.Push((this._archivePath, this._entries, this._currentFolder));
        this._backStack.Clear();
        await this.OpenPathAsync(path);
        this.SetStatus($"内层压缩包：{displayName}（点“后退”返回上一层压缩包）");
    }

    /// <summary>
    /// Builds one grid row (name + size/packed/ratio/modified/attr columns)
    /// aligned with the header column widths.
    /// </summary>
    private FrameworkElement BuildRow(EngineLauncher.EntryInfo entry)
    {
        static TextBlock Cell(
            string text,
            double fontSize,
            bool rightAlign,
            Brush? foreground,
            double leftMargin = 0,
            double rightMargin = 0)
        {
            var textBlock = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                Margin = new Thickness(leftMargin, 0, rightMargin, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = rightAlign
                    ? HorizontalAlignment.Right
                    : HorizontalAlignment.Left,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (foreground is not null)
            {
                textBlock.Foreground = foreground;
            }

            return textBlock;
        }

        Brush? secondary = Application.Current.Resources.TryGetValue(
            "TextFillColorSecondaryBrush", out var secondaryValue)
            ? secondaryValue as Brush
            : null;
        var accentBrush = Application.Current.Resources.TryGetValue(
            "SystemAccentColor", out var accentValue)
            ? new SolidColorBrush((Color)accentValue)
            : null;

        var namePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var icon = new FontIcon
        {
            Glyph = entry.IsFolder ? "\uE8B7" : "\uE8E5",
            FontSize = 14,
        };
        if (entry.IsFolder && accentBrush is not null)
        {
            icon.Foreground = accentBrush;
        }
        else if (!entry.IsFolder && secondary is not null)
        {
            icon.Foreground = secondary;
        }

        namePanel.Children.Add(icon);
        namePanel.Children.Add(new TextBlock
        {
            Text = entry.DisplayName,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        var grid = new Grid { Height = 34 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // 精简视图下详细列宽归零，只留名称列
        var detailWidths = this._compactView
            ? new double[] { 0, 0, 0, 0, 0, 0, 0 }
            : new double[] { 90, 90, 56, 140, 40, 110, 90 };
        foreach (var width in detailWidths)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        }

        Grid.SetColumn(namePanel, 0);
        grid.Children.Add(namePanel);

        if (!this._compactView)
        {
            // 右侧留白，避免相邻两列在视觉上粘在一起
            var sizeCell = Cell(entry.SizeText, 13, true, secondary, rightMargin: 12);
            Grid.SetColumn(sizeCell, 1);
            grid.Children.Add(sizeCell);

            var packedCell = Cell(entry.PackedText, 13, true, secondary, rightMargin: 12);
            Grid.SetColumn(packedCell, 2);
            grid.Children.Add(packedCell);

            var ratioCell = Cell(entry.RatioText, 13, true, secondary, rightMargin: 12);
            Grid.SetColumn(ratioCell, 3);
            grid.Children.Add(ratioCell);

            var modifiedCell = Cell(entry.ModifiedText, 13, false, secondary, 12, 12);
            Grid.SetColumn(modifiedCell, 4);
            grid.Children.Add(modifiedCell);

            var attrCell = Cell(entry.Attributes, 12, false, secondary, 12);
            Grid.SetColumn(attrCell, 5);
            grid.Children.Add(attrCell);

            var methodCell = Cell(entry.MethodText, 12, false, secondary, 12);
            Grid.SetColumn(methodCell, 6);
            grid.Children.Add(methodCell);

            var crcCell = Cell(entry.CrcText, 12, false, secondary, 12);
            Grid.SetColumn(crcCell, 7);
            grid.Children.Add(crcCell);
        }

        grid.Padding = new Thickness(14, 0, 14, 0);

        Brush? divider = Application.Current.Resources.TryGetValue(
            "DividerStrokeColorDefaultBrush", out var dividerValue)
            ? dividerValue as Brush
            : null;
        var row = new Border
        {
            Child = grid,
            Tag = entry,
            // 透明背景让整行可命中：否则只有文字区域能点/双击
            Background = new SolidColorBrush(Colors.Transparent),
            BorderBrush = divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };

        // 行级无障碍名称，读屏与自动化测试都靠它识别行
        AutomationProperties.SetName(row, entry.DisplayName);
        return row;
    }

    private void SetStatus(string text)
    {
        this.StatusLeft.Text = text;
    }

    // ---------------- 列表右键菜单 ----------------

    /// <summary>右键点到的行变成选中项（已选中的多行保持不变）。</summary>
    private void FileListRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;
        while (element is not null && element is not FrameworkElement { Tag: EngineLauncher.EntryInfo })
        {
            element = VisualTreeHelper.GetParent(element);
        }

        if (element is FrameworkElement row && !this.FileList.SelectedItems.Contains(row))
        {
            this.FileList.SelectedItems.Clear();
            this.FileList.SelectedItems.Add(row);
        }
    }

    private List<EngineLauncher.EntryInfo> SelectedEntries() =>
        this.FileList.SelectedItems
            .OfType<FrameworkElement>()
            .Select(item => item.Tag as EngineLauncher.EntryInfo)
            .Where(entry => entry is not null)
            .Select(entry => entry!)
            .ToList();

    /// <summary>按当前模式与选中项启用/禁用菜单项。</summary>
    private void ListMenuOpening(object sender, object e)
    {
        var selection = this.SelectedEntries();
        var inArchive = !this._browseMode && this._archivePath is not null;
        var hasSelection = selection.Count > 0;

        this.MenuOpen.IsEnabled = hasSelection;
        this.MenuOpenOutside.IsEnabled = this._browseMode && hasSelection;
        this.MenuExtractHere.IsEnabled = inArchive;
        this.MenuExtractTo.IsEnabled = inArchive;
        this.MenuTest.IsEnabled = inArchive;
        this.MenuCopyPath.IsEnabled = hasSelection;
        this.MenuRename.IsEnabled = inArchive && selection.Count == 1;
        this.MenuDelete.IsEnabled = inArchive && hasSelection;
        this.MenuInfo.IsEnabled = inArchive;
        this.MenuHash.IsEnabled = inArchive && hasSelection;
        this.MenuView.IsEnabled = hasSelection;
        this.MenuEdit.IsEnabled = hasSelection;
        this.MenuOpenDefault.IsEnabled = hasSelection;
        this.MenuCopyTo.IsEnabled = inArchive && hasSelection;
        this.MenuMoveTo.IsEnabled = inArchive && hasSelection;
        this.MenuNewFolder.IsEnabled = inArchive || this._browseMode;
        this.MenuNewFile.IsEnabled = inArchive;
        this.MenuComment.IsEnabled = inArchive;
        this.MenuInvert.IsEnabled = this._visibleRows.Count > 0;
        this.MenuSelectByType.IsEnabled = this._visibleRows.Count > 0;
        this.MenuRoot.IsEnabled = inArchive
            ? this._currentFolder.Length > 0
            : this._fsFolder.Length > 0;
        this.MenuSplit.IsEnabled = hasSelection && !selection.All(entry => entry.IsFolder);
        this.MenuOpenWith.IsEnabled = hasSelection;
    }

    private async void MenuOpenClick(object sender, RoutedEventArgs e)
    {
        var row = this.SelectedEntries().FirstOrDefault();
        if (row is null)
        {
            return;
        }

        var index = this._visibleRows.FindIndex(candidate => ReferenceEquals(candidate, row));
        if (index < 0)
        {
            index = this._visibleRows.FindIndex(
                candidate => string.Equals(candidate.Name, row.Name, StringComparison.Ordinal));
        }

        await this.HandleFileListDoubleTappedAsync(index);
    }

    private void MenuOpenOutsideClick(object sender, RoutedEventArgs e)
    {
        var row = this.SelectedEntries().FirstOrDefault();
        if (row is null)
        {
            return;
        }

        var path = row.Name.Replace('/', '\\');
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "/select,\"" + path + "\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            this.SetStatus($"打开资源管理器失败：{ex.Message}");
        }
    }

    /// <summary>解压到当前位置：整包解到压缩包所在目录，选中单个目录时只解该目录。</summary>
    private void MenuExtractHereClick(object sender, RoutedEventArgs e)
    {
        if (this._archivePath is null)
        {
            return;
        }

        var target = Path.GetDirectoryName(this._archivePath);
        if (string.IsNullOrEmpty(target))
        {
            this.SetStatus("无法确定压缩包所在目录。");
            return;
        }

        var selection = this.SelectedEntries();
        if (selection.Count == 1 && selection[0].IsFolder)
        {
            this.RunExtractEntriesCoreAsync(
                new[] { selection[0].Name }, target);
            return;
        }

        this.DispatchOperation(() => this.RunExtractionAsync(new Dialogs.ExtractRequest(
            this._archivePath,
            target,
            null,
            "-aou")));
    }

    /// <summary>把选中的条目解到目录（右键“解压”用）。</summary>
    private async void RunExtractEntriesCoreAsync(IReadOnlyList<string> entries, string targetDirectory)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null || this._archivePath is null)
        {
            this.SetStatus("未找到引擎或尚未打开压缩包。");
            return;
        }

        Directory.CreateDirectory(targetDirectory);
        var progressWindow = new Dialogs.ProgressWindow("正在解压", entries.Count == 1
            ? entries[0]
            : $"{entries.Count} 个条目");
        progressWindow.Activate();
        try
        {
            foreach (var entry in entries)
            {
                var operation = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractFileArgs(this._archivePath, targetDirectory, entry, null),
                    targetDirectory,
                    progressWindow.SetProgress,
                    null,
                    progressWindow.Token,
                    progressWindow.SetStatus);
                if (operation.Cancelled)
                {
                    this.SetStatus("解压已取消。");
                    return;
                }

                if (!operation.Ok)
                {
                    this.ReportFailure($"解压失败（退出码 {operation.ExitCode}）。");
                    return;
                }
            }
        }
        finally
        {
            progressWindow.Close();
        }

        this.SetStatus($"已解压 {entries.Count} 个条目到 {targetDirectory}");
    }

    private void MenuExtractToClick(object sender, RoutedEventArgs e) =>
        this.ExtractToClick(sender, e);

    private void MenuTestClick(object sender, RoutedEventArgs e) =>
        this.TestClick(sender, e);

    private void MenuRenameClick(object sender, RoutedEventArgs e) =>
        this.RenameClick(sender, e);

    private void MenuDeleteClick(object sender, RoutedEventArgs e) =>
        this.DeleteClick(sender, e);

    private void MenuInfoClick(object sender, RoutedEventArgs e) =>
        this.InfoClick(sender, e);

    private void MenuHashClick(object sender, RoutedEventArgs e) =>
        this.HashClick(sender, e);

    /// <summary>复制选中条目的完整路径（压缩包内路径或磁盘路径）。</summary>
    private void MenuCopyPathClick(object sender, RoutedEventArgs e)
    {
        var selection = this.SelectedEntries();
        if (selection.Count == 0)
        {
            return;
        }

        var lines = this._browseMode
            ? selection.Select(entry => entry.Name.Replace('/', '\\'))
            : selection.Select(entry => this._archivePath + "\\"
                + entry.Name.Replace('/', '\\'));
        var text = string.Join(Environment.NewLine, lines);

        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        this.SetStatus($"已复制 {selection.Count} 条路径");
    }

    // ---------------- 外部程序打开（查看 / 编辑 / 系统默认） ----------------

    /// <summary>把选中的单个条目提取到临时目录，返回磁盘路径。</summary>
    private async Task<string?> ExtractSingleToTempAsync(EngineLauncher.EntryInfo row)
    {
        if (this._browseMode)
        {
            return row.Name.Replace('/', '\\');
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null || this._archivePath is null)
        {
            return null;
        }

        this.SetStatus($"正在提取 {row.DisplayName}…");
        var tempDir = Path.Combine(Path.GetTempPath(), "NanaZipShellPreview");
        Directory.CreateDirectory(tempDir);

        var password = row.IsEncrypted ? PasswordCache.TryGet(this._archivePath) : null;
        if (row.IsEncrypted && password is null)
        {
            password = await Dialogs.PasswordDialogWindow.PromptAsync();
            if (string.IsNullOrEmpty(password))
            {
                return null;
            }

            PasswordCache.Remember(this._archivePath, password);
        }

        var operation = await EngineOperations.RunAsync(
            engine,
            EngineOperations.BuildExtractFileArgs(this._archivePath, tempDir, row.Name, password),
            tempDir,
            null,
            null,
            CancellationToken.None);
        if (!operation.Ok)
        {
            this.SetStatus(operation.NeedsPassword ? "密码不正确。" : $"提取失败（退出码 {operation.ExitCode}）。");
            return null;
        }

        var extracted = Path.Combine(tempDir, row.Name.Replace('/', '\\'));
        return File.Exists(extracted) ? extracted : null;
    }

    /// <summary>用指定方式打开选中条目（F3 查看 / F4 编辑 / 系统默认）。</summary>
    private async Task OpenSelectedWithAsync(ExternalOpenMode mode)
    {
        var row = this.SelectedEntries().FirstOrDefault();
        if (row is null)
        {
            this.SetStatus("请先选中一个条目。");
            return;
        }

        if (row.IsFolder)
        {
            this.SetStatus("目录无法用外部程序打开。");
            return;
        }

        var path = await this.ExtractSingleToTempAsync(row);
        if (path is null)
        {
            return;
        }

        var settings = ClassicSettings.Load();
        if (ExternalTools.NeedsConfiguration(settings, mode))
        {
            this.SetStatus(mode switch
            {
                ExternalOpenMode.Viewer => "未配置查看器：设置 → 系统集成 → 外部工具 → 查看器。",
                ExternalOpenMode.Editor => "未配置编辑器：设置 → 系统集成 → 外部工具 → 编辑器。",
                _ => "未配置比较工具。",
            });
            return;
        }

        if (!ExternalTools.Launch(mode, path))
        {
            this.SetStatus("启动外部程序失败。");
            return;
        }

        this.SetStatus($"已用{mode switch
        {
            ExternalOpenMode.Viewer => "查看器",
            ExternalOpenMode.Editor => "编辑器",
            ExternalOpenMode.Diff => "比较工具",
            _ => "系统默认程序",
        }}打开 {row.DisplayName}");
    }

    private async void MenuViewClick(object sender, RoutedEventArgs e) =>
        await this.OpenSelectedWithAsync(ExternalOpenMode.Viewer);

    private async void MenuEditClick(object sender, RoutedEventArgs e) =>
        await this.OpenSelectedWithAsync(ExternalOpenMode.Editor);

    private async void MenuOpenDefaultClick(object sender, RoutedEventArgs e) =>
        await this.OpenSelectedWithAsync(ExternalOpenMode.SystemDefault);

    // ---------------- 复制到 / 移动到 ----------------

    /// <summary>压缩包内条目「复制/移动」= 解压到目标目录（移动时再从包里删除）。</summary>
    private async Task CopyOrMoveSelectedAsync(bool move)
    {
        var selection = this.SelectedEntries();
        if (selection.Count == 0 || this._archivePath is null)
        {
            this.SetStatus("请先选中要" + (move ? "移动" : "复制") + "的条目。");
            return;
        }

        var target = await Dialogs.FolderPicker.PickAsync("选择目标文件夹");
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            return;
        }

        var progress = new Dialogs.ProgressWindow(move ? "正在移动" : "正在复制",
            selection.Count == 1 ? selection[0].DisplayName : $"{selection.Count} 个条目");
        progress.Activate();
        try
        {
            var password = PasswordCache.TryGet(this._archivePath);
            foreach (var entry in selection)
            {
                var extract = await EngineOperations.RunAsync(
                    engine,
                    EngineOperations.BuildExtractFileArgs(this._archivePath, target, entry.Name, password),
                    target,
                    progress.SetProgress,
                    null,
                    progress.Token,
                    progress.SetStatus);
                if (!extract.Ok)
                {
                    this.ReportFailure($"{(move ? "移动" : "复制")}失败（退出码 {extract.ExitCode}）。");
                    return;
                }
            }

            if (move)
            {
                var deleteArgs = EngineOperations.BuildDeleteArgs(
                    this._archivePath, selection.Select(entry => entry.Name).ToList());
                var delete = await EngineOperations.RunAsync(
                    engine, deleteArgs, Path.GetDirectoryName(this._archivePath) ?? ".",
                    progress.SetProgress, null, progress.Token, progress.SetStatus);
                if (!delete.Ok)
                {
                    this.ReportFailure($"条目已解出，但从压缩包删除失败（退出码 {delete.ExitCode}）。");
                    return;
                }

                this._entries = EngineLauncher.ListArchiveEntries(engine, this._archivePath);
                this.RefreshRows();
            }
        }
        finally
        {
            progress.Close();
        }

        this.SetStatus($"已{(move ? "移动" : "复制")} {selection.Count} 个条目到 {target}");
    }

    private async void MenuCopyToClick(object sender, RoutedEventArgs e) =>
        await this.CopyOrMoveSelectedAsync(move: false);

    private async void MenuMoveToClick(object sender, RoutedEventArgs e) =>
        await this.CopyOrMoveSelectedAsync(move: true);

    // ---------------- 新建 / 注释 ----------------

    /// <summary>在压缩包内新建空文件夹或空文件。</summary>
    private async Task CreateEntryAsync(bool folder)
    {
        if (this._archivePath is null)
        {
            this.SetStatus("请先打开一个压缩包。");
            return;
        }

        var name = await Dialogs.TextPromptWindow.PromptAsync(
            folder ? "新建文件夹" : "新建文件",
            folder ? "文件夹名" : "文件名",
            folder ? "新建文件夹" : "新建文件.txt");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            return;
        }

        var staging = Path.Combine(Path.GetTempPath(), "NanaZipShellNew");
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        var leaf = Path.Combine(staging, name);
        if (folder)
        {
            Directory.CreateDirectory(leaf);
        }
        else
        {
            File.WriteAllBytes(leaf, Array.Empty<byte>());
        }

        var entryName = this._currentFolder.Length == 0
            ? name
            : this._currentFolder.Replace('/', '\\') + "\\" + name;
        var operation = await EngineOperations.RunAsync(
            engine,
            EngineOperations.BuildCreateEntryArgs(this._archivePath, staging, entryName),
            staging,
            null,
            null,
            CancellationToken.None);
        if (!operation.Ok)
        {
            this.ReportFailure($"新建失败（退出码 {operation.ExitCode}）。");
            return;
        }

        this._entries = EngineLauncher.ListArchiveEntries(engine, this._archivePath);
        this.RefreshRows();
        this.SetStatus($"已新建{(folder ? "文件夹" : "文件")} {name}");
    }

    private async void MenuNewFolderClick(object sender, RoutedEventArgs e) =>
        await this.CreateEntryAsync(folder: true);

    private async void MenuNewFileClick(object sender, RoutedEventArgs e) =>
        await this.CreateEntryAsync(folder: false);

    /// <summary>编辑压缩包注释（-z 需要注释文件）。</summary>
    private async void MenuCommentClick(object sender, RoutedEventArgs e)
    {
        if (this._archivePath is null)
        {
            return;
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            return;
        }

        var summary = EngineLauncher.ReadArchiveSummary(engine, this._archivePath);
        var comment = await Dialogs.TextPromptWindow.PromptAsync(
            "压缩包注释",
            "注释",
            summary?.Comment ?? string.Empty,
            multiline: true);
        if (comment is null)
        {
            return;
        }

        var commentFile = Path.Combine(Path.GetTempPath(), "NanaZipShellComment.txt");
        File.WriteAllText(commentFile, comment);
        var operation = await EngineOperations.RunAsync(
            engine,
            EngineOperations.BuildCommentArgs(this._archivePath, commentFile),
            Path.GetDirectoryName(this._archivePath) ?? ".",
            null,
            null,
            CancellationToken.None);
        this.SetStatus(operation.Ok ? "注释已保存。" : $"保存注释失败（退出码 {operation.ExitCode}）。");
    }

    // ---------------- 选择 / 导航 ----------------

    private void MenuInvertClick(object sender, RoutedEventArgs e) => this.InvertSelection();

    private void InvertSelection()
    {
        var selected = new HashSet<string>(
            this.SelectedEntries().Select(entry => entry.Name), StringComparer.Ordinal);
        this.FileList.SelectedItems.Clear();
        foreach (var row in this._visibleRows.Where(entry => !selected.Contains(entry.Name)))
        {
            var item = this.FileList.Items
                .OfType<FrameworkElement>()
                .FirstOrDefault(element => ReferenceEquals(element.Tag, row));
            if (item is not null)
            {
                this.FileList.SelectedItems.Add(item);
            }
        }

        this.SetStatus($"已反选，当前选中 {this.FileList.SelectedItems.Count} 项");
    }

    private async void MenuSelectByTypeClick(object sender, RoutedEventArgs e)
    {
        var extensions = ArchiveNavigation.DistinctExtensions(this._visibleRows);
        if (extensions.Count == 0)
        {
            this.SetStatus("当前列表没有可选的类型。");
            return;
        }

        var choice = await Dialogs.ChoiceWindow.PickAsync("按类型选择", extensions);
        if (string.IsNullOrEmpty(choice))
        {
            return;
        }

        var matches = ArchiveNavigation.ByExtension(this._visibleRows, choice);
        this.FileList.SelectedItems.Clear();
        foreach (var row in matches)
        {
            var item = this.FileList.Items
                .OfType<FrameworkElement>()
                .FirstOrDefault(element => ReferenceEquals(element.Tag, row));
            if (item is not null)
            {
                this.FileList.SelectedItems.Add(item);
            }
        }

        this.SetStatus($"已选中 {matches.Count} 个 {choice} 文件");
    }

    private void MenuRootClick(object sender, RoutedEventArgs e)
    {
        if (this._browseMode)
        {
            this._fsFolder = string.Empty;
            this.RefreshFsRows();
        }
        else
        {
            this._currentFolder = ArchiveNavigation.Root;
            this.RefreshRows();
        }
    }

    // ---------------- 基准测试 / 合并分卷 / 自动刷新 ----------------

    /// <summary>跑一次引擎基准测试（b 命令），结果在进度窗口里显示。</summary>
    private async void BenchmarkClick(object sender, RoutedEventArgs e)
    {
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            this.SetStatus("未找到引擎，无法跑基准测试。");
            return;
        }

        var progress = new Dialogs.ProgressWindow("基准测试", "引擎性能基准（约 10 秒）");
        progress.Activate();
        try
        {
            var operation = await EngineOperations.RunAsync(
                engine,
                EngineOperations.BuildBenchmarkArgs(1, "16"),
                Path.GetTempPath(),
                progress.SetProgress,
                null,
                progress.Token,
                progress.SetStatus);
            this.SetStatus(operation.Ok ? "基准测试完成。" : $"基准测试失败（退出码 {operation.ExitCode}）。");
        }
        finally
        {
            progress.Close();
        }
    }

    /// <summary>把选中的 .001/.002… 分卷合并成一个文件。</summary>
    private async void CombineClick(object sender, RoutedEventArgs e)
    {
        var selection = this.SelectedEntries();
        var parts = selection.Select(entry => entry.Name.Replace('/', '\\')).ToList();
        if (parts.Count == 0 && this._browseMode)
        {
            parts = FileSplitter.FindParts(Path.Combine(this._fsFolder.Replace('/', '\\'), "x.001")).ToList();
        }

        if (parts.Count == 0)
        {
            this.SetStatus("请在文件系统模式下选中分卷（.001 起）。");
            return;
        }

        var ordered = FileSplitter.OrderParts(parts);
        var output = ordered[0];
        var dot = output.LastIndexOf('.');
        if (dot > 0)
        {
            output = output[..dot];
        }

        try
        {
            var (path, total) = FileSplitter.Combine(ordered, output);
            this.SetStatus($"已合并 {ordered.Count} 个分卷 → {Path.GetFileName(path)}（{total} 字节）");
            if (this._browseMode)
            {
                this.RefreshFsRows();
            }
        }
        catch (Exception ex)
        {
            this.SetStatus("合并失败：" + ex.Message);
        }
    }

    /// <summary>压缩包自动刷新：监视文件修改时间，变化后重新列目录。</summary>
    private void StartAutoRefresh()
    {
        this._autoRefreshTimer ??= this.DispatcherQueue.CreateTimer();
        this._autoRefreshTimer.Interval = TimeSpan.FromSeconds(2);
        this._autoRefreshTimer.Tick += (_, _) => this.CheckArchiveChanged();
        this._autoRefreshTimer.Start();
        this._autoRefreshPath = this._archivePath;
        this._autoRefreshStamp = this.ArchiveStamp();
    }

    private DateTime ArchiveStamp()
    {
        try
        {
            return this._archivePath is { } path && File.Exists(path)
                ? File.GetLastWriteTimeUtc(path)
                : DateTime.MinValue;
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    private async void CheckArchiveChanged()
    {
        if (this._browseMode || this._archivePath is null || this._busy)
        {
            return;
        }

        var stamp = this.ArchiveStamp();
        if (stamp == this._autoRefreshStamp || stamp == DateTime.MinValue)
        {
            return;
        }

        this._autoRefreshStamp = stamp;
        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            return;
        }

        this._busy = true;
        try
        {
            var entries = EngineLauncher.ListArchiveEntries(engine, this._archivePath);
            this._entries = entries;
            this.RefreshRows();
            this.SetStatus($"压缩包已在磁盘上变化，列表已刷新（{entries.Count} 项）。");
        }
        finally
        {
            this._busy = false;
        }
    }

    // ---------------- 键盘快捷键 ----------------

    private void AccelOpen(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        var row = this.SelectedEntries().FirstOrDefault();
        if (row is null)
        {
            return;
        }

        var index = this._visibleRows.FindIndex(candidate => ReferenceEquals(candidate, row));
        _ = this.HandleFileListDoubleTappedAsync(index);
    }

    private void AccelRename(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.RenameClick(this, new RoutedEventArgs());
    }

    private async void AccelView(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await this.OpenSelectedWithAsync(ExternalOpenMode.Viewer);
    }

    private async void AccelEdit(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await this.OpenSelectedWithAsync(ExternalOpenMode.Editor);
    }

    private async void AccelCopyTo(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await this.CopyOrMoveSelectedAsync(move: false);
    }

    private async void AccelMoveTo(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await this.CopyOrMoveSelectedAsync(move: true);
    }

    private async void AccelNewFolder(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (this._browseMode)
        {
            // 文件系统模式：在磁盘上真的建一个文件夹
            var target = this._fsFolder.Replace('/', '\\');
            var name = await Dialogs.TextPromptWindow.PromptAsync("新建文件夹", "文件夹名", "新建文件夹");
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.Combine(target, name));
                this.RefreshFsRows();
                this.SetStatus($"已新建文件夹 {name}");
            }
            catch (Exception ex)
            {
                this.SetStatus("新建失败：" + ex.Message);
            }

            return;
        }

        await this.CreateEntryAsync(folder: true);
    }

    private void AccelDelete(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.DeleteClick(this, new RoutedEventArgs());
    }

    private void AccelSelectAll(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.SelectAllClick(this, new RoutedEventArgs());
    }

    private void AccelInvert(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.InvertSelection();
    }

    private void AccelRefresh(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.RefreshClick(this, new RoutedEventArgs());
    }

    private void AccelUp(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.UpButtonClick(this, new RoutedEventArgs());
    }

    private void AccelHash(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.HashClick(this, new RoutedEventArgs());
    }

    private void AccelInfo(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        this.InfoClick(this, new RoutedEventArgs());
    }

    /// <summary>拆分磁盘上的文件（压缩包内条目先解出来再拆）。</summary>
    private async void MenuSplitClick(object sender, RoutedEventArgs e)
    {
        var row = this.SelectedEntries().FirstOrDefault();
        if (row is null || row.IsFolder)
        {
            this.SetStatus("请先选中要拆分的文件。");
            return;
        }

        var path = await this.ExtractSingleToTempAsync(row);
        if (path is null)
        {
            return;
        }

        var sizeText = await Dialogs.TextPromptWindow.PromptAsync(
            "拆分文件", "每个分卷大小（MB）", FileSplitter.DefaultPartSizeMb.ToString());
        if (!int.TryParse(sizeText, out var megabytes) || megabytes <= 0)
        {
            return;
        }

        try
        {
            var parts = FileSplitter.Split(path, megabytes * 1024L * 1024L);
            this.SetStatus($"已拆分为 {parts.Count} 个分卷：{Path.GetFileName(parts[0])} → {Path.GetFileName(parts[^1])}");
        }
        catch (Exception ex)
        {
            this.SetStatus("拆分失败：" + ex.Message);
        }
    }

    // ---------------- 拖放 ----------------

    private void FileListDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = this._archivePath is not null
            ? Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy
            : Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
        e.DragUIOverride.Caption = "添加到压缩包";
    }

    private void FileListDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        // 拖出：先给出压缩包内路径文本（真正落盘需要先解压，属于后续增强）
        var names = e.Items
            .OfType<FrameworkElement>()
            .Select(item => (item.Tag as EngineLauncher.EntryInfo)?.Name)
            .Where(name => name is not null)
            .ToList();
        e.Data.SetText(string.Join(Environment.NewLine,
            names.Select(name => this._browseMode
                ? name!.Replace('/', '\\')
                : this._archivePath + "\\" + name!.Replace('/', '\\'))));
    }

    private async void FileListDrop(object sender, DragEventArgs e)
    {
        if (this._archivePath is null)
        {
            this.SetStatus("请先打开一个压缩包，再把文件拖进来。");
            return;
        }

        if (!e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.Select(item => item.Path).Where(path => !string.IsNullOrEmpty(path)).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        var engine = EngineLauncher.FindEngine();
        if (engine is null)
        {
            return;
        }

        var progress = new Dialogs.ProgressWindow("正在添加", $"{paths.Count} 个项目");
        progress.Activate();
        try
        {
            var operation = await EngineOperations.RunAsync(
                engine,
                EngineOperations.BuildCompressArgs(this._archivePath, paths, "7z", 5),
                Path.GetDirectoryName(this._archivePath) ?? ".",
                progress.SetProgress,
                null,
                progress.Token,
                progress.SetStatus);
            if (!operation.Ok)
            {
                this.ReportFailure($"添加失败（退出码 {operation.ExitCode}）。");
                return;
            }
        }
        finally
        {
            progress.Close();
        }

        this._entries = EngineLauncher.ListArchiveEntries(engine, this._archivePath);
        this.RefreshRows();
        this.SetStatus($"已添加 {paths.Count} 个项目到压缩包。");
    }
}
