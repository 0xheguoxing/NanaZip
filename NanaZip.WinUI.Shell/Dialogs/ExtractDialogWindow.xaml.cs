using Microsoft.UI.Xaml;
using NanaZip.WinUI.Shell.Interop;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>Parameters collected by the extract dialog.</summary>
public sealed record ExtractRequest(
    string ArchivePath,
    string OutputDirectory,
    string? Password,
    string OverwriteSwitch,
    IReadOnlyList<string>? ArchivePaths = null)
{
    /// <summary>All archives to extract (a multi-selection extracts in one run).</summary>
    public IReadOnlyList<string> Archives =>
        this.ArchivePaths is { Count: > 0 }
            ? this.ArchivePaths
            : new[] { this.ArchivePath };

    /// <summary>消除多余的根目录（经典版的 -spe）。</summary>
    public bool EliminateRoot { get; init; }

    /// <summary>解到以压缩包名命名的子目录（-ad）。</summary>
    public bool IntoSubfolder { get; init; }

    /// <summary>只解匹配这些掩码的条目（分号分隔）。</summary>
    public string Mask { get; init; } = string.Empty;
}

/// <summary>
/// Extract dialog (classic "Extract files..." entry): collects target/overwrite/
/// password and hands the request back to the caller via ExtractRequested.
/// </summary>
public sealed partial class ExtractDialogWindow : Window
{
    private static readonly string[] OverwriteSwitches = { "-y", "-aos", "-aou" };

    /// <summary>Raised once when the user confirms the dialog.</summary>
    public event Action<ExtractRequest>? ExtractRequested;

    private readonly IReadOnlyList<string> _archives;

    public ExtractDialogWindow(string archivePath, string? outputDirectory = null)
        : this(new[] { archivePath }, outputDirectory)
    {
    }

    public ExtractDialogWindow(
        IReadOnlyList<string> archives,
        string? outputDirectory = null)
    {
        this.InitializeComponent();
        this.Title = "解压 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 520, Height = 460 });
        }

        this._archives = archives;
        var first = archives.Count > 0 ? archives[0] : string.Empty;
        this.ArchiveBox.Text = archives.Count > 1
            ? $"{first} 等 {archives.Count} 个压缩包"
            : first;

        var anchorDirectory = Path.GetDirectoryName(first);
        this.OutputDirBox.Text = outputDirectory
            ?? Path.Combine(
                string.IsNullOrEmpty(anchorDirectory) ? "." : anchorDirectory,
                Path.GetFileNameWithoutExtension(first));

        App.TrackCommandWindow(this);
    }

    private void ExtractClick(object sender, RoutedEventArgs e)
    {
        var outputDirectory = this.OutputDirBox.Text.Trim();
        if (outputDirectory.Length == 0)
        {
            this.OutputDirBox.Header = "解压到（不能为空）";
            return;
        }

        var password = this.PasswordInput.Password;
        var first = this._archives.Count > 0 ? this._archives[0] : string.Empty;
        if (!string.IsNullOrEmpty(password))
        {
            // 经典行为：密码记在会话里，后续解压/预览不再重复输入
            PasswordCache.Remember(first, password);
        }

        this.ExtractRequested?.Invoke(new ExtractRequest(
            first,
            outputDirectory,
            string.IsNullOrEmpty(password) ? null : password,
            OverwriteSwitches[this.OverwriteCombo.SelectedIndex],
            this._archives)
        {
            EliminateRoot = this.EliminateRootCheck.IsChecked == true,
            IntoSubfolder = this.SubfolderCheck.IsChecked == true,
            Mask = this.MaskBox.Text.Trim(),
        });
        this.Close();
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
