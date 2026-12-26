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
    private DispatcherTimer? _perfTimer;
    private TimeSpan _lastPerfCpuTime;
    private DateTime _lastPerfSampleUtc;
    private bool _isInitializing = true;
    private bool _isSavingFromSelf;
    private string _activeCategory = "General";
    private string _latestReleaseUrl = UpdateCheckerService.RepoUrl + "/releases";
    private UpdateCheckResult? _latestUpdateResult;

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
            SaveSelfConfig();
        };

        ConfigManager.Saved += OnExternalConfigSaved;
        Closing += (_, _) =>
        {
            ConfigManager.Saved -= OnExternalConfigSaved;
            FlushPendingSave();
        };

        LoadValues();
        _isInitializing = false;
        ApplyCategoryAndSearch();
    }

    private void SaveSelfConfig()
    {
        _isSavingFromSelf = true;
        try { ConfigManager.Save(_config); }
        finally { _isSavingFromSelf = false; }
    }

    private void OnExternalConfigSaved(DockConfig savedConfig)
    {
        if (_isSavingFromSelf || !IsLoaded) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_isInitializing) return;
            _isInitializing = true;
            try
            {
                LoadValues();
            }
            finally
            {
                _isInitializing = false;
            }
        });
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
        PopupTriggerModeCombo.SelectedIndex = Math.Clamp((int)_config.TopBarPopupTriggerMode, 0, Math.Max(0, PopupTriggerModeCombo.Items.Count - 1));
        MusicWidgetStyleCombo.SelectedIndex = Math.Clamp((int)_config.MusicWidgetStyle, 0, Math.Max(0, MusicWidgetStyleCombo.Items.Count - 1));
        MusicMarqueeModeCombo.SelectedIndex = Math.Clamp((int)_config.MusicMarqueeMode, 0, Math.Max(0, MusicMarqueeModeCombo.Items.Count - 1));
        SelectComboByTag(MusicVisualizerModeCombo, ((int)_config.MusicVisualizerMode).ToString());
        ShowMusicLyricsCheckBox.IsChecked = _config.ShowMusicLyrics;
        StatusPillModeCombo.SelectedIndex = Math.Clamp((int)_config.TopBarStatusPillMode, 0, Math.Max(0, StatusPillModeCombo.Items.Count - 1));
        SpotlightPinSourceCombo.SelectedIndex = Math.Clamp((int)_config.SpotlightPinSource, 0, Math.Max(0, SpotlightPinSourceCombo.Items.Count - 1));
        BuildSpotlightPinsList();
        ExternalVolumeOsdCheckBox.IsChecked = _config.ShowVolumeOsdOnExternalChange;
        ShowNotificationToastCheckBox.IsChecked = _config.ShowNotificationToastBanners;
        NotificationDndCheckBox.IsChecked = _config.NotificationDoNotDisturb;
        BuildMutedNotifAppsList();
        PowerSavingCheckBox.IsChecked = _config.EnablePowerSavingMode;
        TopBarWidgetsDisplayModeCombo.SelectedIndex = Math.Clamp((int)_config.TopBarWidgetsDisplayMode, 0, Math.Max(0, TopBarWidgetsDisplayModeCombo.Items.Count - 1));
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
        UseCustomStartMenuCheckBox.IsChecked = _config.UseCustomStartMenu;
        InterceptWindowsKeyCheckBox.IsChecked = _config.InterceptWindowsKey;
        StartMenuLayoutCombo.SelectedIndex = (int)_config.StartMenuLayoutMode;
        StartMenuViewModeCombo.SelectedIndex = (int)_config.StartMenuViewMode;
        StartMenuFolderStyleCombo.SelectedIndex = (int)_config.StartMenuFolderStyle;
        StartMenuGroupAlphaCheckBox.IsChecked = _config.StartMenuGroupByAlphabet;
        CompactColumnsSlider.Value = Math.Clamp(_config.StartMenuCompactColumns, 4, 10);
        FullscreenColumnsSlider.Value = Math.Clamp(_config.StartMenuFullscreenColumns, 7, 12);
        CompactColumnsValueText.Text = $"{(int)CompactColumnsSlider.Value} cols";
        FullscreenColumnsValueText.Text = $"{(int)FullscreenColumnsSlider.Value} cols";
        UpdateCustomStartMenuChildStates();
        BuildHiddenStartAppsList();
        ShowTopBarCheckBox.IsChecked = _config.ShowTopBar;
        ShowBadgesCheckBox.IsChecked = _config.ShowNotificationBadges;
        ShowRecycleBinCheckBox.IsChecked = _config.ShowRecycleBin;
        ShowPreferencesCheckBox.IsChecked = _config.ShowPreferencesInDock;
        CleanIconStyleCheckBox.IsChecked = _config.CleanIconStyle;
        HideTaskbarCheckBox.IsChecked = _config.HideWindowsTaskbar;
        LockDraggingCheckBox.IsChecked = _config.LockIconDragging;
        BounceAttentionCheckBox.IsChecked = _config.BounceIconOnAttention;
        RunAtStartupCheckBox.IsChecked = StartupService.IsEnabled();
        EnableDockRightClickCheckBox.IsChecked = _config.EnableDockRightClickMenu;
        EnableTopBarRightClickCheckBox.IsChecked = _config.EnableTopBarRightClickMenu;
        EnableTopBarPillRightClickCheckBox.IsChecked = _config.EnableTopBarPillRightClickMenu;
        EnableActiveAppMenuCheckBox.IsChecked = _config.EnableActiveAppClickMenu;
        CtxShowTaskbarCheckBox.IsChecked = _config.ContextMenuShowTaskbarToggle;
        CtxShowLockDraggingCheckBox.IsChecked = _config.ContextMenuShowLockDragging;
        CtxShowHideTopBarCheckBox.IsChecked = _config.ContextMenuShowHideTopBar;
        CtxShowResetOrderCheckBox.IsChecked = _config.ContextMenuShowResetWidgetOrder;
        CtxShowTaskManagerCheckBox.IsChecked = _config.ContextMenuShowTaskManager;
        CtxShowRestartCheckBox.IsChecked = _config.ContextMenuShowRestart;
        CtxShowQuitCheckBox.IsChecked = _config.ContextMenuShowQuit;
        UpdateContextMenuChildStates();

        _config.TopBarRightOrder = TopBarWidgetOrderHelper.Normalize(_config.TopBarRightOrder);
        BuildWidgetOrderRows();

        UpdateLogoLabels();
        UpdateValueLabels();
        RefreshPinnedList();

        DebugLogCheck.IsChecked = _config.EnableDebugLogging;
        LogPathText.Text = $"Log file: {LogService.LogFilePath}";
        AboutVersionText.Text = $"OurDock v{UpdateCheckerService.CurrentVersion}";
        AutoCheckUpdatesCheckBox.IsChecked = _config.AutoCheckForUpdates;
        TintFromWallpaperCheckBox.IsChecked = _config.TintFromWallpaper;
        PopupsMatchSkinCheckBox.IsChecked = _config.PopupsMatchSkin;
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
        LoadTelegramSettings();
        RefreshDiagnosticsView();
        _perfTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _perfTimer.Tick += (_, _) => UpdatePerfStats();
        UpdatePerfStats();
        _perfTimer.Start();
        LogService.LogWritten += OnLogWritten;
        TelegramBotService.StatusChanged -= OnTelegramStatusChanged;
        TelegramBotService.StatusChanged += OnTelegramStatusChanged;
        Closed += (_, _) =>
        {
            _perfTimer?.Stop();
            LogService.LogWritten -= OnLogWritten;
            TelegramBotService.StatusChanged -= OnTelegramStatusChanged;
        };
    }

    private readonly Dictionary<Border, string> _cardSearchIndex = [];
    private readonly Dictionary<TextBlock, string> _originalTextBlocks = [];

    private void ApplyCategoryAndSearch()
    {
        RestoreAllTextHighlights();

        string query = SearchBox.Text.Trim();
        bool isSearching = !string.IsNullOrEmpty(query);

        SearchPlaceholder.Visibility = isSearching ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchBtn.Visibility = isSearching ? Visibility.Visible : Visibility.Collapsed;

        SectionTitleText.Text = isSearching
            ? $"Search Results for \"{query}\""
            : _activeCategory switch
            {
                "General" => "General",
                "Dock" => "Dock",
                "TopBar" => "Top Bar & Clock",
                "TopBarWidgets" => "Top Bar Widgets",
                "Media" => "Media & Music",
                "Notifications" => "Notifications & OSD",
                "Spotlight" => "Spotlight",
                "Theme" => "Theme & Style",
                "Displays" => "Displays",
                "Wallpaper" => "Wallpaper",
                "PinnedApps" => "Apps & Logos",
                "ContextMenus" => "Context Menus",
                "Telegram" => "Telegram Remote",
                "Diagnostics" => "Diagnostics & Logs",
                _ => "Preferences"
            };

        UpdateSidebarHighlights(isSearching);

        string[] tokens = isSearching
            ? query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [];

        int visibleCount = 0;
        foreach (var child in CardsHost.Children)
        {
            if (child is not Border card) continue;
            string tag = card.Tag?.ToString() ?? string.Empty;
            var parts = tag.Split('|', 2);
            string cardCategory = parts.Length > 0 ? parts[0] : string.Empty;

            bool match;
            if (isSearching)
            {
                if (!_cardSearchIndex.TryGetValue(card, out string? indexed))
                {
                    indexed = BuildCardSearchText(card, tag);
                    _cardSearchIndex[card] = indexed;
                }
                match = tokens.All(t => indexed.Contains(t, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                match = string.Equals(cardCategory, _activeCategory, StringComparison.OrdinalIgnoreCase);
            }

            card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            UpdateSearchCategoryBadge(card, cardCategory, isSearching && match);
            if (match)
            {
                visibleCount++;
                if (isSearching && tokens.Length > 0)
                    HighlightCardTextMatches(card, tokens);
            }
        }

        NoSearchResultsText.Visibility = (isSearching && visibleCount == 0)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static string GetCategoryDisplayName(string category) => category switch
    {
        "General" => "GENERAL",
        "Dock" => "DOCK",
        "TopBar" => "TOP BAR & CLOCK",
        "TopBarWidgets" => "TOP BAR WIDGETS",
        "Media" => "MEDIA & MUSIC",
        "Notifications" => "NOTIFICATIONS & OSD",
        "Spotlight" => "SPOTLIGHT",
        "Theme" => "THEME & STYLE",
        "Displays" => "DISPLAYS",
        "Wallpaper" => "WALLPAPER",
        "PinnedApps" => "APPS & LOGOS",
        "ContextMenus" => "CONTEXT MENUS",
        "Telegram" => "TELEGRAM REMOTE",
        "Diagnostics" => "DIAGNOSTICS & LOGS",
        _ => category.ToUpperInvariant()
    };

    private static void UpdateSearchCategoryBadge(Border card, string category, bool show)
    {
        if (card.Child is not StackPanel sp) return;
        var existing = sp.Children.OfType<Border>().FirstOrDefault(b => string.Equals(b.Tag as string, "SearchCatBadge", StringComparison.Ordinal));
        if (!show)
        {
            if (existing is not null)
                existing.Visibility = Visibility.Collapsed;
            return;
        }

        if (existing is null)
        {
            existing = new Border
            {
                Tag = "SearchCatBadge",
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock
                {
                    Text = GetCategoryDisplayName(category),
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB8, 0xC0, 0xCE))
                }
            };
            sp.Children.Insert(0, existing);
        }
        else
        {
            existing.Visibility = Visibility.Visible;
        }
    }

    private void RestoreAllTextHighlights()
    {
        foreach (var (tb, original) in _originalTextBlocks)
        {
            tb.Inlines.Clear();
            tb.Text = original;
        }
        _originalTextBlocks.Clear();
    }

    private void HighlightCardTextMatches(DependencyObject obj, string[] tokens)
    {
        if (obj is FrameworkElement fe && string.Equals(fe.Tag as string, "SearchCatBadge", StringComparison.Ordinal))
            return;

        if (obj is TextBlock tb)
        {
            // Skip dynamic value labels (e.g. "33 px", "28 px")
            if (!string.IsNullOrEmpty(tb.Name))
                return;

            string text = tb.Text;
            if (!string.IsNullOrWhiteSpace(text) && tokens.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                _originalTextBlocks[tb] = text;
                ApplyTextRunsWithHighlight(tb, text, tokens);
            }
            return;
        }

        foreach (object child in LogicalTreeHelper.GetChildren(obj))
        {
            if (child is DependencyObject dep)
                HighlightCardTextMatches(dep, tokens);
        }
    }

    private static void ApplyTextRunsWithHighlight(TextBlock tb, string text, string[] tokens)
    {
        var ranges = new List<(int Start, int Length)>();
        foreach (string token in tokens)
        {
            int pos = 0;
            while (pos < text.Length)
            {
                int found = text.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                ranges.Add((found, token.Length));
                pos = found + token.Length;
            }
        }
        if (ranges.Count == 0) return;

        // Merge overlapping ranges
        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int End)>();
        foreach (var r in ranges)
        {
            int end = r.Start + r.Length;
            if (merged.Count == 0 || r.Start > merged[^1].End)
                merged.Add((r.Start, end));
            else if (end > merged[^1].End)
                merged[^1] = (merged[^1].Start, end);
        }

        var highlightBg = new SolidColorBrush(AccentService.GlowWithAlpha(0x70));
        highlightBg.Freeze();

        tb.Inlines.Clear();
        int cursor = 0;
        foreach (var (start, end) in merged)
        {
            if (start > cursor)
                tb.Inlines.Add(new System.Windows.Documents.Run(text[cursor..start]));

            tb.Inlines.Add(new System.Windows.Documents.Run(text[start..end])
            {
                Background = highlightBg,
                Foreground = System.Windows.Media.Brushes.White,
                FontWeight = FontWeights.SemiBold
            });
            cursor = end;
        }
        if (cursor < text.Length)
            tb.Inlines.Add(new System.Windows.Documents.Run(text[cursor..]));
    }

    private static string BuildCardSearchText(Border card, string tag)
    {
        var sb = new System.Text.StringBuilder(tag);
        CollectTextRecursive(card, sb);
        return sb.ToString();
    }

    private static void CollectTextRecursive(DependencyObject obj, System.Text.StringBuilder sb)
    {
        if (obj is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text))
            sb.Append(' ').Append(tb.Text);
        else if (obj is System.Windows.Controls.ContentControl cc && cc.Content is string s && !string.IsNullOrWhiteSpace(s))
            sb.Append(' ').Append(s);
        else if (obj is System.Windows.Controls.ItemsControl ic)
        {
            foreach (var item in ic.Items)
            {
                if (item is ComboBoxItem cbi && cbi.Content is string cs && !string.IsNullOrWhiteSpace(cs))
                    sb.Append(' ').Append(cs);
            }
        }

        foreach (object child in LogicalTreeHelper.GetChildren(obj))
        {
            if (child is DependencyObject dep)
                CollectTextRecursive(dep, sb);
        }
    }

    private void UpdateSidebarHighlights(bool isSearching)
    {
        var activeBg = OurDock.Services.AccentService.PrimaryBrush;
        var transparent = System.Windows.Media.Brushes.Transparent;

        Button[] navButtons =
        [
            NavGeneral, NavTheme, NavDock, NavDisplays,
            NavTopBar, NavTopBarWidgets, NavMedia, NavNotifications, NavSpotlight,
            NavWallpaper, NavPinned, NavContextMenus, NavTelegram, NavDiagnostics
        ];
        foreach (var btn in navButtons)
        {
            bool active = !isSearching && string.Equals(btn.Tag?.ToString(), _activeCategory, StringComparison.OrdinalIgnoreCase);
            btn.Background = active ? activeBg : transparent;
        }
    }

    public void SelectCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return;
        _activeCategory = category;
        if (!string.IsNullOrEmpty(SearchBox.Text))
            SearchBox.Clear();
        ApplyCategoryAndSearch();
        ContentScrollViewer?.ScrollToTop();
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string cat) return;
        _activeCategory = cat;
        if (!string.IsNullOrEmpty(SearchBox.Text))
            SearchBox.Clear();
        ApplyCategoryAndSearch();
        ContentScrollViewer?.ScrollToTop();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchBox.Clear();
            e.Handled = true;
        }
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

    private static string GetWidgetDisplayName(string key) => key switch
    {
        "Media" => "Media Controls",
        "Timer" => "Focus Timer",
        "SystemStats" => "CPU & RAM",
        "Battery" => "Battery",
        "Wifi" => "Wi-Fi & Network",
        "Spotlight" => "Spotlight Search",
        "Notifications" => "Notifications",
        "WindowManager" => "Window Manager",
        "Wallpaper" => "Wallpaper Switcher",
        "SystemTray" => "System Tray",
        "ControlCenter" => "Control Center",
        "Clock" => "Clock",
        "Profile" => "User Profile",
        _ => key
    };

    private void BuildWidgetOrderRows()
    {
        WidgetOrderListPanel.Children.Clear();
        var order = TopBarWidgetOrderHelper.Normalize(_config.TopBarRightOrder);
        _config.TopBarRightOrder = order;
        var hidden = new HashSet<string>(_config.TopBarHiddenWidgets ?? [], StringComparer.OrdinalIgnoreCase);
        _config.TopBarWidgetDisplayOverrides ??= new(StringComparer.OrdinalIgnoreCase);
        bool isMerged = _config.TopBarStatusPillMode == StatusPillMode.Merged;

        // 1. Mini Live Top Bar Preview Strip
        WidgetOrderListPanel.Children.Add(BuildMiniTopBarPreview(order, hidden, isMerged));

        // 2. Group widgets by Zone (Left, Center, Right)
        (TopBarWidgetZone Zone, string Title)[] zones =
        [
            (TopBarWidgetZone.Left, "Left Zone"),
            (TopBarWidgetZone.Center, "Center Zone"),
            (TopBarWidgetZone.Right, "Right Zone")
        ];

        foreach (var (zone, title) in zones)
        {
            var indices = new List<int>();
            for (int i = 0; i < order.Count; i++)
            {
                if (TopBarWindow.GetWidgetZone(_config, order[i]) == zone)
                    indices.Add(i);
            }

            var groupBox = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x0E, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 6),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var groupStack = new StackPanel();
            groupStack.Children.Add(new TextBlock
            {
                Text = $"{title} ({indices.Count})",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9A, 0xA2, 0xB2)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            if (indices.Count == 0)
            {
                groupStack.Children.Add(new TextBlock
                {
                    Text = "No widgets assigned to this zone.",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x76, 0x87)),
                    Margin = new Thickness(2, 0, 0, 4)
                });
            }
            else
            {
                for (int pos = 0; pos < indices.Count; pos++)
                {
                    int globalIdx = indices[pos];
                    string key = order[globalIdx];
                    bool isHidden = hidden.Contains(key);
                    int? prevZoneGlobalIdx = pos > 0 ? indices[pos - 1] : null;
                    int? nextZoneGlobalIdx = pos < indices.Count - 1 ? indices[pos + 1] : null;

                    bool isMergedChild = isMerged && (string.Equals(key, "Wifi", StringComparison.OrdinalIgnoreCase) ||
                                                      string.Equals(key, "Battery", StringComparison.OrdinalIgnoreCase));
                    var row = new DockPanel
                    {
                        Margin = new Thickness(0, 0, 0, 6),
                        IsEnabled = !isMergedChild,
                        Opacity = isMergedChild ? 0.42 : (isHidden ? 0.55 : 1.0)
                    };

                    var rightControls = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                    DockPanel.SetDock(rightControls, Dock.Right);

                    var displayCombo = new System.Windows.Controls.ComboBox
                    {
                        Width = 86,
                        Padding = new Thickness(6, 3, 6, 3),
                        Margin = new Thickness(0, 0, 6, 0),
                        ToolTip = "Display scope for this widget"
                    };
                    displayCombo.Items.Add(new ComboBoxItem { Content = "Global", Tag = "0" });
                    displayCombo.Items.Add(new ComboBoxItem { Content = "All", Tag = "1" });
                    displayCombo.Items.Add(new ComboBoxItem { Content = "Primary", Tag = "2" });
                    var curOv = _config.TopBarWidgetDisplayOverrides.TryGetValue(key, out var ov) ? ov : WidgetDisplayOverride.UseGlobal;
                    displayCombo.SelectedIndex = Math.Clamp((int)curOv, 0, 2);
                    displayCombo.SelectionChanged += (_, _) =>
                    {
                        if (_isInitializing) return;
                        if (displayCombo.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int v))
                        {
                            var selected = (WidgetDisplayOverride)v;
                            if (selected == WidgetDisplayOverride.UseGlobal)
                                _config.TopBarWidgetDisplayOverrides.Remove(key);
                            else
                                _config.TopBarWidgetDisplayOverrides[key] = selected;
                            SaveAndNotify();
                        }
                    };

                    var zoneCombo = new System.Windows.Controls.ComboBox
                    {
                        Width = 86,
                        Padding = new Thickness(6, 3, 6, 3),
                        Margin = new Thickness(0, 0, 6, 0),
                        Tag = key
                    };
                    zoneCombo.Items.Add(new ComboBoxItem { Content = "Right", Tag = "0" });
                    zoneCombo.Items.Add(new ComboBoxItem { Content = "Center", Tag = "1" });
                    zoneCombo.Items.Add(new ComboBoxItem { Content = "Left", Tag = "2" });
                    zoneCombo.SelectedIndex = Math.Clamp((int)TopBarWindow.GetWidgetZone(_config, key), 0, 2);
                    zoneCombo.SelectionChanged += WidgetZoneCombo_SelectionChanged;

                    var upBtn = new System.Windows.Controls.Button
                    {
                        Content = "▲",
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0),
                        FontSize = 9,
                        Margin = new Thickness(0, 0, 3, 0),
                        IsEnabled = prevZoneGlobalIdx.HasValue,
                        ToolTip = "Move earlier in this zone"
                    };
                    upBtn.Click += (_, _) =>
                    {
                        if (prevZoneGlobalIdx.HasValue)
                            MoveWidgetOrder(globalIdx, prevZoneGlobalIdx.Value);
                    };

                    var downBtn = new System.Windows.Controls.Button
                    {
                        Content = "▼",
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0),
                        FontSize = 9,
                        IsEnabled = nextZoneGlobalIdx.HasValue,
                        ToolTip = "Move later in this zone"
                    };
                    downBtn.Click += (_, _) =>
                    {
                        if (nextZoneGlobalIdx.HasValue)
                            MoveWidgetOrder(globalIdx, nextZoneGlobalIdx.Value);
                    };

                    rightControls.Children.Add(displayCombo);
                    rightControls.Children.Add(zoneCombo);
                    rightControls.Children.Add(upBtn);
                    rightControls.Children.Add(downBtn);

                    var leftPanel = new StackPanel
                    {
                        Orientation = System.Windows.Controls.Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var cb = new System.Windows.Controls.CheckBox
                    {
                        Tag = key,
                        Content = GetWidgetDisplayName(key),
                        IsChecked = !isHidden,
                        Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xF2, 0xF5)),
                        FontSize = 12.5,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    cb.Checked += TopBarWidgetToggle_Changed;
                    cb.Unchecked += TopBarWidgetToggle_Changed;
                    leftPanel.Children.Add(cb);

                    if (isMerged && (string.Equals(key, "Wifi", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(key, "Battery", StringComparison.OrdinalIgnoreCase)))
                    {
                        leftPanel.Children.Add(new Border
                        {
                            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                            CornerRadius = new CornerRadius(5),
                            Padding = new Thickness(5, 1, 5, 1),
                            Margin = new Thickness(7, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = "Combined into Control Center when Status Pill Mode is Merged",
                            Child = new TextBlock
                            {
                                Text = "Merged",
                                FontSize = 9.5,
                                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9A, 0xA2, 0xB2))
                            }
                        });
                    }

                    row.Children.Add(rightControls);
                    row.Children.Add(leftPanel);
                    groupStack.Children.Add(row);
                }
            }

            groupBox.Child = groupStack;
            WidgetOrderListPanel.Children.Add(groupBox);
        }
    }

    private Border BuildMiniTopBarPreview(List<string> order, HashSet<string> hidden, bool isMerged)
    {
        var bar = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x20, 0x00, 0x00, 0x00)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        WrapPanel MakeZonePanel(System.Windows.HorizontalAlignment align) => new()
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center
        };

        var leftP = MakeZonePanel(System.Windows.HorizontalAlignment.Left);
        var centerP = MakeZonePanel(System.Windows.HorizontalAlignment.Center);
        var rightP = MakeZonePanel(System.Windows.HorizontalAlignment.Right);
        Grid.SetColumn(leftP, 0);
        Grid.SetColumn(centerP, 1);
        Grid.SetColumn(rightP, 2);

        foreach (string key in order)
        {
            if (hidden.Contains(key)) continue;
            if (isMerged && (string.Equals(key, "Wifi", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(key, "Battery", StringComparison.OrdinalIgnoreCase)))
                continue;

            var pill = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 2, 5, 2),
                Margin = new Thickness(2, 1, 2, 1),
                Child = new TextBlock
                {
                    Text = GetWidgetShortLabel(key),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD8, 0xDE, 0xEA))
                }
            };

            switch (TopBarWindow.GetWidgetZone(_config, key))
            {
                case TopBarWidgetZone.Left:
                    leftP.Children.Add(pill);
                    break;
                case TopBarWidgetZone.Center:
                    centerP.Children.Add(pill);
                    break;
                default:
                    rightP.Children.Add(pill);
                    break;
            }
        }

        grid.Children.Add(leftP);
        grid.Children.Add(centerP);
        grid.Children.Add(rightP);
        bar.Child = grid;
        return bar;
    }

    private static string GetWidgetShortLabel(string key) => key switch
    {
        "SystemStats" => "CPU",
        "Spotlight" => "Search",
        "Media" => "Media",
        "SystemTray" => "Tray",
        "Timer" => "Timer",
        "Wifi" => "Wi-Fi",
        "Battery" => "Bat",
        "Clock" => "Clock",
        "ControlCenter" => "CC",
        "Wallpaper" => "Wall",
        "Notifications" => "Notif",
        "WindowManager" => "WM",
        "Profile" => "User",
        _ => key
    };

    private void MoveWidgetOrder(int fromIndex, int toIndex)
    {
        var order = TopBarWidgetOrderHelper.Normalize(_config.TopBarRightOrder);
        if (fromIndex < 0 || fromIndex >= order.Count || toIndex < 0 || toIndex >= order.Count)
            return;

        (order[fromIndex], order[toIndex]) = (order[toIndex], order[fromIndex]);
        _config.TopBarRightOrder = order;
        BuildWidgetOrderRows();
        SaveAndNotify();
    }

    private void ResetWidgetOrder_Click(object sender, RoutedEventArgs e)
    {
        _config.TopBarRightOrder = [.. TopBarWidgetOrderHelper.DefaultOrder];
        _config.TopBarHiddenWidgets = ["Wallpaper"];
        _config.TopBarClockPosition = TopBarClockPosition.Right;
        _config.TopBarMediaPosition = TopBarMediaPosition.Center;
        _config.TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase)
        {
            ["Clock"] = TopBarWidgetZone.Right,
            ["Spotlight"] = TopBarWidgetZone.Center,
            ["SystemStats"] = TopBarWidgetZone.Left,
            ["Profile"] = TopBarWidgetZone.Right
        };
        _config.TopBarWidgetDisplayOverrides = new Dictionary<string, WidgetDisplayOverride>(StringComparer.OrdinalIgnoreCase)
        {
            ["Media"] = WidgetDisplayOverride.PrimaryOnly,
            ["SystemStats"] = WidgetDisplayOverride.PrimaryOnly,
            ["Timer"] = WidgetDisplayOverride.PrimaryOnly
        };
        BuildWidgetOrderRows();
        SaveAndNotify();
    }

    private void TopBarWidgetsDisplayModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (TopBarWidgetsDisplayModeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarWidgetsDisplayMode = (TopBarWidgetsDisplayMode)val;
            SaveAndNotify();
        }
    }

    private void ExternalVolumeOsdCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowVolumeOsdOnExternalChange = ExternalVolumeOsdCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void PowerSavingCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.EnablePowerSavingMode = PowerSavingCheckBox.IsChecked == true;
        TopBarDataHub.SetPowerSavingEnabled(_config.EnablePowerSavingMode);
        SaveAndNotify();
    }

    private void PopupsMatchSkinCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.PopupsMatchSkin = PopupsMatchSkinCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void MusicWidgetStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MusicWidgetStyleCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MusicWidgetStyle = (MusicWidgetStyle)val;
            SaveAndNotify();
        }
    }

    private void MusicMarqueeModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MusicMarqueeModeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MusicMarqueeMode = (MusicMarqueeMode)val;
            SaveAndNotify();
        }
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem ci && string.Equals(ci.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        combo.SelectedIndex = combo.Items.Count > 0 ? combo.Items.Count - 1 : -1;
    }

    private void MusicVisualizerModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MusicVisualizerModeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MusicVisualizerMode = (MusicVisualizerMode)val;
            SaveAndNotify();
        }
    }

    private void ShowMusicLyricsCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowMusicLyrics = ShowMusicLyricsCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowNotificationToastCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowNotificationToastBanners = ShowNotificationToastCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void NotificationDndCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.NotificationDoNotDisturb = NotificationDndCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void BuildMutedNotifAppsList()
    {
        MutedNotifAppsPanel.Children.Clear();
        var muted = _config.MutedNotificationApps ?? [];
        MutedNotifAppsSection.Visibility = muted.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string app in muted.ToList())
        {
            var pill = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 6, 4),
                Margin = new Thickness(0, 0, 6, 6)
            };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = app,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xF2, 0xF5)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            var unmuteBtn = new System.Windows.Controls.Button
            {
                Content = "×",
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                FontSize = 11,
                ToolTip = $"Unmute {app}"
            };
            string captured = app;
            unmuteBtn.Click += (_, _) =>
            {
                _config.MutedNotificationApps.RemoveAll(a => string.Equals(a, captured, StringComparison.OrdinalIgnoreCase));
                BuildMutedNotifAppsList();
                SaveAndNotify();
            };
            sp.Children.Add(unmuteBtn);
            pill.Child = sp;
            MutedNotifAppsPanel.Children.Add(pill);
        }
    }

    private void StatusPillModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (StatusPillModeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarStatusPillMode = (StatusPillMode)val;
            BuildWidgetOrderRows();
            SaveAndNotify();
        }
    }

    private void SpotlightPinSourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (SpotlightPinSourceCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.SpotlightPinSource = (SpotlightPinSource)val;
            SaveAndNotify();
        }
    }

    private void BuildSpotlightPinsList()
    {
        SpotlightPinsListPanel.Children.Clear();
        _config.SpotlightCustomPins ??= [];

        for (int i = 0; i < _config.SpotlightCustomPins.Count; i++)
        {
            var pin = _config.SpotlightCustomPins[i];
            int idx = i;

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var removeBtn = new System.Windows.Controls.Button
            {
                Content = "×",
                Width = 26,
                Height = 24,
                Padding = new Thickness(0),
                FontSize = 13,
                ToolTip = "Remove pin"
            };
            DockPanel.SetDock(removeBtn, Dock.Right);
            removeBtn.Click += (_, _) =>
            {
                if (idx >= 0 && idx < _config.SpotlightCustomPins.Count)
                {
                    _config.SpotlightCustomPins.RemoveAt(idx);
                    BuildSpotlightPinsList();
                    SaveAndNotify();
                }
            };

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = pin.Name,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xF2, 0xF5))
            });
            info.Children.Add(new TextBlock
            {
                Text = pin.Target,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8C, 0x93, 0xA4)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            row.Children.Add(removeBtn);
            row.Children.Add(info);
            SpotlightPinsListPanel.Children.Add(row);
        }
    }

    private void AddSpotlightPin_Click(object sender, RoutedEventArgs e)
    {
        string target = SpotlightPinTargetBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(target)) return;

        string name = SpotlightPinNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = Path.GetFileNameWithoutExtension(target);
        if (string.IsNullOrWhiteSpace(name))
            name = target;

        _config.SpotlightCustomPins ??= [];
        _config.SpotlightCustomPins.Add(new SpotlightPinItem { Name = name, Target = target });
        SpotlightPinNameBox.Text = string.Empty;
        SpotlightPinTargetBox.Text = string.Empty;
        BuildSpotlightPinsList();
        SaveAndNotify();
    }

    private void UpdatePerfStats()
    {
        try
        {
            using var proc = System.Diagnostics.Process.GetCurrentProcess();
            var now = DateTime.UtcNow;
            var cpu = proc.TotalProcessorTime;
            string cpuText = "--%";
            if (_lastPerfSampleUtc != DateTime.MinValue)
            {
                double elapsedMs = (now - _lastPerfSampleUtc).TotalMilliseconds;
                if (elapsedMs > 100)
                {
                    double cpuMs = (cpu - _lastPerfCpuTime).TotalMilliseconds;
                    double pct = Math.Clamp((cpuMs / elapsedMs) * 100.0, 0, 100.0 * Environment.ProcessorCount);
                    cpuText = $"{pct:0.0}% (1 core)";
                }
            }
            _lastPerfCpuTime = cpu;
            _lastPerfSampleUtc = now;

            double privMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);
            double wsMb = proc.WorkingSet64 / (1024.0 * 1024.0);
            PerfStatsText.Text =
                $"CPU: {cpuText}  |  RAM: {privMb:0.0} MB priv ({wsMb:0.0} MB WS)  |  Threads: {proc.Threads.Count}  |  Handles: {proc.HandleCount}" +
                $"{Environment.NewLine}Dock sync avg: {WindowSnapshotService.AvgSyncMs:0.1} ms  |  TopBar refresh avg: {TopBarDataHub.AvgSampleMs:0.1} ms";
        }
        catch
        {
            PerfStatsText.Text = "Performance stats unavailable.";
        }
    }

    private void CopyPerfReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string report =
                $"OurDock Performance Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss}){Environment.NewLine}" +
                $"OS: {Environment.OSVersion} | Screens: {System.Windows.Forms.Screen.AllScreens.Length} | Version: {UpdateCheckerService.CurrentVersion}{Environment.NewLine}" +
                $"{PerfStatsText.Text}";
            System.Windows.Clipboard.SetText(report);
        }
        catch (Exception ex)
        {
            LogService.Warn("Settings", "CopyPerfReport_Click failed", ex);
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

        BuildWidgetOrderRows();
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

            BuildWidgetOrderRows();
            SaveAndNotify();
        }
    }

    private void PopupTriggerModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (PopupTriggerModeCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.TopBarPopupTriggerMode = (TopBarPopupTriggerMode)val;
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
            ModernDialogWindow.Alert(
                "Import from Taskbar",
                "No pinned applications were found in your Windows Taskbar folder.",
                okText: "OK",
                owner: this);
            return;
        }

        var choice = ModernDialogWindow.AskThreeWay(
            "Import from Taskbar",
            $"Found {taskbarApps.Count} pinned app(s) on your Windows Taskbar.\nChoose how you want to import them:",
            primaryText: "Replace All",
            secondaryText: "Add Missing",
            cancelText: "Cancel",
            owner: this);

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

    private void UseCustomStartMenuCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.UseCustomStartMenu = UseCustomStartMenuCheckBox.IsChecked == true;
        UpdateCustomStartMenuChildStates();
        SaveAndNotify();
    }

    private void InterceptWindowsKeyCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.InterceptWindowsKey = InterceptWindowsKeyCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void StartMenuLayoutCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || StartMenuLayoutCombo.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.StartMenuLayoutMode = (StartMenuLayoutMode)val;
            UpdateCustomStartMenuChildStates();
            SaveAndNotify();
        }
    }

    private void StartMenuViewModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || StartMenuViewModeCombo.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.StartMenuViewMode = (StartMenuViewMode)val;
            SaveAndNotify();
        }
    }

    private void StartMenuFolderStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || StartMenuFolderStyleCombo.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.StartMenuFolderStyle = (StartMenuFolderStyle)val;
            SaveAndNotify();
        }
    }

    private void StartMenuGroupAlphaCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.StartMenuGroupByAlphabet = StartMenuGroupAlphaCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void StartMenuColumnsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CompactColumnsValueText is not null)
            CompactColumnsValueText.Text = $"{(int)CompactColumnsSlider.Value} cols";
        if (FullscreenColumnsValueText is not null)
            FullscreenColumnsValueText.Text = $"{(int)FullscreenColumnsSlider.Value} cols";

        if (_isInitializing) return;
        _config.StartMenuCompactColumns = (int)CompactColumnsSlider.Value;
        _config.StartMenuFullscreenColumns = (int)FullscreenColumnsSlider.Value;
        SaveAndNotify();
    }

    private void BuildHiddenStartAppsList()
    {
        HiddenStartAppsPanel.Children.Clear();
        var hidden = _config.StartMenuHiddenApps ?? [];
        HiddenStartAppsSection.Visibility = hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string app in hidden.ToList())
        {
            var pill = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 6, 4),
                Margin = new Thickness(0, 0, 6, 6)
            };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = app,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xF2, 0xF5)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });

            var unhideBtn = new System.Windows.Controls.Button
            {
                Content = "✕",
                FontSize = 10.5,
                Padding = new Thickness(4, 0, 4, 0),
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9A, 0xA2, 0xB2)),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"Restore {app} to Start Menu"
            };
            unhideBtn.Click += (_, _) =>
            {
                _config.StartMenuHiddenApps.RemoveAll(x => string.Equals(x, app, StringComparison.OrdinalIgnoreCase));
                BuildHiddenStartAppsList();
                SaveAndNotify();
            };

            sp.Children.Add(unhideBtn);
            pill.Child = sp;
            HiddenStartAppsPanel.Children.Add(pill);
        }
    }

    private void UpdateCustomStartMenuChildStates()
    {
        bool enabled = UseCustomStartMenuCheckBox.IsChecked == true;
        bool isPeriodic = _config.StartMenuLayoutMode == StartMenuLayoutMode.PeriodicTable;
        SetRowEnabled(RowInterceptWinKey, enabled);
        SetRowEnabled(RowStartMenuLayout, enabled);
        SetRowEnabled(RowStartMenuViewMode, enabled && !isPeriodic);
        SetRowEnabled(RowStartMenuFolderStyle, enabled);
        SetRowEnabled(RowStartMenuGroupAlpha, enabled && !isPeriodic);
        SetRowEnabled(RowStartMenuCompactCols, enabled);
        SetRowEnabled(RowStartMenuFullscreenCols, enabled && !isPeriodic);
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

    private void ShowPreferencesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowPreferencesInDock = ShowPreferencesCheckBox.IsChecked == true;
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
            _config.UseCustomStartMenu = imported.UseCustomStartMenu;
            _config.InterceptWindowsKey = imported.InterceptWindowsKey;
            _config.StartMenuLayoutMode = imported.StartMenuLayoutMode;
            _config.StartMenuViewMode = imported.StartMenuViewMode;
            _config.StartMenuFolderStyle = imported.StartMenuFolderStyle;
            _config.StartMenuGroupByAlphabet = imported.StartMenuGroupByAlphabet;
            _config.StartMenuCompactColumns = Math.Clamp(imported.StartMenuCompactColumns, 4, 10);
            _config.StartMenuFullscreenColumns = Math.Clamp(imported.StartMenuFullscreenColumns, 7, 12);
            _config.StartMenuPinnedApps = imported.StartMenuPinnedApps ?? [];
            _config.StartMenuFolders = imported.StartMenuFolders ?? [];
            _config.StartMenuHiddenApps = imported.StartMenuHiddenApps ?? [];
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
            ModernDialogWindow.Alert("Import Failed", "Invalid OurDock configuration file.", okText: "OK", glyph: "\uE7BA", owner: this);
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
        SaveSelfConfig();
    }

    private void SaveAndNotify()
    {
        _saveDebounceTimer.Stop();
        SaveSelfConfig();
        _onConfigChanged();
    }

    private void OnLogWritten()
    {
        Dispatcher.BeginInvoke(RefreshDiagnosticsView);
    }

    private void RefreshDiagnosticsView()
    {
        LogPathText.Text = $"Log file: {LogService.LogFilePath} (7-day retention)";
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

    private void LoadTelegramSettings()
    {
        EnableTelegramBotCheckBox.IsChecked = _config.EnableTelegramBot;
        string plainToken = TelegramTokenProtection.Unprotect(_config.TelegramBotToken);
        if (TelegramTokenBox.Password != plainToken)
            TelegramTokenBox.Password = plainToken;
        TelegramChatIdsBox.Text = string.Join(", ", _config.TelegramAllowedChatIds);
        TelegramAllowMonitoringCheckBox.IsChecked = _config.TelegramAllowMonitoring;
        TelegramAllowScreenshotCheckBox.IsChecked = _config.TelegramAllowScreenshot;
        TelegramAllowPowerCheckBox.IsChecked = _config.TelegramAllowPowerControl;
        TelegramAllowMediaCheckBox.IsChecked = _config.TelegramAllowMediaAndAudio;
        TelegramAllowAppsCheckBox.IsChecked = _config.TelegramAllowAppControl;
        TelegramConfirmPowerCheckBox.IsChecked = _config.TelegramConfirmPowerActions;
        TelegramNotifyStartupCheckBox.IsChecked = _config.TelegramNotifyOnStartup;
        TelegramForwardNotifCheckBox.IsChecked = _config.TelegramForwardNotifications;
        SelectComboByTag(TelegramLowBatteryCombo, _config.TelegramLowBatteryAlertPercent.ToString());
        UpdateTelegramStatusDisplay();
    }

    private void OnTelegramStatusChanged()
    {
        Dispatcher.BeginInvoke(UpdateTelegramStatusDisplay);
    }

    private void UpdateTelegramStatusDisplay()
    {
        TelegramStatusText.Text = TelegramBotService.StatusMessage;
        TelegramStatusText.Foreground = TelegramBotService.IsConnected
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xDC, 0xE2, 0xEE));
    }

    private void TelegramSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.EnableTelegramBot = EnableTelegramBotCheckBox.IsChecked == true;
        _config.TelegramAllowMonitoring = TelegramAllowMonitoringCheckBox.IsChecked == true;
        _config.TelegramAllowScreenshot = TelegramAllowScreenshotCheckBox.IsChecked == true;
        _config.TelegramAllowPowerControl = TelegramAllowPowerCheckBox.IsChecked == true;
        _config.TelegramAllowMediaAndAudio = TelegramAllowMediaCheckBox.IsChecked == true;
        _config.TelegramAllowAppControl = TelegramAllowAppsCheckBox.IsChecked == true;
        _config.TelegramConfirmPowerActions = TelegramConfirmPowerCheckBox.IsChecked == true;
        _config.TelegramNotifyOnStartup = TelegramNotifyStartupCheckBox.IsChecked == true;
        _config.TelegramForwardNotifications = TelegramForwardNotifCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void TelegramTokenBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.TelegramBotToken = TelegramTokenProtection.Protect(TelegramTokenBox.Password);
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void TelegramChatIdsBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        _config.TelegramAllowedChatIds = TelegramChatIdsBox.Text
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, out long id) ? (long?)id : null)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void TelegramLowBatteryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (TelegramLowBatteryCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int pct))
        {
            _config.TelegramLowBatteryAlertPercent = pct;
            SaveAndNotify();
        }
    }

    private async void TelegramTestBtn_Click(object sender, RoutedEventArgs e)
    {
        TelegramTestBtn.IsEnabled = false;
        TelegramFeedbackText.Text = "Testing Telegram Bot Token...";
        try
        {
            var (ok, result) = await TelegramBotService.TestConnectionAsync(TelegramTokenBox.Password);
            TelegramFeedbackText.Text = ok
                ? $"✅ Valid bot token! Connected as {result}."
                : $"❌ Token check failed: {result}";
        }
        finally
        {
            TelegramTestBtn.IsEnabled = true;
        }
    }

    private async void TelegramDetectChatBtn_Click(object sender, RoutedEventArgs e)
    {
        TelegramDetectChatBtn.IsEnabled = false;
        TelegramFeedbackText.Text = "Checking recent bot messages for Chat ID...";
        try
        {
            var (ok, chatId, senderName, err) = await TelegramBotService.DetectLatestChatIdAsync(TelegramTokenBox.Password);
            if (!ok)
            {
                TelegramFeedbackText.Text = $"⚠️ {err}";
                return;
            }

            if (!_config.TelegramAllowedChatIds.Contains(chatId))
                _config.TelegramAllowedChatIds.Add(chatId);

            _isInitializing = true;
            TelegramChatIdsBox.Text = string.Join(", ", _config.TelegramAllowedChatIds);
            _isInitializing = false;
            SaveAndNotify();

            TelegramFeedbackText.Text = $"✅ Detected & added Chat ID {chatId} ({senderName}).";
        }
        finally
        {
            TelegramDetectChatBtn.IsEnabled = true;
        }
    }

    private async void TelegramSendTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_config.TelegramAllowedChatIds.Count == 0)
        {
            TelegramFeedbackText.Text = "⚠️ Add at least one Allowed Chat ID first (or click Detect Chat ID).";
            return;
        }

        TelegramSendTestBtn.IsEnabled = false;
        TelegramFeedbackText.Text = "Sending test message with inline menu...";
        try
        {
            var (ok, err) = await TelegramBotService.SendTestMessageAsync(
                TelegramTokenBox.Password,
                _config.TelegramAllowedChatIds[0]);
            TelegramFeedbackText.Text = ok
                ? $"✅ Test message sent to Chat ID {_config.TelegramAllowedChatIds[0]}."
                : $"❌ Failed to send test message: {err}";
        }
        finally
        {
            TelegramSendTestBtn.IsEnabled = true;
        }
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
        SelectComboByTag(WallpaperSwitcherStyleCombo, ((int)_config.WallpaperSwitcherStyle).ToString());
        SelectComboByTag(WallpaperTransitionCombo, ((int)_config.WallpaperTransitionEffect).ToString());
        WallpaperHotkeyCheckBox.IsChecked = _config.EnableWallpaperSwitcherHotkey;
        WallpaperFolderPathText.Text = string.IsNullOrWhiteSpace(_config.WallpaperFolderPath)
            ? "Not set (using Recent Wallpapers)"
            : _config.WallpaperFolderPath;
        PreviewTransitionLabel.Text = $"▶ {_config.WallpaperTransitionEffect}";
        var previewCol = WallpaperService.GetCollection(_config, 2);
        PreviewNewImage.Source = previewCol.Count > 0 ? WallpaperService.LoadThumbnail(previewCol[0], 400) : null;
        PreviewOldImage.Source = previewCol.Count > 1 ? WallpaperService.LoadThumbnail(previewCol[1], 400) : null;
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

    private void WallpaperSwitcherStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (WallpaperSwitcherStyleCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.WallpaperSwitcherStyle = (WallpaperSwitcherStyle)val;
            SaveAndNotify();
        }
    }

    private bool _previewToggle;

    private void WallpaperTransitionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (WallpaperTransitionCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.WallpaperTransitionEffect = (WallpaperTransitionEffect)val;
            SaveAndNotify();
            RunSettingsTransitionPreview();
        }
    }

    private void PreviewTransition_Click(object sender, RoutedEventArgs e)
        => RunSettingsTransitionPreview();

    private void PreviewTransitionBox_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => RunSettingsTransitionPreview();

    private void RunSettingsTransitionPreview()
    {
        var collection = WallpaperService.GetCollection(_config, 10);
        if (collection.Count >= 2)
        {
            _previewToggle = !_previewToggle;
            PreviewOldImage.Source = WallpaperService.LoadThumbnail(collection[_previewToggle ? 0 : 1], 400);
            PreviewNewImage.Source = WallpaperService.LoadThumbnail(collection[_previewToggle ? 1 : 0], 400);
        }
        else if (collection.Count == 1)
        {
            PreviewOldImage.Source = null;
            PreviewNewImage.Source = WallpaperService.LoadThumbnail(collection[0], 400);
        }

        PreviewTransitionLabel.Text = $"▶ {_config.WallpaperTransitionEffect}";
        WallpaperTransitionAnimator.Run(
            PreviewNewLayer,
            PreviewNewScale,
            PreviewNewSkew,
            PreviewNewTranslate,
            PreviewEffectCanvas,
            320,
            180,
            _config.WallpaperTransitionEffect,
            PreviewOldImage);
    }

    private void WallpaperHotkeyCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.EnableWallpaperSwitcherHotkey = WallpaperHotkeyCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void BrowseWallpaperFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select Wallpaper Collection Folder",
            SelectedPath = System.IO.Directory.Exists(_config.WallpaperFolderPath) ? _config.WallpaperFolderPath : string.Empty,
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && System.IO.Directory.Exists(dlg.SelectedPath))
        {
            _config.WallpaperFolderPath = dlg.SelectedPath;
            LoadWallpaperSection();
            SaveAndNotify();
        }
    }

    private void ClearWallpaperFolder_Click(object sender, RoutedEventArgs e)
    {
        _config.WallpaperFolderPath = string.Empty;
        LoadWallpaperSection();
        SaveAndNotify();
    }

    private void OpenFastWallpaperSwitcher_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current.MainWindow is MainWindow main)
            main.OpenWallpaperSwitcher();
    }

    private void NewPresetNameBox_TextChanged(object sender, TextChangedEventArgs e)
        => NewPresetPlaceholder.Visibility = string.IsNullOrEmpty(NewPresetNameBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private LayoutPreset CaptureCurrentPreset(string name) => new()
    {
        Name = name,
        ShowTopBar = _config.ShowTopBar,
        TopBarStyle = _config.TopBarStyle,
        TopBarHeight = _config.TopBarHeight,
        TopBarPopupTriggerMode = _config.TopBarPopupTriggerMode,
        TopBarTheme = _config.TopBarTheme,
        AutoHideMode = _config.AutoHideMode,
        Position = _config.Position,
        DockSkin = _config.DockSkin,
        BackdropStyle = _config.BackdropStyle,
        AccentColor = _config.AccentColor,
        CustomAccentHex = _config.CustomAccentHex,
        TintFromWallpaper = _config.TintFromWallpaper,
        UiFontFamily = _config.UiFontFamily,
        UiFontSize = _config.UiFontSize,
        IconSize = _config.IconSize,
        DockOpacity = _config.DockOpacity,
        BottomOffset = _config.BottomOffset,
        ShowEndTaskInMenu = _config.ShowEndTaskInMenu,
        ShowStartButton = _config.ShowStartButton,
        LockIconDragging = _config.LockIconDragging,
        ShowNotificationBadges = _config.ShowNotificationBadges,
        BounceIconOnAttention = _config.BounceIconOnAttention,
        ShowRecycleBin = _config.ShowRecycleBin,
        ShowPreferencesInDock = _config.ShowPreferencesInDock,
        CleanIconStyle = _config.CleanIconStyle,
        AnimationStyle = _config.AnimationStyle,
        MultiDisplayMode = _config.MultiDisplayMode,
        MultiDisplayAppsMode = _config.MultiDisplayAppsMode,
        MultiDisplayPinnedAppsMode = _config.MultiDisplayPinnedAppsMode,
        TopBarClockPosition = _config.TopBarClockPosition,
        TopBarMediaPosition = _config.TopBarMediaPosition,
        TopBarClockFormat = _config.TopBarClockFormat,
        CustomClockFormat = _config.CustomClockFormat,
        SystemTrayMode = _config.SystemTrayMode,
        ShowVolumeOsdOnExternalChange = _config.ShowVolumeOsdOnExternalChange,
        EnablePowerSavingMode = _config.EnablePowerSavingMode,
        PopupsMatchSkin = _config.PopupsMatchSkin,
        TopBarWidgetsDisplayMode = _config.TopBarWidgetsDisplayMode,
        TopBarWidgetDisplayOverrides = new Dictionary<string, WidgetDisplayOverride>(_config.TopBarWidgetDisplayOverrides, StringComparer.OrdinalIgnoreCase),
        MusicWidgetStyle = _config.MusicWidgetStyle,
        MusicMarqueeMode = _config.MusicMarqueeMode,
        MusicVisualizerMode = _config.MusicVisualizerMode,
        ShowMusicLyrics = _config.ShowMusicLyrics,
        TopBarStatusPillMode = _config.TopBarStatusPillMode,
        SpotlightPinSource = _config.SpotlightPinSource,
        TopBarRightOrder = [.. _config.TopBarRightOrder],
        TopBarHiddenWidgets = [.. _config.TopBarHiddenWidgets],
        TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(_config.TopBarWidgetZones, StringComparer.OrdinalIgnoreCase)
    };

    private void ApplyLayoutPreset(LayoutPreset preset)
    {
        _config.ShowTopBar = preset.ShowTopBar;
        _config.TopBarStyle = preset.TopBarStyle;
        _config.TopBarHeight = preset.TopBarHeight;
        _config.TopBarPopupTriggerMode = preset.TopBarPopupTriggerMode;
        _config.TopBarTheme = preset.TopBarTheme;
        _config.AutoHideMode = preset.AutoHideMode;
        _config.Position = preset.Position;
        _config.DockSkin = preset.DockSkin;
        _config.BackdropStyle = preset.BackdropStyle;
        _config.AccentColor = preset.AccentColor;
        if (!string.IsNullOrWhiteSpace(preset.CustomAccentHex))
            _config.CustomAccentHex = preset.CustomAccentHex;
        _config.TintFromWallpaper = preset.TintFromWallpaper;
        if (!string.IsNullOrWhiteSpace(preset.UiFontFamily))
            _config.UiFontFamily = preset.UiFontFamily;
        if (preset.UiFontSize > 0)
            _config.UiFontSize = preset.UiFontSize;
        _config.IconSize = preset.IconSize;
        if (preset.DockOpacity.HasValue) _config.DockOpacity = preset.DockOpacity.Value;
        if (preset.BottomOffset.HasValue) _config.BottomOffset = preset.BottomOffset.Value;
        if (preset.ShowEndTaskInMenu.HasValue) _config.ShowEndTaskInMenu = preset.ShowEndTaskInMenu.Value;
        if (preset.ShowStartButton.HasValue) _config.ShowStartButton = preset.ShowStartButton.Value;
        if (preset.LockIconDragging.HasValue) _config.LockIconDragging = preset.LockIconDragging.Value;
        if (preset.ShowNotificationBadges.HasValue) _config.ShowNotificationBadges = preset.ShowNotificationBadges.Value;
        if (preset.BounceIconOnAttention.HasValue) _config.BounceIconOnAttention = preset.BounceIconOnAttention.Value;
        if (preset.ShowRecycleBin.HasValue) _config.ShowRecycleBin = preset.ShowRecycleBin.Value;
        if (preset.ShowPreferencesInDock.HasValue) _config.ShowPreferencesInDock = preset.ShowPreferencesInDock.Value;
        if (preset.CleanIconStyle.HasValue) _config.CleanIconStyle = preset.CleanIconStyle.Value;
        if (preset.AnimationStyle.HasValue) _config.AnimationStyle = preset.AnimationStyle.Value;
        if (preset.MultiDisplayMode.HasValue) _config.MultiDisplayMode = preset.MultiDisplayMode.Value;
        if (preset.MultiDisplayAppsMode.HasValue) _config.MultiDisplayAppsMode = preset.MultiDisplayAppsMode.Value;
        if (preset.MultiDisplayPinnedAppsMode.HasValue) _config.MultiDisplayPinnedAppsMode = preset.MultiDisplayPinnedAppsMode.Value;
        _config.TopBarClockPosition = preset.TopBarClockPosition;
        _config.TopBarMediaPosition = preset.TopBarMediaPosition;
        if (preset.TopBarClockFormat.HasValue) _config.TopBarClockFormat = preset.TopBarClockFormat.Value;
        if (!string.IsNullOrWhiteSpace(preset.CustomClockFormat)) _config.CustomClockFormat = preset.CustomClockFormat;
        if (preset.SystemTrayMode.HasValue) _config.SystemTrayMode = preset.SystemTrayMode.Value;
        if (preset.ShowVolumeOsdOnExternalChange.HasValue) _config.ShowVolumeOsdOnExternalChange = preset.ShowVolumeOsdOnExternalChange.Value;
        if (preset.EnablePowerSavingMode.HasValue) _config.EnablePowerSavingMode = preset.EnablePowerSavingMode.Value;
        if (preset.PopupsMatchSkin.HasValue) _config.PopupsMatchSkin = preset.PopupsMatchSkin.Value;
        if (preset.TopBarWidgetsDisplayMode.HasValue) _config.TopBarWidgetsDisplayMode = preset.TopBarWidgetsDisplayMode.Value;
        if (preset.TopBarWidgetDisplayOverrides is not null)
            _config.TopBarWidgetDisplayOverrides = new Dictionary<string, WidgetDisplayOverride>(preset.TopBarWidgetDisplayOverrides, StringComparer.OrdinalIgnoreCase);
        if (preset.MusicWidgetStyle.HasValue) _config.MusicWidgetStyle = preset.MusicWidgetStyle.Value;
        if (preset.MusicMarqueeMode.HasValue) _config.MusicMarqueeMode = preset.MusicMarqueeMode.Value;
        if (preset.MusicVisualizerMode.HasValue) _config.MusicVisualizerMode = preset.MusicVisualizerMode.Value;
        if (preset.ShowMusicLyrics.HasValue) _config.ShowMusicLyrics = preset.ShowMusicLyrics.Value;
        if (preset.TopBarStatusPillMode.HasValue) _config.TopBarStatusPillMode = preset.TopBarStatusPillMode.Value;
        if (preset.SpotlightPinSource.HasValue) _config.SpotlightPinSource = preset.SpotlightPinSource.Value;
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
            Name = "Default",
            ShowTopBar = true,
            TopBarStyle = TopBarStyle.CornerWings,
            TopBarHeight = 33,
            TopBarPopupTriggerMode = TopBarPopupTriggerMode.HoverSwitch,
            TopBarTheme = TopBarTheme.Dark,
            AutoHideMode = AutoHideMode.FullscreenOrMaximized,
            Position = DockPosition.Bottom,
            DockSkin = DockSkin.MidnightOLED,
            BackdropStyle = BackdropStyle.SolidGlass,
            AccentColor = AccentColor.Custom,
            CustomAccentHex = "#AF1B47",
            TintFromWallpaper = false,
            UiFontFamily = "SF Pro Text",
            UiFontSize = 12.0,
            IconSize = 28,
            DockOpacity = 0.95,
            BottomOffset = 4,
            ShowEndTaskInMenu = true,
            ShowStartButton = true,
            LockIconDragging = true,
            ShowNotificationBadges = false,
            BounceIconOnAttention = true,
            ShowRecycleBin = true,
            ShowPreferencesInDock = true,
            CleanIconStyle = true,
            AnimationStyle = DockAnimationStyle.ScaleUp,
            MultiDisplayMode = MultiDisplayMode.ActiveDisplayOnly,
            MultiDisplayAppsMode = MultiDisplayAppsMode.MainAndWhereWindowIsOpen,
            MultiDisplayPinnedAppsMode = MultiDisplayPinnedAppsMode.PrimaryOnly,
            TopBarClockPosition = TopBarClockPosition.Right,
            TopBarMediaPosition = TopBarMediaPosition.Center,
            TopBarClockFormat = TopBarClockFormat.Custom,
            CustomClockFormat = "dddd, d MMM \u23F0 HH:mm:ss",
            SystemTrayMode = SystemTrayMode.NativePopup,
            ShowVolumeOsdOnExternalChange = true,
            EnablePowerSavingMode = true,
            PopupsMatchSkin = true,
            TopBarWidgetsDisplayMode = TopBarWidgetsDisplayMode.AllDisplays,
            TopBarWidgetDisplayOverrides = new Dictionary<string, WidgetDisplayOverride>(StringComparer.OrdinalIgnoreCase)
            {
                ["Media"] = WidgetDisplayOverride.PrimaryOnly,
                ["SystemStats"] = WidgetDisplayOverride.PrimaryOnly,
                ["Timer"] = WidgetDisplayOverride.PrimaryOnly
            },
            MusicWidgetStyle = MusicWidgetStyle.NotchExpand,
            MusicMarqueeMode = MusicMarqueeMode.ContinuousLoop,
            MusicVisualizerMode = MusicVisualizerMode.FloatingParticles,
            ShowMusicLyrics = true,
            TopBarStatusPillMode = StatusPillMode.Merged,
            SpotlightPinSource = SpotlightPinSource.DockPinned,
            TopBarRightOrder =
            [
                "SystemStats",
                "Spotlight",
                "Media",
                "SystemTray",
                "Timer",
                "Wifi",
                "Battery",
                "Clock",
                "ControlCenter",
                "Wallpaper",
                "WindowManager",
                "Notifications",
                "Profile"
            ],
            TopBarHiddenWidgets = ["Wallpaper"],
            WallpaperSwitcherStyle = WallpaperSwitcherStyle.Slant,
            WallpaperTransitionEffect = WallpaperTransitionEffect.Fade,
            WallpaperTargetMode = WallpaperTargetMode.CursorMonitor,
            TopBarWidgetZones = new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase)
            {
                ["Clock"] = TopBarWidgetZone.Right,
                ["Spotlight"] = TopBarWidgetZone.Center,
                ["SystemStats"] = TopBarWidgetZone.Left,
                ["Profile"] = TopBarWidgetZone.Right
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
            TopBarHiddenWidgets = ["Wallpaper"],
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

    private void AutoCheckUpdatesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.AutoCheckForUpdates = AutoCheckUpdatesCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ContextMenuSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.EnableDockRightClickMenu = EnableDockRightClickCheckBox.IsChecked == true;
        _config.EnableTopBarRightClickMenu = EnableTopBarRightClickCheckBox.IsChecked == true;
        _config.EnableTopBarPillRightClickMenu = EnableTopBarPillRightClickCheckBox.IsChecked == true;
        _config.EnableActiveAppClickMenu = EnableActiveAppMenuCheckBox.IsChecked == true;
        _config.ContextMenuShowTaskbarToggle = CtxShowTaskbarCheckBox.IsChecked == true;
        _config.ContextMenuShowLockDragging = CtxShowLockDraggingCheckBox.IsChecked == true;
        _config.ContextMenuShowHideTopBar = CtxShowHideTopBarCheckBox.IsChecked == true;
        _config.ContextMenuShowResetWidgetOrder = CtxShowResetOrderCheckBox.IsChecked == true;
        _config.ContextMenuShowTaskManager = CtxShowTaskManagerCheckBox.IsChecked == true;
        _config.ContextMenuShowRestart = CtxShowRestartCheckBox.IsChecked == true;
        _config.ContextMenuShowQuit = CtxShowQuitCheckBox.IsChecked == true;
        UpdateContextMenuChildStates();
        SaveAndNotify();
    }

    private void UpdateContextMenuChildStates()
    {
        bool dockOn = EnableDockRightClickCheckBox.IsChecked == true;
        bool topBarOn = EnableTopBarRightClickCheckBox.IsChecked == true;
        bool eitherOn = dockOn || topBarOn;

        SetRowEnabled(RowCtxTaskbar, dockOn);
        SetRowEnabled(RowCtxLockDragging, dockOn);
        SetRowEnabled(RowCtxEndTask, dockOn);
        SetRowEnabled(RowCtxHideTopBar, topBarOn);
        SetRowEnabled(RowCtxResetOrder, topBarOn);
        SetRowEnabled(RowCtxTaskManager, eitherOn);
        SetRowEnabled(RowCtxRestart, eitherOn);
        SetRowEnabled(RowCtxQuit, eitherOn);
    }

    private static void SetRowEnabled(FrameworkElement row, bool enabled)
    {
        row.IsEnabled = enabled;
        row.Opacity = enabled ? 1.0 : 0.45;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub Releases...";
        UpdateNowBtn.Visibility = Visibility.Collapsed;
        OpenReleaseBtn.Visibility = Visibility.Collapsed;
        UpdateProgressBar.Visibility = Visibility.Collapsed;

        var res = await UpdateCheckerService.CheckForUpdatesAsync();
        _latestUpdateResult = res;
        _latestReleaseUrl = res.ReleaseUrl;
        _config.LastUpdateCheckUtc = DateTime.UtcNow;
        SaveSelfConfig();

        UpdateStatusText.Text = res.Message;
        if (res.UpdateAvailable)
        {
            if (!string.IsNullOrWhiteSpace(res.DownloadUrl))
            {
                UpdateNowBtn.Content = $"Update to v{res.LatestVersion}";
                UpdateNowBtn.Visibility = Visibility.Visible;
                OpenReleaseBtn.Content = "Release Page";
            }
            else
            {
                OpenReleaseBtn.Content = "Download Update";
            }
            OpenReleaseBtn.Visibility = Visibility.Visible;
        }
        CheckUpdatesBtn.IsEnabled = true;
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdateResult is null || string.IsNullOrWhiteSpace(_latestUpdateResult.DownloadUrl))
            return;

        UpdateNowBtn.IsEnabled = false;
        CheckUpdatesBtn.IsEnabled = false;
        UpdateProgressBar.Value = 0;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateStatusText.Text = $"Downloading v{_latestUpdateResult.LatestVersion}...";

        var progress = new Progress<double>(pct =>
        {
            UpdateProgressBar.Value = pct;
            UpdateStatusText.Text = $"Downloading v{_latestUpdateResult.LatestVersion}... {pct:0}%";
        });

        var (ok, stagedExe, err) = await UpdateCheckerService.DownloadUpdateAsync(_latestUpdateResult, progress);
        if (!ok)
        {
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = $"Download failed: {err}";
            UpdateNowBtn.IsEnabled = true;
            CheckUpdatesBtn.IsEnabled = true;
            return;
        }

        UpdateStatusText.Text = "Applying update and restarting OurDock...";
        if (!UpdateCheckerService.ApplyUpdateAndRestart(stagedExe, out string applyErr))
        {
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = $"Update failed: {applyErr}";
            UpdateNowBtn.IsEnabled = true;
            CheckUpdatesBtn.IsEnabled = true;
            ModernDialogWindow.Alert("Update Failed", applyErr, okText: "OK", glyph: "\uE7BA", owner: this);
        }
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
            (DockSkin.Cyberpunk, "Cyberpunk"),
            (DockSkin.TokyoNight, "Tokyo Night"),
            (DockSkin.GruvboxDark, "Gruvbox Dark"),
            (DockSkin.RosePine, "Rosé Pine"),
            (DockSkin.CrimsonObsidian, "Crimson Obsidian"),
            (DockSkin.WarmLatte, "Warm Latte"),
            (DockSkin.MintFrost, "Mint Frost")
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
