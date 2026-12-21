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

    /// <summary>压缩方法（LZMA2/Deflate/BZip2…），空串表示用引擎默认。</summary>
    public string Method { get; init; } = string.Empty;

    /// <summary>字典大小（如 64m），空串表示默认。</summary>
    public string Dictionary { get; init; } = string.Empty;

    /// <summary>更新模式：空 = 添加并替换，update / freshen / sync。</summary>
    public string UpdateMode { get; init; } = string.Empty;

    /// <summary>分卷大小（MB），0 = 不分卷。</summary>
    public int VolumeMb { get; init; }

    /// <summary>排除掩码（分号分隔）。</summary>
    public string Exclude { get; init; } = string.Empty;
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
            Method = this.SelectedOption(this.MethodCombo),
            Dictionary = this.SelectedOption(this.DictionaryCombo),
            UpdateMode = this.UpdateModeCombo.SelectedIndex switch
            {
                1 => "update",
                2 => "sync",
                _ => string.Empty,
            },
            VolumeMb = int.TryParse(this.VolumeBox.Text.Trim(), out var volumeMb)
                ? Math.Max(0, volumeMb)
                : 0,
            Exclude = this.ExcludeBox.Text.Trim(),
        });
        this.Close();
    }

    /// <summary>下拉框里第一项「默认」返回空串，其余返回内容。</summary>
    private string SelectedOption(ComboBox combo) =>
        combo.SelectedIndex <= 0
            ? string.Empty
            : (combo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty;

    private void SetOutputError()
    {
        this.OutputBox.Header = "输出路径（不能为空）";
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
