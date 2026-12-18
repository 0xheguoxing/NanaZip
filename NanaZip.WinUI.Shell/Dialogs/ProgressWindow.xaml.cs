using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// The single progress window of one engine operation. The classic NanaZip
/// interaction shows exactly one such window per operation (compression,
/// extraction or test) and closes it when the engine finishes, so every flow
/// must create one of these and reuse it - never a second one.
/// Closing the window cancels the operation.
/// </summary>
public sealed partial class ProgressWindow : Window
{
    private readonly CancellationTokenSource _cts = new();

    public ProgressWindow(string title = "正在处理", string detail = "")
    {
        this.InitializeComponent();
        this.Title = $"{title} - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 520, Height = 250 });
        }

        this.TitleText.Text = title;
        this.DetailText.Text = detail;

        // 一次操作只能有一个进度窗口：关闭即取消，由流程负责收尾。
        this.Closed += (sender, args) => this._cts.Cancel();
        App.TrackCommandWindow(this);
    }

    /// <summary>Cancellation token wired to the window's Cancel button.</summary>
    public CancellationToken Token => this._cts.Token;

    public void SetTitle(string title)
    {
        this.DispatcherQueue.TryEnqueue(() => this.TitleText.Text = title);
    }

    /// <summary>Second line describing what the operation works on.</summary>
    public void SetDetail(string detail)
    {
        this.DispatcherQueue.TryEnqueue(() => this.DetailText.Text = detail);
    }

    /// <summary>Marshals progress updates onto the UI thread.</summary>
    public void SetProgress(int percent)
    {
        this.DispatcherQueue.TryEnqueue(() =>
        {
            // 引擎会跨多个压缩包重复 0→100，进度条只允许单调递增。
            if (percent >= this.Progress.Value)
            {
                this.Progress.Value = percent;
            }

            this.PercentText.Text = $"{percent}%";
            if (percent >= 100)
            {
                this.StatusText.Text = "收尾中…";
            }
        });
    }

    /// <summary>Resets the bar for the next archive in a multi-archive run.</summary>
    public void BeginNextArchive(string detail)
    {
        this.DispatcherQueue.TryEnqueue(() =>
        {
            this.Progress.Value = 0;
            this.PercentText.Text = "0%";
            this.DetailText.Text = detail;
            this.StatusText.Text = "准备中…";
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