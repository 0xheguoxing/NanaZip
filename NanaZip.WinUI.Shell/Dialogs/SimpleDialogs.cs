using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// 代码构建的小对话框（新建文件夹名、注释、按类型选择、目标文件夹）。
/// 用代码而不是 XAML，是为了避免新增 resw 键（x:Uid 缺键会让 WinUI 启动即崩）。
/// </summary>
internal static class SimpleDialogStyles
{
    public static void Apply(Window window, string title, double width, double height)
    {
        window.Title = title;
        window.SystemBackdrop = new MicaBackdrop();
        if (window.AppWindow is not null)
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "NanaZip.ico");
            if (File.Exists(icon))
            {
                window.AppWindow.SetIcon(icon);
            }

            window.AppWindow.Resize(new Windows.Graphics.SizeInt32
            {
                Width = (int)width,
                Height = (int)height,
            });
            App.TrackCommandWindow(window);
        }
    }
}

/// <summary>单行/多行文本输入对话框。</summary>
public sealed class TextPromptWindow : Window
{
    private readonly TextBox _box;
    private readonly TaskCompletionSource<string?> _result = new();

    private TextPromptWindow(string title, string header, string initial, bool multiline)
    {
        SimpleDialogStyles.Apply(this, title, 460, multiline ? 380 : 260);

        this._box = new TextBox
        {
            Header = header,
            Text = initial,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Height = multiline ? 180 : double.NaN,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this._box, header);

        var ok = new Button
        {
            Content = "确定",
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            MinWidth = 88,
        };
        ok.Click += (_, _) =>
        {
            this._result.TrySetResult(this._box.Text);
            this.Close();
        };

        var cancel = new Button { Content = "取消", MinWidth = 88 };
        cancel.Click += (_, _) =>
        {
            this._result.TrySetResult(null);
            this.Close();
        };

        this.Content = BuildLayout(this._box, ok, cancel);
        this.Closed += (_, _) => this._result.TrySetResult(null);
    }

    internal static Grid BuildLayout(FrameworkElement body, Button ok, Button cancel)
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var panel = new StackPanel { Spacing = 12, Padding = new Thickness(20) };
        panel.Children.Add(body);
        panel.Children.Add(buttons);

        var root = new Grid();
        root.Children.Add(panel);
        return root;
    }

    public static Task<string?> PromptAsync(
        string title,
        string header,
        string initial = "",
        bool multiline = false)
    {
        var window = new TextPromptWindow(title, header, initial, multiline);
        window.Activate();
        window._box.Focus(FocusState.Programmatic);
        return window._result.Task;
    }
}

/// <summary>从固定选项里挑一个（按类型选择用）。</summary>
public sealed class ChoiceWindow : Window
{
    private readonly ListView _list;
    private readonly TaskCompletionSource<string?> _result = new();

    private ChoiceWindow(string title, IReadOnlyList<string> options)
    {
        SimpleDialogStyles.Apply(this, title, 360, 420);

        this._list = new ListView { SelectionMode = ListViewSelectionMode.Single };
        foreach (var option in options)
        {
            this._list.Items.Add(new ListViewItem { Content = option, Tag = option });
        }

        this._list.SelectedIndex = options.Count > 0 ? 0 : -1;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this._list, "类型列表");

        var ok = new Button
        {
            Content = "选择",
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            MinWidth = 88,
        };
        ok.Click += (_, _) =>
        {
            this._result.TrySetResult((this._list.SelectedItem as ListViewItem)?.Tag as string);
            this.Close();
        };

        var cancel = new Button { Content = "取消", MinWidth = 88 };
        cancel.Click += (_, _) =>
        {
            this._result.TrySetResult(null);
            this.Close();
        };

        this.Content = TextPromptWindow.BuildLayout(this._list, ok, cancel);
        this.Closed += (_, _) => this._result.TrySetResult(null);
    }

    public static Task<string?> PickAsync(string title, IReadOnlyList<string> options)
    {
        var window = new ChoiceWindow(title, options);
        window.Activate();
        return window._result.Task;
    }
}

/// <summary>目标文件夹选择（WinRT FolderPicker + 窗口句柄初始化）。</summary>
public static class FolderPicker
{
    public static async Task<string?> PickAsync(string title)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Desktop,
            };
            picker.FileTypeFilter.Add("*");

            var handle = App.ActiveWindowHandle;
            if (handle != IntPtr.Zero)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
            }

            var folder = await picker.PickSingleFolderAsync();
            return folder?.Path;
        }
        catch
        {
            return null;
        }
    }
}