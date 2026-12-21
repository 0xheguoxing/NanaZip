using Microsoft.UI.Xaml;
using NanaZip.WinUI.Shell.Interop;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Archive information window shown after a successful operation.
/// </summary>
public sealed partial class InfoWindow : Window
{
    private readonly string _archivePath;

    public InfoWindow(string archivePath, long sizeBytes, int entryCount)
        : this(archivePath, sizeBytes, entryCount, null)
    {
    }

    public InfoWindow(
        string archivePath,
        long sizeBytes,
        int entryCount,
        EngineLauncher.ArchiveSummary? summary)
    {
        this.InitializeComponent();
        this._archivePath = archivePath;
        this.Title = "信息 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 520, Height = 320 });
            App.TrackCommandWindow(this);
        }

        this.PathText.Text = archivePath;
        this.FormatText.Text = summary is { Type.Length: > 0 }
            ? summary.Type + (string.IsNullOrEmpty(summary.Method) ? string.Empty : $"（{summary.Method}）")
            : DescribeFormat(archivePath);
        this.SizeText.Text = $"{sizeBytes} 字节";
        this.EntriesText.Text = $"{entryCount} 项";

        if (this.MethodText is not null)
        {
            this.MethodText.Text = summary is { Method.Length: > 0 } ? summary.Method : "—";
        }

        if (this.SolidText is not null)
        {
            this.SolidText.Text = summary?.SolidText ?? "—";
        }

        if (this.EncryptedText is not null)
        {
            this.EncryptedText.Text = summary?.EncryptedText ?? "—";
        }
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(this._archivePath);
        Clipboard.SetContent(package);
    }

    /// <summary>把扩展名翻译成人们认识的格式名（之前这里写死成 "7z (LZMA2)"）。</summary>
    private static string DescribeFormat(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".7z" => "7z",
            ".zip" => "ZIP",
            ".rar" => "RAR",
            ".tar" => "TAR",
            ".gz" or ".tgz" => "GZip",
            ".xz" or ".txz" => "XZ",
            ".bz2" or ".tbz2" => "BZip2",
            ".zst" or ".tzst" => "Zstandard",
            ".lzma" => "LZMA",
            ".cab" => "CAB",
            ".iso" => "ISO",
            ".wim" or ".swm" => "WIM",
            ".esd" => "ESD",
            ".msix" or ".appx" => "MSIX",
            ".apk" => "APK",
            ".jar" => "JAR",
            ".nupkg" => "NuGet",
            "" => "未知",
            _ => extension.TrimStart('.').ToUpperInvariant(),
        };
    }

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
