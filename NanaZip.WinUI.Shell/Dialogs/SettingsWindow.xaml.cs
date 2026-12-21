using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NanaZip.WinUI.Shell.Interop;
using System.IO;

namespace NanaZip.WinUI.Shell.Dialogs;

/// <summary>
/// Settings window. Everything except the shell's own appearance is read from
/// and written back to the classic NanaZip registry configuration, so the
/// engine and the shell extension keep using the very same settings.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private bool _initialized;
    private readonly ClassicSettings _settings = ClassicSettings.Load();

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
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 900, Height = 700 });
        }

        this.Nav.SelectedItem = this.Nav.MenuItems[0];
        this.LoadIntoControls();
        this.BuildAssocCheckBoxes();
        this._initialized = true;
    }

    /// <summary>Pushes the loaded settings into the controls (no events fired).</summary>
    private void LoadIntoControls()
    {
        var context = this._settings.ContextMenu;
        this.CmdOpen.IsChecked = context.IsEnabled(ContextMenuFlags.Open);
        this.CmdTest.IsChecked = context.IsEnabled(ContextMenuFlags.Test);
        this.CmdExtract.IsChecked = context.IsEnabled(ContextMenuFlags.Extract);
        this.CmdExtractHere.IsChecked = context.IsEnabled(ContextMenuFlags.ExtractHere);
        this.CmdExtractHereSmart.IsChecked = context.IsEnabled(ContextMenuFlags.ExtractHereSmart);
        this.CmdExtractTo.IsChecked = context.IsEnabled(ContextMenuFlags.ExtractTo);
        this.CmdCompress.IsChecked = context.IsEnabled(ContextMenuFlags.Compress);
        this.CmdCompress7z.IsChecked = context.IsEnabled(ContextMenuFlags.CompressTo7z);
        this.CmdCompressZip.IsChecked = context.IsEnabled(ContextMenuFlags.CompressToZip);
        this.CmdHash.IsChecked = context.IsEnabled(ContextMenuFlags.Crc)
                                 || context.IsEnabled(ContextMenuFlags.CrcCascaded);

        this.CascadedToggle.IsOn = context.Cascaded.Value;
        this.MenuIconsToggle.IsOn = context.MenuIcons.Value;
        this.ElimDupToggle.IsOn = context.ElimDup.Value;
        this.ExtractOnOpenToggle.IsOn = context.ExtractOnOpen.Value;

        this.LevelCombo.SelectedIndex = this._settings.Compression.Level switch
        {
            <= 0 => 0,
            1 => 1,
            <= 3 => 2,
            <= 5 => 3,
            <= 7 => 4,
            _ => 5,
        };
        this.EncryptHeadersToggle.IsOn = this._settings.Compression.EncryptHeaders.Value;
        this.PreserveNtfsToggle.IsOn = this._settings.Compression.NtSecurity.Value;

        this.OverwriteCombo.SelectedIndex = Math.Clamp(this._settings.Extraction.OverwriteMode, 0, 3);
        this.OpenFolderToggle.IsOn = this._settings.Extraction.OpenFolderAfterExtract.Value;
        this.SplitDestToggle.IsOn = this._settings.Extraction.SplitDest.Value;

        this.LanguageCombo.SelectedIndex = this._settings.FileManager.Language switch
        {
            var lang when lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) => 1,
            var lang when lang.StartsWith("en", StringComparison.OrdinalIgnoreCase) => 2,
            _ => 0,
        };

        this.ViewerBox.Text = this._settings.FileManager.Viewer;
        this.EditorBox.Text = this._settings.FileManager.Editor;
        this.DiffBox.Text = this._settings.FileManager.Diff;
    }

    /// <summary>Persists the classic configuration and lets the shell re-read it.</summary>
    private void Persist()
    {
        if (!this._initialized)
        {
            return;
        }

        try
        {
            this._settings.Save();
            ClassicSettings.NotifyShell();
        }
        catch (Exception)
        {
            // 注册表不可写时保持界面可用，不弹窗打断用户
        }
    }

    private void NavSelectionChanged(
        NavigationView sender,
        NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item)
        {
            return;
        }

        var tag = item.Tag as string;
        this.GeneralPanel.Visibility = tag == "general" ? Visibility.Visible : Visibility.Collapsed;
        this.ContextPanel.Visibility = tag == "context" ? Visibility.Visible : Visibility.Collapsed;
        this.ArchivePanel.Visibility = tag == "archive" ? Visibility.Visible : Visibility.Collapsed;
        this.SystemPanel.Visibility = tag == "system" ? Visibility.Visible : Visibility.Collapsed;
        this.AssocPanel.Visibility = tag == "assoc" ? Visibility.Visible : Visibility.Collapsed;
        if (tag == "assoc")
        {
            this.RefreshAssocStatus();
        }
    }

    private void CommandCheckBoxClick(object sender, RoutedEventArgs e)
    {
        if (!this._initialized || sender is not CheckBox { Tag: string tag } box)
        {
            return;
        }

        var enabled = box.IsChecked == true;
        var flags = this._settings.ContextMenu;
        switch (tag)
        {
            case "open":
                flags.SetEnabled(ContextMenuFlags.Open, enabled);
                break;
            case "test":
                flags.SetEnabled(ContextMenuFlags.Test, enabled);
                break;
            case "extract":
                flags.SetEnabled(ContextMenuFlags.Extract, enabled);
                break;
            case "extracthere":
                flags.SetEnabled(ContextMenuFlags.ExtractHere, enabled);
                break;
            case "smart":
                flags.SetEnabled(ContextMenuFlags.ExtractHereSmart, enabled);
                break;
            case "extractto":
                flags.SetEnabled(ContextMenuFlags.ExtractTo, enabled);
                break;
            case "compress":
                flags.SetEnabled(ContextMenuFlags.Compress, enabled);
                break;
            case "compress7z":
                flags.SetEnabled(ContextMenuFlags.CompressTo7z, enabled);
                break;
            case "compresszip":
                flags.SetEnabled(ContextMenuFlags.CompressToZip, enabled);
                break;
            case "hash":
                flags.SetEnabled(ContextMenuFlags.Crc, enabled);
                flags.SetEnabled(ContextMenuFlags.CrcCascaded, enabled);
                break;
            default:
                return;
        }

        this.Persist();
    }

    private void CascadedToggled(object sender, RoutedEventArgs e)
    {
        this._settings.ContextMenu.Cascaded = ClassicBool.Stored(this.CascadedToggle.IsOn);
        this.Persist();
    }

    private void MenuIconsToggled(object sender, RoutedEventArgs e)
    {
        this._settings.ContextMenu.MenuIcons = ClassicBool.Stored(this.MenuIconsToggle.IsOn);
        this.Persist();
    }

    private void ElimDupToggled(object sender, RoutedEventArgs e)
    {
        this._settings.ContextMenu.ElimDup = ClassicBool.Stored(this.ElimDupToggle.IsOn);
        this.Persist();
    }

    private void ExtractOnOpenToggled(object sender, RoutedEventArgs e)
    {
        this._settings.ContextMenu.ExtractOnOpen = ClassicBool.Stored(this.ExtractOnOpenToggle.IsOn);
        this.Persist();
    }

    private void LevelComboSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.Compression.Level = this.LevelCombo.SelectedIndex switch
        {
            0 => 0,
            1 => 1,
            2 => 3,
            3 => 5,
            4 => 7,
            _ => 9,
        };
        this._settings.Compression.LevelStored = true;
        this.Persist();
    }

    private void EncryptHeadersToggled(object sender, RoutedEventArgs e)
    {
        this._settings.Compression.EncryptHeaders = ClassicBool.Stored(this.EncryptHeadersToggle.IsOn);
        this.Persist();
    }

    private void PreserveNtfsToggled(object sender, RoutedEventArgs e)
    {
        var stored = ClassicBool.Stored(this.PreserveNtfsToggle.IsOn);
        this._settings.Compression.NtSecurity = stored;
        this._settings.Extraction.NtSecurity = stored;
        this.Persist();
    }

    private void OverwriteComboSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.Extraction.OverwriteMode = Math.Clamp(this.OverwriteCombo.SelectedIndex, 0, 3);
        this.Persist();
    }

    private void OpenFolderToggled(object sender, RoutedEventArgs e)
    {
        this._settings.Extraction.OpenFolderAfterExtract = ClassicBool.Stored(this.OpenFolderToggle.IsOn);
        this.Persist();
    }

    private void SplitDestToggled(object sender, RoutedEventArgs e)
    {
        this._settings.Extraction.SplitDest = ClassicBool.Stored(this.SplitDestToggle.IsOn);
        this.Persist();
    }

    private void LanguageComboSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.FileManager.Language = this.LanguageCombo.SelectedIndex switch
        {
            1 => "zh-CN",
            2 => "en-US",
            _ => string.Empty,
        };
        this.Persist();
    }

    private void ViewerBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.FileManager.Viewer = this.ViewerBox.Text.Trim();
        this.Persist();
    }

    private void EditorBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.FileManager.Editor = this.EditorBox.Text.Trim();
        this.Persist();
    }

    private void DiffBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!this._initialized)
        {
            return;
        }

        this._settings.FileManager.Diff = this.DiffBox.Text.Trim();
        this.Persist();
    }

    /// <summary>Picks an executable for the viewer / editor / diff slot.</summary>
    private async void BrowseToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag })
        {
            return;
        }

        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder,
                ViewMode = Windows.Storage.Pickers.PickerViewMode.List,
            };
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add("*");

            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                return;
            }

            switch (tag)
            {
                case "viewer":
                    this.ViewerBox.Text = file.Path;
                    break;
                case "editor":
                    this.EditorBox.Text = file.Path;
                    break;
                case "diff":
                    this.DiffBox.Text = file.Path;
                    break;
            }
        }
        catch (Exception)
        {
            // 选择器不可用（例如无桌面会话）时忽略，用户可手工填写
        }
    }

    private void ResetContextClick(object sender, RoutedEventArgs e)
    {
        this._settings.ResetContextMenu();
        this._initialized = false;
        this.LoadIntoControls();
        this.BuildAssocCheckBoxes();
        this._initialized = true;
        this.Persist();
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

    // ---------------- 文件关联 ----------------

    private readonly Dictionary<string, CheckBox> _assocBoxes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>按推荐/扩展两组生成勾选框，初始状态取自当前注册表。</summary>
    private void BuildAssocCheckBoxes()
    {
        this.AssocCheckHost.Children.Clear();
        this._assocBoxes.Clear();

        foreach (var (title, extensions) in new (string, string[])[]
        {
            ("推荐格式", FileAssociationService.RecommendedExtensions),
            ("其它格式", FileAssociationService.ExtraExtensions),
        })
        {
            this.AssocCheckHost.Children.Add(new TextBlock
            {
                Text = title,
                Margin = new Thickness(0, 6, 0, 2),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            });

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
            };
            var inRow = 0;
            foreach (var extension in extensions)
            {
                var box = new CheckBox
                {
                    Content = extension,
                    Tag = extension,
                    MinWidth = 96,
                    IsChecked = FileAssociationService.IsRegistered(extension),
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
                    box, "关联 " + extension);
                this._assocBoxes[extension] = box;
                row.Children.Add(box);
                if (++inRow == 8)
                {
                    this.AssocCheckHost.Children.Add(row);
                    row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                    inRow = 0;
                }
            }

            if (inRow > 0)
            {
                this.AssocCheckHost.Children.Add(row);
            }
        }

        this.RefreshAssocStatus();
    }

    private List<string> CheckedExtensions() =>
        this._assocBoxes
            .Where(pair => pair.Value.IsChecked == true)
            .Select(pair => pair.Key)
            .ToList();

    private void RefreshAssocStatus()
    {
        if (this.AssocDetailText is null)
        {
            return;
        }

        var (registered, defaults, total) = FileAssociationService.GetSummary();
        this.AssocDetailText.Text =
            $"当前：{registered}/{total} 种格式已在「打开方式」中注册，其中 {defaults} 种默认由 NanaZip 打开。" +
            Environment.NewLine +
            "说明：Windows 10/11 的默认程序由系统保护，程序无法静默修改；注册后到「默认应用」里选择 NanaZip 即可。";
    }

    private void SetAllChecked(bool value, bool recommendedOnly = false)
    {
        foreach (var (extension, box) in this._assocBoxes)
        {
            if (recommendedOnly && !FileAssociationService.RecommendedExtensions.Contains(
                extension, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            box.IsChecked = value;
        }
    }

    private void AssocSelectRecommendedClick(object sender, RoutedEventArgs e)
    {
        this.SetAllChecked(false);
        this.SetAllChecked(true, recommendedOnly: true);
    }

    private void AssocSelectAllClick(object sender, RoutedEventArgs e) =>
        this.SetAllChecked(true);

    private void AssocSelectNoneClick(object sender, RoutedEventArgs e) =>
        this.SetAllChecked(false);

    private void AssocRegisterClick(object sender, RoutedEventArgs e)
    {
        var extensions = this.CheckedExtensions();
        if (extensions.Count == 0)
        {
            this.AssocDetailText.Text = "请先勾选要关联的格式。";
            return;
        }

        var result = FileAssociationService.Register(extensions);
        this.AssocDetailText.Text = result;
        this.BuildAssocCheckBoxes();
        this.AssocDetailText.Text = result;
    }

    private void AssocRemoveClick(object sender, RoutedEventArgs e)
    {
        var extensions = this.CheckedExtensions();
        if (extensions.Count == 0)
        {
            this.AssocDetailText.Text = "请先勾选要移除关联的格式。";
            return;
        }

        var result = FileAssociationService.Unregister(extensions);
        this.BuildAssocCheckBoxes();
        this.AssocDetailText.Text = result;
    }

    private void AssocOpenDefaultsClick(object sender, RoutedEventArgs e) =>
        FileAssociationService.OpenDefaultAppsSettings();

    private void CloseClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
