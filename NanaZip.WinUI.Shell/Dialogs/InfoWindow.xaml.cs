using Microsoft.UI.Xaml;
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
        this.SizeText.Text = $"{sizeBytes} 字节";
        this.EntriesText.Text = $"{entryCount} 项";
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(this._archivePath);
        Clipboard.SetContent(package);
    }

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
