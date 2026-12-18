using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>Parameters collected by the compress dialog.</summary>
public sealed record CompressRequest(
    string ArchivePath,
    IReadOnlyList<string> Inputs,
    string Format,
    int Level,
    string? Password,
    bool EncryptNames)
{
    /// <summary>移动模式: 压缩成功后删除原始条目。</summary>
    public bool DeleteInputsAfter { get; init; }
}

/// <summary>
/// Compress dialog (phase 2 rewrite): collects format/level/password/output
/// and hands the request back to the caller via CompressRequested.
/// </summary>
public sealed partial class CompressDialogWindow : Window
{
    private static readonly int[] Levels = { 1, 3, 5, 7, 9 };

    /// <summary>Raised once when the user confirms the dialog.</summary>
    public event Action<CompressRequest>? CompressRequested;

    public CompressDialogWindow(string[] inputs, string defaultOutputPath, string? hint = null, bool moveMode = false)
    {
        this.InitializeComponent();
        this._moveMode = moveMode;
        this.Title = (moveMode ? "移动到压缩包" : "新建压缩包") + " - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 520, Height = 520 });
            App.TrackCommandWindow(this);
        }

        this._inputs = inputs;
        this.InputsText.Text = hint ?? string.Join(" | ", inputs);
        this.OutputBox.Text = defaultOutputPath;
    }

    private readonly string[] _inputs;
    private readonly bool _moveMode;

    /// <summary>移动模式透传标记。</summary>
    public bool MoveMode => this._moveMode;

    private void CompressClick(object sender, RoutedEventArgs e)
    {
        var outputPath = this.OutputBox.Text.Trim();
        if (outputPath.Length == 0)
        {
            this.SetOutputError();
            return;
        }

        var format = ((ComboBoxItem)this.FormatCombo.SelectedItem!).Content.ToString()!;
        var level = Levels[this.LevelCombo.SelectedIndex];
        var password = this.PasswordInput.Password;
        this.CompressRequested?.Invoke(new CompressRequest(
            outputPath,
            this._inputs,
            format,
            level,
            string.IsNullOrEmpty(password) ? null : password,
            this.EncryptNamesCheck.IsChecked == true)
        {
            DeleteInputsAfter = this._moveMode,
        });
        this.Close();
    }

    private void SetOutputError()
    {
        this.OutputBox.Header = "输出路径（不能为空）";
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
