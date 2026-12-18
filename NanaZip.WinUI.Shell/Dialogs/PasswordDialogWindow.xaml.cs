using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Password prompt (phase 2 rewrite of the classic password dialog).
/// Use PromptAsync to show it and await the entered password.
/// </summary>
public sealed partial class PasswordDialogWindow : Window
{
    private PasswordDialogWindow()
    {
        this.InitializeComponent();
        this.Title = "密码 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 420, Height = 260 });
            App.TrackCommandWindow(this);
        }

        this.Closed += (sender, args) => this._closed = true;
    }

    private bool _closed;
    private bool _confirmed;

    /// <summary>Entry password; empty when the user cancelled.</summary>
    public string Password => this.PasswordInput.Password;

    public event Action<string>? Confirmed;

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        this._confirmed = true;
        this.Confirmed?.Invoke(this.PasswordInput.Password);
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

    /// <summary>Shows the dialog and awaits the password (null when cancelled).</summary>
    public static async Task<string?> PromptAsync()
    {
        var dialog = new PasswordDialogWindow();
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Confirmed += password =>
        {
            if (!string.IsNullOrEmpty(password))
            {
                completion.TrySetResult(password);
            }
        };
        dialog.Closed += (sender, args) =>
        {
            if (!dialog._confirmed || string.IsNullOrEmpty(dialog.Password))
            {
                completion.TrySetResult(null);
            }
        };
        dialog.Activate();
        var password = await completion.Task;
        while (dialog._closed is false)
        {
            await Task.Delay(100);
        }

        return password;
    }
}
