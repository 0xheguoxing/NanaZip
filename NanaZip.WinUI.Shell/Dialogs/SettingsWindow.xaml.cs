using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Settings window (phase 2 rewrite). Applies theme and backdrop through the
/// events the main window subscribes to; registration runs headless.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private bool _initialized;

    /// <summary>Raised when the user picks a theme.</summary>
    public event Action<ElementTheme>? ThemeChangeRequested;

    /// <summary>Raised when the user toggles the Mica backdrop.</summary>
    public event Action<bool>? MicaChangeRequested;

    /// <summary>Raised when the user requests sparse package registration.</summary>
    public event Action? RegisterSparseRequested;

    /// <summary>Raised when the user requests file-association registration.</summary>
    public event Action? RegisterAssociationsRequested;

    public SettingsWindow()
    {
        this.InitializeComponent();
        this.Title = "设置 - NanaZip";
        this.SystemBackdrop = new MicaBackdrop();
        if (this.AppWindow is not null)
        {
            this.AppWindow.SetIcon(Path.Combine(
                AppContext.BaseDirectory, "Assets", "NanaZip.ico"));
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 480, Height = 560 });
        }

        this._initialized = true;
    }

    private void ThemeComboSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        var theme = this.ThemeCombo.SelectedIndex switch
        {
            0 => ElementTheme.Light,
            1 => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        this.ThemeChangeRequested?.Invoke(theme);
    }

    private void MicaToggleToggled(object sender, RoutedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this.MicaChangeRequested?.Invoke(this.MicaToggle.IsOn);
    }

    private void RegisterClick(object sender, RoutedEventArgs e)
    {
        this.RegisterButton.IsEnabled = false;
        this.SparseStatusText.Text = "注册中…";
        this.RegisterSparseRequested?.Invoke();
    }

    /// <summary>Pushes the registration result back into the UI.</summary>
    public void SetSparseStatus(string status)
    {
        this.DispatcherQueue.TryEnqueue(() =>
        {
            this.SparseStatusText.Text = status;
            this.RegisterButton.IsEnabled = true;
        });
    }

    /// <summary>Pushes the association registration result back into the UI.</summary>
    public void SetAssociationsStatus(string status)
    {
        this.DispatcherQueue.TryEnqueue(() =>
        {
            this.AssocStatusText.Text = status;
            this.AssocButton.IsEnabled = true;
        });
    }

    private void AssocClick(object sender, RoutedEventArgs e)
    {
        this.AssocButton.IsEnabled = false;
        this.RegisterAssociationsRequested?.Invoke();
    }

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
