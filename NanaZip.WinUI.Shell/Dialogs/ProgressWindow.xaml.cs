using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Standalone progress window driven by the engine operation.
/// Pause is a placeholder until phase 2 wires the core callbacks.
/// </summary>
public sealed partial class ProgressWindow : Window
{
    private readonly CancellationTokenSource _cts;

    public ProgressWindow(CancellationTokenSource cts)
    {
        this.InitializeComponent();
        this._cts = cts;
        this.Title = "正在压缩 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 480, Height = 240 });
        }

        // Closing the window cancels the running operation.
        this.Closed += (sender, args) => this._cts.Cancel();
    }

    public void SetTitle(string title)
    {
        this.DispatcherQueue.TryEnqueue(() => this.TitleText.Text = title);
    }

    /// <summary>Marshals progress updates onto the UI thread.</summary>
    public void SetProgress(int percent)
    {
        this.DispatcherQueue.TryEnqueue(() =>
        {
            this.Progress.Value = percent;
            this.PercentText.Text = $"{percent}%";
            if (percent >= 100)
            {
                this.StatusText.Text = "收尾中…";
            }
        });
    }

    public void SetStatus(string status)
    {
        this.DispatcherQueue.TryEnqueue(() => this.StatusText.Text = status);
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.CancelButton.IsEnabled = false;
        this.StatusText.Text = "正在取消…";
        this._cts.Cancel();
    }
}
