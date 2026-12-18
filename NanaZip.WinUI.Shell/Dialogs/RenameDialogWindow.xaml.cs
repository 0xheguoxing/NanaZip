using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Rename prompt. Use PromptAsync to show it and await the new name.
/// </summary>
public sealed partial class RenameDialogWindow : Window
{
    private RenameDialogWindow(string currentName)
    {
        this.InitializeComponent();
        this.Title = "重命名 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 420, Height = 260 });
        }

        this.NameBox.Text = currentName;
        this.Closed += (sender, args) => this._closed = true;
    }

    private bool _closed;
    private bool _confirmed;

    /// <summary>Entered new name; empty when the user cancelled.</summary>
    public string NewName => this.NameBox.Text.Trim();

    public event Action<string>? Confirmed;

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (this.NewName.Length == 0)
        {
            return;
        }

        this._confirmed = true;
        this.Confirmed?.Invoke(this.NewName);
        this.Close();
    }

    private void PasswordKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            this.ConfirmClick(sender, e);
        }
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }

    /// <summary>Shows the dialog and awaits the new name (null when cancelled).</summary>
    public static async Task<string?> PromptAsync(string currentName)
    {
        var dialog = new RenameDialogWindow(currentName);
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Confirmed += newName => completion.TrySetResult(newName);
        dialog.Closed += (sender, args) =>
        {
            if (!dialog._confirmed)
            {
                completion.TrySetResult(null);
            }
        };
        dialog.Activate();
        var newName = await completion.Task;
        while (dialog._closed is false)
        {
            await Task.Delay(100);
        }

        return newName;
    }
}
