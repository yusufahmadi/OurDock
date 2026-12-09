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
        SystemTrayCombo.SelectedIndex = (int)_config.SystemTrayMode;
        PositionCombo.SelectedIndex = (int)_config.Position;
        MultiDisplayCombo.SelectedIndex = (int)_config.MultiDisplayMode;
        MultiDisplayAppsCombo.SelectedIndex = Math.Clamp((int)_config.MultiDisplayAppsMode, 0, Math.Max(0, MultiDisplayAppsCombo.Items.Count - 1));
        MultiDisplayPinnedAppsCombo.SelectedIndex = Math.Clamp((int)_config.MultiDisplayPinnedAppsMode, 0, Math.Max(0, MultiDisplayPinnedAppsCombo.Items.Count - 1));
        UpdateMultiDisplayAppsVisibility();
        BackdropCombo.SelectedIndex = Math.Clamp((int)_config.BackdropStyle, 0, Math.Max(0, BackdropCombo.Items.Count - 1));
        DockSkinCombo.SelectedIndex = Math.Clamp((int)_config.DockSkin, 0, Math.Max(0, DockSkinCombo.Items.Count - 1));
        UpdateAccentSwatchSelection();
        TopBarStyleCombo.SelectedIndex = Math.Clamp((int)_config.TopBarStyle, 0, Math.Max(0, TopBarStyleCombo.Items.Count - 1));
        TopBarThemeCombo.SelectedIndex = (int)_config.TopBarTheme;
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
        HideTaskbarCheckBox.IsChecked = _config.HideWindowsTaskbar;
        LockDraggingCheckBox.IsChecked = _config.LockIconDragging;
        BounceAttentionCheckBox.IsChecked = _config.BounceIconOnAttention;
        RunAtStartupCheckBox.IsChecked = StartupService.IsEnabled();

        var hidden = new HashSet<string>(_config.TopBarHiddenWidgets ?? [], StringComparer.OrdinalIgnoreCase);
        WidgetMediaCheckBox.IsChecked = !hidden.Contains("Media");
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

        Button[] navButtons = [NavGeneral, NavDock, NavTopBar, NavTheme, NavDisplays, NavPinned, NavDiagnostics];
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

    private void SystemTrayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (SystemTrayCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.SystemTrayMode = (SystemTrayMode)val;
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
            ZoneMediaCombo, ZoneStatsCombo, ZoneBatteryCombo, ZoneWifiCombo,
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

    private void TopBarThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (TopBarThemeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarTheme = (TopBarTheme)val;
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
        AccentService.Apply(_config.AccentColor);
        UpdateAccentSwatchSelection();
        UpdateSidebarHighlights(!string.IsNullOrEmpty(SearchBox.Text));

        _saveDebounceTimer.Stop();
        ConfigManager.Save(_config);
        (_onAppearanceChanged ?? _onConfigChanged)();
    }

    private void UpdateAccentSwatchSelection()
    {
        var selected = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
        selected.Freeze();

        foreach (Button swatch in new[] { AccentBlueBtn, AccentPurpleBtn, AccentEmeraldBtn, AccentCyanBtn, AccentRoseBtn, AccentAmberBtn })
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

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        LogService.ClearLogs();
        RefreshDiagnosticsView();
    }
}
