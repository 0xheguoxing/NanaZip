using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.IO;
using System.Text;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Entry preview window (phase 4): renders images directly, decodes text
/// content, and falls back to a hex view for binary files.
/// </summary>
public sealed partial class PreviewWindow : Window
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico",
    };

    public PreviewWindow(string entryName, string filePath)
    {
        this.InitializeComponent();
        this.Title = $"预览 - {entryName} - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 760, Height = 560 });
        }

        App.TrackCommandWindow(this);

        this.TitleText.Text = entryName;
        var extension = Path.GetExtension(filePath);
        if (ImageExtensions.Contains(extension))
        {
            this.ImageView.Source = new BitmapImage(new Uri(filePath));
            this.ImageView.Visibility = Visibility.Visible;
            this.TextBox.Visibility = Visibility.Collapsed;
            return;
        }

        var bytes = File.ReadAllBytes(filePath);
        var previewLength = Math.Min(bytes.Length, 64 * 1024);
        var preview = new byte[previewLength];
        Array.Copy(bytes, preview, previewLength);

        if (LooksLikeText(preview))
        {
            this.TextBox.Text = Encoding.UTF8.GetString(preview).TrimEnd()
                + (bytes.Length > previewLength ? "\r\n…（已截断）" : string.Empty);
        }
        else
        {
            this.TextBox.Visibility = Visibility.Collapsed;
            this.HexBox.Visibility = Visibility.Visible;
            this.HexBox.Text = BuildHexDump(preview, bytes.Length);
        }
    }

    /// <summary>
    /// Plain-text result window (classic hash/checksum output, error details).
    /// The input is already rendered text, not a file path.
    /// </summary>
    private PreviewWindow(string title, string text, bool textContent)
    {
        this.InitializeComponent();
        this.Title = $"{title} - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 760, Height = 520 });
        }

        App.TrackCommandWindow(this);

        this.TitleText.Text = title;
        this.ImageView.Visibility = Visibility.Collapsed;
        this.HexBox.Visibility = Visibility.Collapsed;
        this.TextBox.Visibility = Visibility.Visible;
        this.TextBox.Text = textContent ? text : string.Empty;
    }

    /// <summary>Creates a window that displays the given text as-is.</summary>
    public static PreviewWindow FromText(string title, string text) =>
        new(title, text, true);

    /// <summary>Heuristic: no NUL bytes within the sampled range means text.</summary>
    private static bool LooksLikeText(byte[] bytes)
    {
        foreach (var value in bytes)
        {
            if (value == 0)
            {
                return false;
            }
        }

        return true;
    }

    private static string BuildHexDump(byte[] bytes, int totalLength)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"文件大小 {totalLength} 字节，二进制内容，前 {bytes.Length} 字节十六进制视图：");
        for (var offset = 0; offset < bytes.Length; offset += 16)
        {
            builder.Append($"{offset:X8}  ");
            var ascii = string.Empty;
            for (var i = 0; i < 16; ++i)
            {
                if (offset + i < bytes.Length)
                {
                    var value = bytes[offset + i];
                    builder.Append($"{value:X2} ");
                    ascii += value is >= 0x20 and < 0x7F ? (char)value : '.';
                }
                else
                {
                    builder.Append("   ");
                }

                if (i == 7)
                {
                    builder.Append(' ');
                }
            }

            builder.Append(' ');
            builder.AppendLine(ascii);
        }

        return builder.ToString();
    }
}
