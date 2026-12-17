using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Standalone about window for the shell.
/// </summary>
public sealed partial class AboutWindow : Window
{
    public AboutWindow()
    {
        this.InitializeComponent();
        this.Title = "关于 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 460, Height = 340 });
        }

        var version = this.GetType().Assembly.GetName().Version;
        this.VersionText.Text = $"WinUI 3 Shell v{version} · 阶段 1 演示";
        this.Logo.Source = new BitmapImage(new Uri(Path.Combine(
            AppContext.BaseDirectory, "Assets", "NanaZip.png")));
    }

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
