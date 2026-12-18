using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Copy-location window (replacement for the classic copy path dialog).
/// </summary>
public sealed partial class CopyPathWindow : Window
{
    private readonly string _path;

    public CopyPathWindow(string path)
    {
        this.InitializeComponent();
        this._path = path;
        this.Title = "复制路径 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 520, Height = 240 });
            App.TrackCommandWindow(this);
        }

        this.PathBox.Text = path;
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(this._path);
        Clipboard.SetContent(package);
    }

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
