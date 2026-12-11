using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Services;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace OurDock;

public partial class SettingsWindow : Window
{
    private readonly DockConfig _config;
    private readonly Action _onConfigChanged;
    private readonly Action? _onAppearanceChanged;
    private readonly DispatcherTimer _saveDebounceTimer;
    private bool _isInitializing = true;
    private string _activeCategory = "General";
    private string _latestReleaseUrl = UpdateCheckerService.RepoUrl + "/releases";

    public SettingsWindow(DockConfig config, Action onConfigChanged, Action? onAppearanceChanged = null)
    {
        InitializeComponent();
        _config = config;
        _onConfigChanged = onConfigChanged;
        _onAppearanceChanged = onAppearanceChanged;

        _saveDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            ConfigManager.Save(_config);
        };

        Closing += (_, _) => FlushPendingSave();

        LoadValues();
        _isInitializing = false;
        ApplyCategoryAndSearch();
    }

    private void LoadValues()
    {
        AutoHideCombo.SelectedIndex = (int)_config.AutoHideMode;
        PositionCombo.SelectedIndex = (int)_config.Position;
        MultiDisplayCombo.SelectedIndex = (int)_config.MultiDisplayMode;
        MultiDisplayAppsCombo.SelectedIndex = Math.Clamp((int)_config.MultiDisplayAppsMode, 0, Math.Max(0, MultiDisplayAppsCombo.Items.Count - 1));
        MultiDisplayPinnedAppsCombo.SelectedIndex = Math.Clamp((int)_config.MultiDisplayPinnedAppsMode, 0, Math.Max(0, MultiDisplayPinnedAppsCombo.Items.Count - 1));
        UpdateMultiDisplayAppsVisibility();
        BackdropCombo.SelectedIndex = Math.Clamp((int)_config.BackdropStyle, 0, Math.Max(0, BackdropCombo.Items.Count - 1));
        DockSkinCombo.SelectedIndex = Math.Clamp((int)_config.DockSkin, 0, Math.Max(0, DockSkinCombo.Items.Count - 1));
        UpdateAccentSwatchSelection();
        TopBarStyleCombo.SelectedIndex = Math.Clamp((int)_config.TopBarStyle, 0, Math.Max(0, TopBarStyleCombo.Items.Count - 1));
        ClockFormatCombo.SelectedIndex = (int)_config.TopBarClockFormat;
        CustomClockFormatBox.Text = string.IsNullOrWhiteSpace(_config.CustomClockFormat)
            ? "ddd, MMM d  HH:mm"
            : _config.CustomClockFormat;
        UpdateCustomClockVisibility();
        AnimationCombo.SelectedIndex = (int)_config.AnimationStyle;

        IconSizeSlider.Value = Math.Clamp(_config.IconSize, 20, 64);
        OpacitySlider.Value = Math.Clamp(_config.DockOpacity, 0.25, 1.0);
        BottomOffsetSlider.Value = Math.Clamp(_config.BottomOffset, 0, 28);
        TopBarHeightSlider.Value = Math.Clamp(_config.TopBarHeight, 24, 48);

        ShowEndTaskCheckBox.IsChecked = _config.ShowEndTaskInMenu;
        ShowStartButtonCheckBox.IsChecked = _config.ShowStartButton;
        ShowTopBarCheckBox.IsChecked = _config.ShowTopBar;
        ShowBadgesCheckBox.IsChecked = _config.ShowNotificationBadges;
        ShowRecycleBinCheckBox.IsChecked = _config.ShowRecycleBin;
        CleanIconStyleCheckBox.IsChecked = _config.CleanIconStyle;
        HideTaskbarCheckBox.IsChecked = _config.HideWindowsTaskbar;
        LockDraggingCheckBox.IsChecked = _config.LockIconDragging;
        BounceAttentionCheckBox.IsChecked = _config.BounceIconOnAttention;
        RunAtStartupCheckBox.IsChecked = StartupService.IsEnabled();

        var hidden = new HashSet<string>(_config.TopBarHiddenWidgets ?? [], StringComparer.OrdinalIgnoreCase);
        WidgetMediaCheckBox.IsChecked = !hidden.Contains("Media");
        WidgetTimerCheckBox.IsChecked = !hidden.Contains("Timer");
        WidgetStatsCheckBox.IsChecked = !hidden.Contains("SystemStats");
        WidgetBatteryCheckBox.IsChecked = !hidden.Contains("Battery");
        WidgetWifiCheckBox.IsChecked = !hidden.Contains("Wifi");
        WidgetSpotlightCheckBox.IsChecked = !hidden.Contains("Spotlight");
        WidgetTrayCheckBox.IsChecked = !hidden.Contains("SystemTray");
        WidgetControlCenterCheckBox.IsChecked = !hidden.Contains("ControlCenter");
        WidgetClockCheckBox.IsChecked = !hidden.Contains("Clock");
        WidgetProfileCheckBox.IsChecked = !hidden.Contains("Profile");

        LoadWidgetZoneCombos();

        UpdateLogoLabels();
        UpdateValueLabels();
        RefreshPinnedList();

        DebugLogCheck.IsChecked = _config.EnableDebugLogging;
        LogPathText.Text = $"Log file: {LogService.LogFilePath}";
        AboutVersionText.Text = $"OurDock v{UpdateCheckerService.CurrentVersion}";
        TintFromWallpaperCheckBox.IsChecked = _config.TintFromWallpaper;
        if (!string.IsNullOrWhiteSpace(_config.UiFontFamily))
            FontFamily = new System.Windows.Media.FontFamily(_config.UiFontFamily);

        if (UiFontCombo.ItemsSource is null)
        {
            var sysFonts = System.Windows.Media.Fonts.SystemFontFamilies
                .Select(f => f.Source)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            UiFontCombo.ItemsSource = sysFonts;
        }
        string targetFont = string.IsNullOrWhiteSpace(_config.UiFontFamily) ? "Segoe UI" : _config.UiFontFamily;
        UiFontCombo.SelectedItem = (UiFontCombo.ItemsSource as IEnumerable<string>)
            ?.FirstOrDefault(f => string.Equals(f, targetFont, StringComparison.OrdinalIgnoreCase)) ?? "Segoe UI";

        double fs = Math.Clamp(_config.UiFontSize, 10, 16);
        UiFontSizeSlider.Value = fs;
        UiFontSizeValueText.Text = $"{fs:0.#} px";
        FontSize = fs;

        RenderTopBarStyleCards();
        RenderSkinCards();
        RefreshCustomPresets();
        LoadWallpaperSection();
        RefreshDiagnosticsView();
        LogService.LogWritten += OnLogWritten;
        Closed += (_, _) => LogService.LogWritten -= OnLogWritten;
    }

    private void ApplyCategoryAndSearch()
    {
        string query = SearchBox.Text.Trim();
        bool isSearching = !string.IsNullOrEmpty(query);

        SearchPlaceholder.Visibility = isSearching ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchBtn.Visibility = isSearching ? Visibility.Visible : Visibility.Collapsed;

        SectionTitleText.Text = isSearching
            ? $"Search Results for \"{query}\""
            : _activeCategory switch
            {
                "General" => "General",
                "Dock" => "Dock Settings",
                "TopBar" => "Top Bar Settings",
                "Theme" => "Theme & Style",
                "Displays" => "Screen & Displays",
                "Wallpaper" => "Wallpaper",
                "PinnedApps" => "Pinned Apps & Logos",
                "Diagnostics" => "Diagnostics & Logs",
                _ => "Preferences"
            };

        UpdateSidebarHighlights(isSearching);

        int visibleCount = 0;
        foreach (var child in CardsHost.Children)
        {
            if (child is not Border card) continue;
            string tag = card.Tag?.ToString() ?? string.Empty;
            var parts = tag.Split('|', 2);
            string cardCategory = parts.Length > 0 ? parts[0] : string.Empty;
            string keywords = parts.Length > 1 ? parts[1] : string.Empty;

            bool match = isSearching
                ? (keywords.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   cardCategory.Contains(query, StringComparison.OrdinalIgnoreCase))
                : string.Equals(cardCategory, _activeCategory, StringComparison.OrdinalIgnoreCase);

            card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) visibleCount++;
        }

        NoSearchResultsText.Visibility = (isSearching && visibleCount == 0)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateSidebarHighlights(bool isSearching)
    {
        var activeBg = OurDock.Services.AccentService.PrimaryBrush;
        var transparent = System.Windows.Media.Brushes.Transparent;

        Button[] navButtons = [NavGeneral, NavDock, NavTopBar, NavTheme, NavDisplays, NavWallpaper, NavPinned, NavDiagnostics];
        foreach (var btn in navButtons)
        {
            bool active = !isSearching && string.Equals(btn.Tag?.ToString(), _activeCategory, StringComparison.OrdinalIgnoreCase);
            btn.Background = active ? activeBg : transparent;
        }
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string cat) return;
        _activeCategory = cat;
        if (!string.IsNullOrEmpty(SearchBox.Text))
            SearchBox.Clear();
        ApplyCategoryAndSearch();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyCategoryAndSearch();

    private void ClearSearch_Click(object sender, MouseButtonEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Minimize_Click(object sender, MouseButtonEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, MouseButtonEventArgs e) => Close();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdateLogoLabels()
    {
        AppLogoPathText.Text = string.IsNullOrWhiteSpace(_config.CustomAppLogoPath)
            ? "Default (OurDock)"
            : System.IO.Path.GetFileName(_config.CustomAppLogoPath);

        StartLogoPathText.Text = string.IsNullOrWhiteSpace(_config.CustomStartLogoPath)
            ? "Default (Windows)"
            : System.IO.Path.GetFileName(_config.CustomStartLogoPath);
    }

    private void RefreshPinnedList(int selectIndex = -1)
    {
        PinnedListBox.ItemsSource = null;
        PinnedListBox.ItemsSource = _config.PinnedApps;
        if (selectIndex >= 0 && selectIndex < _config.PinnedApps.Count)
            PinnedListBox.SelectedIndex = selectIndex;
    }

    private void UpdateValueLabels()
    {
        IconSizeValueText.Text = $"{IconSizeSlider.Value:0} px";
        OpacityValueText.Text = $"{OpacitySlider.Value * 100:0}%";
        BottomOffsetValueText.Text = $"{BottomOffsetSlider.Value:0} px";
        TopBarHeightValueText.Text = $"{TopBarHeightSlider.Value:0} px";
    }

    private void AutoHideCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (AutoHideCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.AutoHideMode = (AutoHideMode)val;
            SaveAndNotify();
        }
    }

    private void AnimationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (AnimationCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.AnimationStyle = (DockAnimationStyle)val;
            SaveAndNotify();
        }
    }

    private void PositionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (PositionCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.Position = (DockPosition)val;
            SaveAndNotify();
        }
    }

    private void MultiDisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MultiDisplayCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MultiDisplayMode = (MultiDisplayMode)val;
            UpdateMultiDisplayAppsVisibility();
            SaveAndNotify();
        }
    }

    private void MultiDisplayAppsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MultiDisplayAppsCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MultiDisplayAppsMode = (MultiDisplayAppsMode)val;
            SaveAndNotify();
        }
    }

    private void MultiDisplayPinnedAppsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MultiDisplayPinnedAppsCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MultiDisplayPinnedAppsMode = (MultiDisplayPinnedAppsMode)val;
            SaveAndNotify();
        }
    }

    private void UpdateMultiDisplayAppsVisibility()
    {
        MultiDisplayAppsPanel.Visibility = _config.MultiDisplayMode != MultiDisplayMode.PrimaryOnly
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void BackdropCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (BackdropCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.BackdropStyle = (BackdropStyle)val;
            SaveAndNotify();
        }
    }

    private void DockSkinCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (DockSkinCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.DockSkin = (DockSkin)val;
            _saveDebounceTimer.Stop();
            ConfigManager.Save(_config);
            (_onAppearanceChanged ?? _onConfigChanged)();
        }
    }

    private void LoadWidgetZoneCombos()
    {
        System.Windows.Controls.ComboBox[] combos =
        [
            ZoneMediaCombo, ZoneTimerCombo, ZoneStatsCombo, ZoneBatteryCombo, ZoneWifiCombo,
            ZoneSpotlightCombo, ZoneTrayCombo, ZoneControlCenterCombo, ZoneClockCombo, ZoneProfileCombo
        ];
        foreach (var combo in combos)
        {
            if (combo.Tag is string key)
                combo.SelectedIndex = (int)TopBarWindow.GetWidgetZone(_config, key);
        }
    }

    private void TopBarStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (TopBarStyleCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarStyle = (TopBarStyle)val;
            LogService.Info("Settings", $"TopBarStyle changed to {_config.TopBarStyle}");
            if (_config.TopBarStyle == TopBarStyle.FullWidth)
            {
                _config.TopBarHeight = 33;
                _isInitializing = true;
                TopBarHeightSlider.Value = 33;
                _isInitializing = false;
                UpdateValueLabels();
            }
            SaveAndNotify();
        }
    }

    private void TopBarWidgetToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        if (sender is not System.Windows.Controls.CheckBox cb || cb.Tag is not string key) return;

        _config.TopBarHiddenWidgets ??= [];
        _config.TopBarHiddenWidgets.RemoveAll(w => string.Equals(w, key, StringComparison.OrdinalIgnoreCase));
        if (cb.IsChecked != true)
            _config.TopBarHiddenWidgets.Add(key);

        SaveAndNotify();
    }

    private void WidgetZoneCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (sender is not System.Windows.Controls.ComboBox combo || combo.Tag is not string key) return;
        if (combo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            var zone = (TopBarWidgetZone)val;
            _config.TopBarWidgetZones ??= new(StringComparer.OrdinalIgnoreCase);
            _config.TopBarWidgetZones[key] = zone;

            if (string.Equals(key, "Clock", StringComparison.OrdinalIgnoreCase))
            {
                _config.TopBarClockPosition = zone switch
                {
                    TopBarWidgetZone.Center => TopBarClockPosition.Center,
                    TopBarWidgetZone.Left => TopBarClockPosition.Left,
                    _ => TopBarClockPosition.Right
                };
            }
            else if (string.Equals(key, "Media", StringComparison.OrdinalIgnoreCase))
            {
                _config.TopBarMediaPosition = zone switch
                {
                    TopBarWidgetZone.Center => TopBarMediaPosition.Center,
                    TopBarWidgetZone.Left => TopBarMediaPosition.Left,
                    _ => TopBarMediaPosition.Right
                };
            }

            SaveAndNotify();
        }
    }

    private void ClockFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (ClockFormatCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarClockFormat = (TopBarClockFormat)val;
            UpdateCustomClockVisibility();
            SaveAndNotify();
        }
    }

    private void CustomClockFormatBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        _config.CustomClockFormat = CustomClockFormatBox.Text;
        UpdateCustomClockPreview();
        SaveAndNotify();
    }

    private void UpdateCustomClockVisibility()
    {
        bool isCustom = _config.TopBarClockFormat == TopBarClockFormat.Custom;
        CustomClockPanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        if (isCustom)
            UpdateCustomClockPreview();
    }

    private void UpdateCustomClockPreview()
    {
        CustomClockPreviewText.Text = ClockFormatter.Format(DateTime.Now, TopBarClockFormat.Custom, CustomClockFormatBox.Text);
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _config.IconSize = IconSizeSlider.Value;
        _config.DockOpacity = OpacitySlider.Value;
        _config.BottomOffset = BottomOffsetSlider.Value;
        _config.TopBarHeight = TopBarHeightSlider.Value;
        UpdateValueLabels();
        NotifyAppearanceOnly();
    }

    private void AccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out int val)) return;

        _config.AccentColor = (AccentColor)val;
        _config.TintFromWallpaper = false;
        _isInitializing = true;
        TintFromWallpaperCheckBox.IsChecked = false;
        _isInitializing = false;
        AccentService.ApplyFromConfig(_config);
        UpdateAccentSwatchSelection();
        UpdateSidebarHighlights(!string.IsNullOrEmpty(SearchBox.Text));
        RenderSkinCards();

        _saveDebounceTimer.Stop();
        ConfigManager.Save(_config);
        (_onAppearanceChanged ?? _onConfigChanged)();
    }

    private void AccentCustom_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var current = AccentService.PrimaryColor;
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B)
        };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        var c = dlg.Color;
        _config.CustomAccentHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        _config.AccentColor = AccentColor.Custom;
        _config.TintFromWallpaper = false;
        _isInitializing = true;
        TintFromWallpaperCheckBox.IsChecked = false;
        _isInitializing = false;

        AccentService.ApplyFromConfig(_config);
        UpdateAccentSwatchSelection();
        UpdateSidebarHighlights(!string.IsNullOrEmpty(SearchBox.Text));
        RenderSkinCards();

        _saveDebounceTimer.Stop();
        ConfigManager.Save(_config);
        (_onAppearanceChanged ?? _onConfigChanged)();
    }

    private void UpdateAccentSwatchSelection()
    {
        var selected = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
        selected.Freeze();

        if (!string.IsNullOrWhiteSpace(_config.CustomAccentHex))
        {
            try
            {
                if (System.Windows.Media.ColorConverter.ConvertFromString(_config.CustomAccentHex) is Color c)
                    AccentCustomBtn.Background = new SolidColorBrush(c);
            }
            catch { }
        }

        Button[] swatches =
        [
            AccentBlueBtn, AccentPurpleBtn, AccentEmeraldBtn, AccentCyanBtn, AccentRoseBtn, AccentAmberBtn,
            AccentIndigoBtn, AccentCoralBtn, AccentTealBtn, AccentYellowBtn, AccentMagentaBtn, AccentCustomBtn
        ];

        foreach (Button swatch in swatches)
        {
            bool isSelected = int.TryParse(swatch.Tag?.ToString(), out int val) && val == (int)_config.AccentColor;
            swatch.BorderBrush = isSelected ? selected : System.Windows.Media.Brushes.Transparent;
        }
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Folder to Pin to OurDock (Folder Stack)"
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName)) return;

        string folder = dialog.FolderName.TrimEnd('\\', '/');
        if (!Directory.Exists(folder)) return;

        if (_config.PinnedApps.Any(p => string.Equals(p.ExecutablePath.TrimEnd('\\', '/'), folder, StringComparison.OrdinalIgnoreCase)))
            return;

        string name = System.IO.Path.GetFileName(folder);
        if (string.IsNullOrWhiteSpace(name))
            name = folder;

        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = name,
            ExecutablePath = folder,
            IsFolder = true
        });

        RefreshPinnedList(_config.PinnedApps.Count - 1);
        SaveAndNotify();
    }

    private void ImportFromTaskbar_Click(object sender, RoutedEventArgs e)
    {
        var taskbarApps = TaskbarService.GetTaskbarPinnedApps();
        if (taskbarApps.Count == 0)
        {
            System.Windows.MessageBox.Show(
                this,
                "No pinned applications were found in your Windows Taskbar folder.",
                "Import from Taskbar",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var choice = System.Windows.MessageBox.Show(
            this,
            $"Found {taskbarApps.Count} pinned app(s) on your Windows Taskbar.\n\n" +
            "Yes = Replace current Dock pinned apps\n" +
            "No = Add only missing apps\n" +
            "Cancel = Do nothing",
            "Import from Taskbar",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (choice == MessageBoxResult.Cancel)
            return;

        if (choice == MessageBoxResult.Yes)
        {
            _config.PinnedApps = taskbarApps;
        }
        else
        {
            foreach (var app in taskbarApps)
            {
                bool exists = _config.PinnedApps.Any(p =>
                    !p.IsSeparator &&
                    string.Equals(p.ExecutablePath, app.ExecutablePath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.Arguments ?? string.Empty, app.Arguments ?? string.Empty, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                    _config.PinnedApps.Add(app);
            }
        }

        RefreshPinnedList(_config.PinnedApps.Count > 0 ? 0 : -1);
        SaveAndNotify();
    }

    private void AddSeparator_Click(object sender, RoutedEventArgs e)
    {
        var separator = new PinnedAppConfig
        {
            Name = "─── Separator ───",
            IsSeparator = true
        };

        int idx = PinnedListBox.SelectedIndex;
        int insertAt = (idx >= 0 && idx < _config.PinnedApps.Count) ? idx + 1 : _config.PinnedApps.Count;
        _config.PinnedApps.Insert(insertAt, separator);

        RefreshPinnedList(insertAt);
        SaveAndNotify();
    }

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*",
            Title = "Select Application to Pin to OurDock"
        };

        if (dialog.ShowDialog() != true) return;

        var (targetPath, args, name) = ShortcutResolver.Resolve(dialog.FileName);
        if (_config.PinnedApps.Any(p => string.Equals(p.ExecutablePath, targetPath, StringComparison.OrdinalIgnoreCase)))
            return;

        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = name,
            ExecutablePath = targetPath,
            Arguments = args
        });

        RefreshPinnedList(_config.PinnedApps.Count - 1);
        SaveAndNotify();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx <= 0) return;

        (_config.PinnedApps[idx - 1], _config.PinnedApps[idx]) = (_config.PinnedApps[idx], _config.PinnedApps[idx - 1]);
        RefreshPinnedList(idx - 1);
        SaveAndNotify();
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count - 1) return;

        (_config.PinnedApps[idx + 1], _config.PinnedApps[idx]) = (_config.PinnedApps[idx], _config.PinnedApps[idx + 1]);
        RefreshPinnedList(idx + 1);
        SaveAndNotify();
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count) return;

        _config.PinnedApps.RemoveAt(idx);
        RefreshPinnedList(Math.Min(idx, _config.PinnedApps.Count - 1));
        SaveAndNotify();
    }

    private void ShowEndTaskCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowEndTaskInMenu = ShowEndTaskCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowStartButtonCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowStartButton = ShowStartButtonCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowTopBarCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowTopBar = ShowTopBarCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowBadgesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowNotificationBadges = ShowBadgesCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowRecycleBinCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowRecycleBin = ShowRecycleBinCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void HideTaskbarCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.HideWindowsTaskbar = HideTaskbarCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void LockDraggingCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.LockIconDragging = LockDraggingCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void BounceAttentionCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.BounceIconOnAttention = BounceAttentionCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void RunAtStartupCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        bool enabled = RunAtStartupCheckBox.IsChecked == true;
        _config.RunAtStartup = enabled;
        StartupService.SetEnabled(enabled);
        SaveAndNotify();
    }

    private static string? PickImageFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images & Icons (*.png;*.jpg;*.jpeg;*.ico;*.bmp)|*.png;*.jpg;*.jpeg;*.ico;*.bmp",
            Title = title
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void BrowseAppLogo_Click(object sender, RoutedEventArgs e)
    {
        var path = PickImageFile("Select Custom OurDock App / Tray Logo");
        if (path is null) return;
        _config.CustomAppLogoPath = path;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ResetAppLogo_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomAppLogoPath = string.Empty;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void BrowseStartLogo_Click(object sender, RoutedEventArgs e)
    {
        var path = PickImageFile("Select Custom Windows Start Button Logo");
        if (path is null) return;
        _config.CustomStartLogoPath = path;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ResetStartLogo_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomStartLogoPath = string.Empty;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ChangeAppIcon_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count) return;

        var path = PickImageFile($"Select Custom Icon for {_config.PinnedApps[idx].Name}");
        if (path is null) return;

        _config.PinnedApps[idx].CustomIconPath = path;
        SaveAndNotify();
    }

    private void ExportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "OurDock Config (*.json)|*.json",
            FileName = "ourdock-config.json",
            Title = "Export OurDock Preferences"
        };
        if (dialog.ShowDialog() != true) return;

        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(dialog.FileName, json);
    }

    private void ImportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "OurDock Config (*.json)|*.json",
            Title = "Import OurDock Preferences"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var json = File.ReadAllText(dialog.FileName);
            var imported = JsonSerializer.Deserialize<DockConfig>(json);
            if (imported is null) return;

            _config.AutoHideMode = imported.AutoHideMode;
            _config.IconSize = imported.IconSize;
            _config.DockOpacity = imported.DockOpacity;
            _config.BottomOffset = imported.BottomOffset;
            _config.ShowEndTaskInMenu = imported.ShowEndTaskInMenu;
            _config.ShowStartButton = imported.ShowStartButton;
            _config.ShowTopBar = imported.ShowTopBar;
            _config.TopBarStyle = imported.TopBarStyle;
            _config.TopBarHeight = imported.TopBarHeight;
            _config.LockIconDragging = imported.LockIconDragging;
            _config.RunAtStartup = imported.RunAtStartup;
            _config.HideWindowsTaskbar = imported.HideWindowsTaskbar;
            _config.ShowNotificationBadges = imported.ShowNotificationBadges;
            _config.ShowRecycleBin = imported.ShowRecycleBin;
            _config.CustomAppLogoPath = imported.CustomAppLogoPath;
            _config.CustomStartLogoPath = imported.CustomStartLogoPath;
            _config.AnimationStyle = imported.AnimationStyle;
            _config.Position = imported.Position;
            _config.MultiDisplayMode = imported.MultiDisplayMode;
            _config.MultiDisplayAppsMode = imported.MultiDisplayAppsMode;
            _config.MultiDisplayPinnedAppsMode = imported.MultiDisplayPinnedAppsMode;
            _config.BackdropStyle = imported.BackdropStyle;
            _config.DockSkin = imported.DockSkin;
            _config.AccentColor = imported.AccentColor;
            AccentService.Apply(_config.AccentColor);
            _config.TopBarTheme = imported.TopBarTheme;
            _config.TopBarClockPosition = imported.TopBarClockPosition;
            _config.TopBarMediaPosition = imported.TopBarMediaPosition;
            _config.TopBarWidgetZones = imported.TopBarWidgetZones is not null
                ? new Dictionary<string, TopBarWidgetZone>(imported.TopBarWidgetZones, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase);
            _config.TopBarClockFormat = imported.TopBarClockFormat;
            _config.CustomClockFormat = imported.CustomClockFormat;
            _config.TopBarRightOrder = TopBarWidgetOrderHelper.Normalize(imported.TopBarRightOrder);
            _config.TopBarHiddenWidgets = imported.TopBarHiddenWidgets ?? [];
            _config.PinnedApps = imported.PinnedApps ?? [];

            StartupService.SetEnabled(_config.RunAtStartup);

            _isInitializing = true;
            LoadValues();
            _isInitializing = false;
            ApplyCategoryAndSearch();
            SaveAndNotify();
        }
        catch (Exception ex)
        {
            LogService.Error("Settings", "Import configuration failed", ex);
            System.Windows.MessageBox.Show("Invalid OurDock configuration file.", "Import Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NotifyAppearanceOnly()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
        (_onAppearanceChanged ?? _onConfigChanged)();
    }

    private void FlushPendingSave()
    {
        if (!_saveDebounceTimer.IsEnabled) return;
        _saveDebounceTimer.Stop();
        ConfigManager.Save(_config);
    }

    private void SaveAndNotify()
    {
        _saveDebounceTimer.Stop();
        ConfigManager.Save(_config);
        _onConfigChanged();
    }

    private void OnLogWritten()
    {
        Dispatcher.BeginInvoke(RefreshDiagnosticsView);
    }

    private void RefreshDiagnosticsView()
    {
        var (errors, warnings) = LogService.GetSessionCounts();
        LogSummaryText.Text = $"Errors: {errors} • Warnings: {warnings}";

        string levelTag = (LogLevelFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ALL";
        string search = LogSearchBox.Text.Trim();

        var lines = LogService.ReadLines(400);
        IEnumerable<string> filtered = lines;
        if (!string.Equals(levelTag, "ALL", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(l => l.Contains($"[{levelTag}]", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(search))
            filtered = filtered.Where(l => l.Contains(search, StringComparison.OrdinalIgnoreCase));

        LogViewerBox.Text = string.Join(Environment.NewLine, filtered);
        LogViewerBox.ScrollToEnd();
    }

    private void DebugLogCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.EnableDebugLogging = DebugLogCheck.IsChecked == true;
        LogService.VerboseEnabled = _config.EnableDebugLogging;
        LogService.Info("Settings", $"Verbose/Debug logging {(_config.EnableDebugLogging ? "enabled" : "disabled")}");
        SaveAndNotify();
    }

    private void LogFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshDiagnosticsView();
    }

    private void LogSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshDiagnosticsView();
    }

    private void RefreshLogs_Click(object sender, RoutedEventArgs e) => RefreshDiagnosticsView();

    private void CopyLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string header = $"OurDock Diagnostics ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) | OS={Environment.OSVersion}";
            System.Windows.Clipboard.SetText(header + Environment.NewLine + LogViewerBox.Text);
        }
        catch (Exception ex)
        {
            LogService.Warn("Settings", "CopyLogs_Click failed", ex);
        }
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e) => LogService.OpenLogFolder();

    private void CleanIconStyleCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.CleanIconStyle = CleanIconStyleCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        LogService.ClearLogs();
        RefreshDiagnosticsView();
    }

    private void LoadWallpaperSection()
    {
        var pos = WallpaperService.GetPosition();
        _isInitializing = true;
        foreach (var obj in WallpaperFitCombo.Items)
        {
            if (obj is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int tagVal) && tagVal == (int)pos)
            {
                WallpaperFitCombo.SelectedItem = item;
                break;
            }
        }
        _isInitializing = false;

        MonitorWallpapersPanel.Children.Clear();
        var monitors = WallpaperService.GetMonitors();
        if (monitors.Count == 0)
        {
            MonitorWallpapersPanel.Children.Add(new TextBlock
            {
                Text = "No active displays detected.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x93, 0xA4))
            });
            return;
        }

        foreach (var mon in monitors)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var row = new DockPanel();

            var thumbBorder = new Border
            {
                Width = 76,
                Height = 44,
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x15, 0x1C)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var thumb = WallpaperService.LoadThumbnail(mon.WallpaperPath);
            if (thumb is not null)
            {
                thumbBorder.Child = new System.Windows.Controls.Image
                {
                    Source = thumb,
                    Stretch = System.Windows.Media.Stretch.UniformToFill
                };
            }
            DockPanel.SetDock(thumbBorder, Dock.Left);
            row.Children.Add(thumbBorder);

            string capturedId = mon.MonitorId;
            var changeBtn = new Button
            {
                Content = "Change...",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            changeBtn.Click += (_, _) =>
            {
                if (BrowseWallpaperFile() is { } file && WallpaperService.SetWallpaper(capturedId, file))
                {
                    RecordRecentWallpaper(file);
                    LoadWallpaperSection();
                }
            };
            DockPanel.SetDock(changeBtn, Dock.Right);
            row.Children.Add(changeBtn);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = $"{mon.DisplayName}  •  {mon.Resolution}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA))
            });
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(mon.WallpaperPath)
                    ? "No wallpaper set"
                    : System.IO.Path.GetFileName(mon.WallpaperPath),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x93, 0xA4)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = mon.WallpaperPath,
                Margin = new Thickness(0, 2, 0, 0)
            });
            row.Children.Add(info);

            card.Child = row;
            MonitorWallpapersPanel.Children.Add(card);
        }

        foreach (var mon in monitors)
        {
            if (!string.IsNullOrWhiteSpace(mon.WallpaperPath) &&
                System.IO.File.Exists(mon.WallpaperPath) &&
                !_config.RecentWallpapers.Any(r => string.Equals(r, mon.WallpaperPath, StringComparison.OrdinalIgnoreCase)))
            {
                _config.RecentWallpapers.Add(mon.WallpaperPath);
            }
        }
        RenderRecentWallpapers(monitors);
    }

    private void RecordRecentWallpaper(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path)) return;
        _config.RecentWallpapers.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
        _config.RecentWallpapers.Insert(0, path);
        if (_config.RecentWallpapers.Count > 12)
            _config.RecentWallpapers.RemoveRange(12, _config.RecentWallpapers.Count - 12);
        ConfigManager.Save(_config);
    }

    private void RenderRecentWallpapers(List<MonitorWallpaperInfo> monitors)
    {
        RecentWallpapersPanel.Children.Clear();
        _config.RecentWallpapers.RemoveAll(p => string.IsNullOrWhiteSpace(p) || !System.IO.File.Exists(p));

        ClearRecentWallpapersBtn.IsEnabled = _config.RecentWallpapers.Count > 0;

        if (_config.RecentWallpapers.Count == 0)
        {
            RecentWallpapersPanel.Children.Add(new TextBlock
            {
                Text = "No recent wallpapers yet.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x93, 0xA4))
            });
            return;
        }

        foreach (string wpPath in _config.RecentWallpapers)
        {
            string capturedPath = wpPath;
            var tile = new Border
            {
                Width = 118,
                Height = 68,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x15, 0x1C)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{System.IO.Path.GetFileName(capturedPath)}\nClick to apply to a display"
            };

            var grid = new Grid();
            var thumb = WallpaperService.LoadThumbnail(capturedPath, 200);
            if (thumb is not null)
            {
                grid.Children.Add(new System.Windows.Controls.Image
                {
                    Source = thumb,
                    Stretch = System.Windows.Media.Stretch.UniformToFill
                });
            }

            grid.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(0xA8, 0x0E, 0x10, 0x16)),
                Padding = new Thickness(6, 3, 6, 3),
                Child = new TextBlock
                {
                    Text = System.IO.Path.GetFileName(capturedPath),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            });

            tile.Child = grid;
            tile.MouseEnter += (_, _) => tile.BorderBrush = OurDock.Services.AccentService.PrimaryBrush;
            tile.MouseLeave += (_, _) => tile.BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
            tile.MouseLeftButtonUp += (_, _) => ShowRecentWallpaperMenu(capturedPath, monitors);
            RecentWallpapersPanel.Children.Add(tile);
        }
    }

    private void ShowRecentWallpaperMenu(string wpPath, List<MonitorWallpaperInfo> monitors)
    {
        var menu = new DockMenuWindow();
        foreach (var mon in monitors)
        {
            string monId = mon.MonitorId;
            menu.AddItem($"Apply to {mon.DisplayName} ({mon.Resolution})", () =>
            {
                if (WallpaperService.SetWallpaper(monId, wpPath))
                {
                    RecordRecentWallpaper(wpPath);
                    LoadWallpaperSection();
                }
            });
        }
        if (monitors.Count > 1)
        {
            menu.AddItem("Apply to All Displays", () =>
            {
                if (WallpaperService.SetWallpaper(null, wpPath))
                {
                    RecordRecentWallpaper(wpPath);
                    LoadWallpaperSection();
                }
            });
        }
        menu.AddSeparator();
        menu.AddItem("Remove from Recent", () =>
        {
            _config.RecentWallpapers.RemoveAll(r => string.Equals(r, wpPath, StringComparison.OrdinalIgnoreCase));
            ConfigManager.Save(_config);
            LoadWallpaperSection();
        }, isDestructive: true);
        menu.ShowAtCursor(showBottomCaret: false);
    }

    private void ClearRecentWallpapers_Click(object sender, RoutedEventArgs e)
    {
        _config.RecentWallpapers.Clear();
        ConfigManager.Save(_config);
        LoadWallpaperSection();
    }

    private static string? BrowseWallpaperFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Wallpaper Image",
            Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All Files|*.*"
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void WallpaperFitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (WallpaperFitCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            WallpaperService.SetPosition((DesktopWallpaperPosition)val);
        }
    }

    private void BrowseAllWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (BrowseWallpaperFile() is { } file && WallpaperService.SetWallpaper(null, file))
        {
            RecordRecentWallpaper(file);
            LoadWallpaperSection();
        }
    }

    private void RefreshWallpapers_Click(object sender, RoutedEventArgs e) => LoadWallpaperSection();

    private void NewPresetNameBox_TextChanged(object sender, TextChangedEventArgs e)
        => NewPresetPlaceholder.Visibility = string.IsNullOrEmpty(NewPresetNameBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private LayoutPreset CaptureCurrentPreset(string name) => new()
    {
        Name = name,
        ShowTopBar = _config.ShowTopBar,
        TopBarStyle = _config.TopBarStyle,
        TopBarHeight = _config.TopBarHeight,
        TopBarTheme = _config.TopBarTheme,
        AutoHideMode = _config.AutoHideMode,
        Position = _config.Position,
        DockSkin = _config.DockSkin,
        BackdropStyle = _config.BackdropStyle,
        AccentColor = _config.AccentColor,
        IconSize = _config.IconSize,
        TopBarClockPosition = _config.TopBarClockPosition,
        TopBarMediaPosition = _config.TopBarMediaPosition,
        TopBarRightOrder = [.. _config.TopBarRightOrder],
        TopBarHiddenWidgets = [.. _config.TopBarHiddenWidgets],
        TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(_config.TopBarWidgetZones, StringComparer.OrdinalIgnoreCase)
    };

    private void ApplyLayoutPreset(LayoutPreset preset)
    {
        _config.ShowTopBar = preset.ShowTopBar;
        _config.TopBarStyle = preset.TopBarStyle;
        _config.TopBarHeight = preset.TopBarHeight;
        _config.TopBarTheme = preset.TopBarTheme;
        _config.AutoHideMode = preset.AutoHideMode;
        _config.Position = preset.Position;
        _config.DockSkin = preset.DockSkin;
        _config.BackdropStyle = preset.BackdropStyle;
        _config.AccentColor = preset.AccentColor;
        _config.IconSize = preset.IconSize;
        _config.TopBarClockPosition = preset.TopBarClockPosition;
        _config.TopBarMediaPosition = preset.TopBarMediaPosition;
        if (preset.TopBarRightOrder is { Count: > 0 })
            _config.TopBarRightOrder = [.. preset.TopBarRightOrder];
        _config.TopBarHiddenWidgets = preset.TopBarHiddenWidgets is not null ? [.. preset.TopBarHiddenWidgets] : [];
        _config.TopBarWidgetZones = preset.TopBarWidgetZones is not null
            ? new Dictionary<string, TopBarWidgetZone>(preset.TopBarWidgetZones, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase);

        _isInitializing = true;
        LoadValues();
        _isInitializing = false;
        LogService.Info("Settings", $"Applied layout profile '{preset.Name}'");
        SaveAndNotify();
    }

    private void ApplyBuiltinDefault_Click(object sender, RoutedEventArgs e)
    {
        ApplyLayoutPreset(new LayoutPreset
        {
            Name = "Default Floating",
            ShowTopBar = true,
            TopBarStyle = TopBarStyle.FloatingIslands,
            TopBarHeight = 33,
            TopBarTheme = TopBarTheme.Transparent,
            AutoHideMode = AutoHideMode.FullscreenOnly,
            Position = DockPosition.Bottom,
            DockSkin = DockSkin.DarkGlass,
            BackdropStyle = BackdropStyle.Acrylic,
            AccentColor = AccentColor.Blue,
            IconSize = 40,
            TopBarClockPosition = TopBarClockPosition.Center,
            TopBarMediaPosition = TopBarMediaPosition.Center,
            TopBarRightOrder = [.. TopBarWidgetOrderHelper.DefaultOrder],
            TopBarHiddenWidgets = [],
            TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase)
            {
                ["Clock"] = TopBarWidgetZone.Center,
                ["Spotlight"] = TopBarWidgetZone.Center,
                ["SystemStats"] = TopBarWidgetZone.Right,
                ["Profile"] = TopBarWidgetZone.Left
            }
        });
    }

    private void ApplyBuiltinMinimal_Click(object sender, RoutedEventArgs e)
    {
        ApplyLayoutPreset(new LayoutPreset
        {
            Name = "Minimal Clean",
            ShowTopBar = true,
            TopBarStyle = TopBarStyle.FloatingIslands,
            TopBarHeight = 30,
            TopBarTheme = TopBarTheme.Transparent,
            AutoHideMode = AutoHideMode.FullscreenOrMaximized,
            Position = DockPosition.Bottom,
            DockSkin = DockSkin.DarkGlass,
            BackdropStyle = BackdropStyle.Acrylic,
            AccentColor = AccentColor.Blue,
            IconSize = 36,
            TopBarClockPosition = TopBarClockPosition.Center,
            TopBarMediaPosition = TopBarMediaPosition.Right,
            TopBarRightOrder = [.. TopBarWidgetOrderHelper.DefaultOrder],
            TopBarHiddenWidgets = ["SystemStats", "Spotlight", "Profile"],
            TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase)
            {
                ["Clock"] = TopBarWidgetZone.Center
            }
        });
    }

    private void ApplyBuiltinWork_Click(object sender, RoutedEventArgs e)
    {
        ApplyLayoutPreset(new LayoutPreset
        {
            Name = "Full-Width Work",
            ShowTopBar = true,
            TopBarStyle = TopBarStyle.FullWidth,
            TopBarHeight = 33,
            TopBarTheme = TopBarTheme.Dark,
            AutoHideMode = AutoHideMode.Never,
            Position = DockPosition.Bottom,
            DockSkin = DockSkin.DarkGlass,
            BackdropStyle = BackdropStyle.Mica,
            AccentColor = AccentColor.Blue,
            IconSize = 38,
            TopBarClockPosition = TopBarClockPosition.Right,
            TopBarMediaPosition = TopBarMediaPosition.Center,
            TopBarRightOrder = [.. TopBarWidgetOrderHelper.DefaultOrder],
            TopBarHiddenWidgets = [],
            TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase)
            {
                ["Media"] = TopBarWidgetZone.Center,
                ["Clock"] = TopBarWidgetZone.Right,
                ["SystemStats"] = TopBarWidgetZone.Right,
                ["Profile"] = TopBarWidgetZone.Left
            }
        });
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        string name = NewPresetNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = $"Profile {_config.LayoutPresets.Count + 1}";

        _config.LayoutPresets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        _config.LayoutPresets.Add(CaptureCurrentPreset(name));
        NewPresetNameBox.Clear();
        ConfigManager.Save(_config);
        RefreshCustomPresets();
    }

    private void RefreshCustomPresets()
    {
        CustomPresetsPanel.Children.Clear();
        if (_config.LayoutPresets.Count == 0)
        {
            CustomPresetsPanel.Children.Add(new TextBlock
            {
                Text = "No custom profiles saved yet.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x93, 0xA4))
            });
            return;
        }

        foreach (var preset in _config.LayoutPresets.ToList())
        {
            var captured = preset;
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var dp = new DockPanel();
            var btns = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var applyBtn = new Button { Content = "Apply", Margin = new Thickness(0, 0, 6, 0) };
            applyBtn.Click += (_, _) => ApplyLayoutPreset(captured);

            var delBtn = new Button
            {
                Content = "Delete",
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x23, 0x28)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0x33, 0x3A))
            };
            delBtn.Click += (_, _) =>
            {
                _config.LayoutPresets.RemoveAll(p => string.Equals(p.Name, captured.Name, StringComparison.OrdinalIgnoreCase));
                ConfigManager.Save(_config);
                RefreshCustomPresets();
            };

            btns.Children.Add(applyBtn);
            btns.Children.Add(delBtn);
            DockPanel.SetDock(btns, Dock.Right);
            dp.Children.Add(btns);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = captured.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA))
            });
            info.Children.Add(new TextBlock
            {
                Text = $"{captured.TopBarStyle} • {captured.DockSkin} • {captured.Position}",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x93, 0xA4))
            });
            dp.Children.Add(info);

            row.Child = dp;
            CustomPresetsPanel.Children.Add(row);
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub Releases...";
        OpenReleaseBtn.Visibility = Visibility.Collapsed;

        var res = await UpdateCheckerService.CheckForUpdatesAsync();
        _latestReleaseUrl = res.ReleaseUrl;
        UpdateStatusText.Text = res.Message;
        OpenReleaseBtn.Visibility = res.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
        CheckUpdatesBtn.IsEnabled = true;
    }

    private void OpenRelease_Click(object sender, RoutedEventArgs e)
        => UpdateCheckerService.OpenUrl(_latestReleaseUrl);

    private void OpenGitHub_Click(object sender, RoutedEventArgs e)
        => UpdateCheckerService.OpenUrl(UpdateCheckerService.RepoUrl);

    private void TintFromWallpaper_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.TintFromWallpaper = TintFromWallpaperCheckBox.IsChecked == true;
        AccentService.ApplyFromConfig(_config);
        UpdateSidebarHighlights(!string.IsNullOrEmpty(SearchBox.Text));
        RenderSkinCards();
        RenderTopBarStyleCards();
        SaveAndNotify();
    }

    private void UiFontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (UiFontCombo.SelectedItem is string fontName && !string.IsNullOrWhiteSpace(fontName))
        {
            ApplyCustomFont(fontName);
        }
    }

    private void UiFontCombo_KeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_isInitializing || e.Key != Key.Enter) return;
        string fontName = UiFontCombo.Text.Trim();
        if (!string.IsNullOrWhiteSpace(fontName))
            ApplyCustomFont(fontName);
    }

    private void ApplyCustomFont(string fontName)
    {
        try
        {
            _config.UiFontFamily = fontName;
            FontFamily = new System.Windows.Media.FontFamily(fontName);
            SaveAndNotify();
        }
        catch (Exception ex)
        {
            LogService.Warn("Settings", $"Invalid font '{fontName}'", ex);
        }
    }

    private void UiFontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        double fs = Math.Clamp(UiFontSizeSlider.Value, 10, 16);
        _config.UiFontSize = fs;
        UiFontSizeValueText.Text = $"{fs:0.#} px";
        FontSize = fs;
        NotifyAppearanceOnly();
    }

    private void RenderTopBarStyleCards()
    {
        TopBarStyleCardsPanel.Children.Clear();
        (TopBarStyle Style, string Label)[] styles =
        [
            (TopBarStyle.FullWidth, "Full-Width"),
            (TopBarStyle.FloatingIslands, "Floating Islands"),
            (TopBarStyle.Notch, "Notch Bar"),
            (TopBarStyle.CornerWings, "Corner Wings")
        ];

        foreach (var (style, label) in styles)
        {
            bool selected = _config.TopBarStyle == style;
            var card = new Border
            {
                Width = 132,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x24)),
                BorderBrush = selected ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(selected ? 1.8 : 1.0),
                Padding = new Thickness(8, 8, 8, 7),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var stack = new StackPanel();
            var preview = new Border
            {
                Height = 24,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(0x0D, 0x10, 0x17)),
                Padding = new Thickness(4, 3, 4, 3),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var barGrid = new Grid();
            if (style == TopBarStyle.FullWidth)
            {
                barGrid.Children.Add(new Border
                {
                    Height = 8,
                    VerticalAlignment = VerticalAlignment.Top,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x28, 0x30, 0x42))
                });
            }
            else if (style == TopBarStyle.FloatingIslands)
            {
                barGrid.Children.Add(new Border { Width = 28, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x28, 0x30, 0x42)) });
                barGrid.Children.Add(new Border { Width = 26, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Background = AccentService.PrimaryBrush });
                barGrid.Children.Add(new Border { Width = 34, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x28, 0x30, 0x42)) });
            }
            else if (style == TopBarStyle.Notch)
            {
                barGrid.Children.Add(new Border { Width = 44, Height = 10, CornerRadius = new CornerRadius(0, 0, 6, 6), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromRgb(0x05, 0x06, 0x09)), BorderBrush = AccentService.PrimaryBrush, BorderThickness = new Thickness(0, 0, 0, 1) });
            }
            else
            {
                barGrid.Children.Add(new Border { Width = 36, Height = 10, CornerRadius = new CornerRadius(0, 0, 8, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x28, 0x30, 0x42)) });
                barGrid.Children.Add(new Border { Width = 36, Height = 10, CornerRadius = new CornerRadius(0, 0, 0, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Background = AccentService.PrimaryBrush });
            }
            preview.Child = barGrid;
            stack.Children.Add(preview);

            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });

            card.Child = stack;
            var captured = style;
            card.MouseLeftButtonUp += (_, _) =>
            {
                _config.TopBarStyle = captured;
                if (captured == TopBarStyle.FullWidth)
                {
                    _config.TopBarHeight = 33;
                    _isInitializing = true;
                    TopBarHeightSlider.Value = 33;
                    _isInitializing = false;
                    UpdateValueLabels();
                }
                _isInitializing = true;
                TopBarStyleCombo.SelectedIndex = (int)captured;
                _isInitializing = false;
                RenderTopBarStyleCards();
                LogService.Info("Settings", $"TopBarStyle changed to {_config.TopBarStyle}");
                SaveAndNotify();
            };
            TopBarStyleCardsPanel.Children.Add(card);
        }
    }

    private void RenderSkinCards()
    {
        SkinCardsPanel.Children.Clear();
        (DockSkin Skin, string Name)[] skins =
        [
            (DockSkin.DarkGlass, "Dark Glass"),
            (DockSkin.LightFrosted, "Light Frosted"),
            (DockSkin.MidnightOLED, "Midnight OLED"),
            (DockSkin.OceanBlue, "Ocean Blue"),
            (DockSkin.NordFrost, "Nord Frost"),
            (DockSkin.CyberNeon, "Cyber Neon"),
            (DockSkin.EmeraldForest, "Emerald Forest"),
            (DockSkin.SunsetAmber, "Sunset Amber"),
            (DockSkin.SakuraRose, "Sakura Rose"),
            (DockSkin.CatppuccinMocha, "Catppuccin Mocha"),
            (DockSkin.Dracula, "Dracula"),
            (DockSkin.SolarizedDark, "Solarized Dark"),
            (DockSkin.Transparent, "Transparent"),
            (DockSkin.DarkMode, "Dark Mode"),
            (DockSkin.LightMode, "Light Mode"),
            (DockSkin.Cyberpunk, "Cyberpunk")
        ];

        foreach (var (skin, name) in skins)
        {
            var pal = DockSkinService.GetPalette(skin);
            bool isLight = DockSkinService.IsLightSkin(skin);
            bool selected = _config.DockSkin == skin;

            var card = new Border
            {
                Width = 128,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(pal.PillBaseColor),
                BorderBrush = selected ? AccentService.PrimaryBrush : new SolidColorBrush(pal.PillBorderColor),
                BorderThickness = new Thickness(selected ? 2.0 : 1.0),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var stack = new StackPanel();
            var dotsRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var dots = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dots.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(pal.ActiveDotColor), Margin = new Thickness(0, 0, 4, 0) });
            dots.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(pal.RunningDotColor), Margin = new Thickness(0, 0, 4, 0) });
            dots.Children.Add(new Border { Width = 28, Height = 5, CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(pal.TileBackgroundColor), VerticalAlignment = VerticalAlignment.Center });
            dotsRow.Children.Add(dots);
            stack.Children.Add(dotsRow);

            stack.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 11,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            card.Child = stack;
            var captured = skin;
            card.MouseLeftButtonUp += (_, _) =>
            {
                _config.DockSkin = captured;
                _isInitializing = true;
                DockSkinCombo.SelectedIndex = (int)captured;
                _isInitializing = false;
                RenderSkinCards();
                SaveAndNotify();
            };
            SkinCardsPanel.Children.Add(card);
        }
    }
}
