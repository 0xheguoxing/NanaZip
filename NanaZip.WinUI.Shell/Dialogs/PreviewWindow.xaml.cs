using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Text preview window for a single archive entry (phase 4).
/// </summary>
public sealed partial class PreviewWindow : Window
{
    public PreviewWindow(string entryName, string content)
    {
        this.InitializeComponent();
        this.Title = $"预览 - {entryName} - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 720, Height = 520 });
        }

        this.TitleText.Text = entryName;
        this.ContentBox.Text = content;
    }
}
