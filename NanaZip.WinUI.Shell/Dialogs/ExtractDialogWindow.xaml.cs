using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>Parameters collected by the extract dialog.</summary>
public sealed record ExtractRequest(
    string ArchivePath,
    string OutputDirectory,
    string? Password,
    string OverwriteSwitch);

/// <summary>
/// Extract dialog (phase 2 rewrite): collects target/overwrite/password and
/// hands the request back to the caller via ExtractRequested.
/// </summary>
public sealed partial class ExtractDialogWindow : Window
{
    private static readonly string[] OverwriteSwitches = { "-y", "-aos", "-aou" };

    /// <summary>Raised once when the user confirms the dialog.</summary>
    public event Action<ExtractRequest>? ExtractRequested;

    public ExtractDialogWindow(string archivePath, string? outputDirectory = null)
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

        this._archivePath = archivePath;
        this.ArchiveBox.Text = archivePath;
        this.OutputDirBox.Text = outputDirectory
            ?? Path.Combine(
                Path.GetDirectoryName(archivePath) ?? ".",
                Path.GetFileNameWithoutExtension(archivePath));
    }

    private readonly string _archivePath;

    private void ExtractClick(object sender, RoutedEventArgs e)
    {
        var outputDirectory = this.OutputDirBox.Text.Trim();
        if (outputDirectory.Length == 0)
        {
            this.OutputDirBox.Header = "解压到（不能为空）";
            return;
        }

        var password = this.PasswordInput.Password;
        this.ExtractRequested?.Invoke(new ExtractRequest(
            this._archivePath,
            outputDirectory,
            string.IsNullOrEmpty(password) ? null : password,
            OverwriteSwitches[this.OverwriteCombo.SelectedIndex]));
        this.Close();
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
