using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OurDock.Models;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class StartMenuWindow : Window
{
    private readonly DockConfig _config;
    private readonly Screen _targetScreen;
    private readonly Action _openPreferences;
    private readonly Action _restartDock;
    private readonly Action _onStartPinsChanged;
    private readonly Action _onDockPinsChanged;

    private bool _showingAllApps;
    private bool _isEditMode;
    private bool _isClosing;
    private bool _suppressDeactivate;
    private List<LauncherEntry> _currentEntries = [];
    private List<LauncherEntry> _pinnedEntries = [];
    private List<StartMenuFolderConfig> _pinnedFolders = [];
    private StartMenuFolderConfig? _openFolder;
    private Action<string>? _namePromptCallback;
    private int _selectedIndex = -1;
    private string? _periodicCategoryFilter;
    private readonly List<Border> _tileBorders = [];
    private readonly List<(Border Tile, LauncherEntry? AppEntry, StartMenuFolderConfig? Folder, bool IsPinnedTile)> _dropTargets = [];
    private double _activeTileWidth = 94;
    private double _activeTileHeight = 90;
    private double _activeIconSize = 38;

    // Drag & Drop state
    private bool _isDragging;
    private System.Windows.Point _dragStartPoint;
    private LauncherEntry? _dragSourceApp;
    private Border? _dragSourceTile;
    private Border? _dragGhost;
    private Border? _currentDropHighlight;

    private Brush _primaryText = System.Windows.Media.Brushes.White;
    private Brush _secondaryText = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private Brush _tileHoverBg = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
    private Brush _tileSelectedBg = new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF));

    public StartMenuWindow(
        DockConfig config,
        Screen targetScreen,
        Action openPreferences,
        Action restartDock,
        Action onStartPinsChanged,
        Action onDockPinsChanged)
    {
        InitializeComponent();
        _config = config;
        _targetScreen = targetScreen;
        _openPreferences = openPreferences;
        _restartDock = restartDock;
        _onStartPinsChanged = onStartPinsChanged;
        _onDockPinsChanged = onDockPinsChanged;

        if (_config.StartMenuViewMode == StartMenuViewMode.SeparateTabs &&
            !HasAnyVisiblePinnedItems())
        {
            _showingAllApps = true;
        }

        ApplyThemeAndLayout();
        LoadUserProfile();
        RefreshView();

        Loaded += (_, _) =>
        {
            PlayOpenAnimation();
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
        };
    }

    private bool HasAnyVisiblePinnedItems()
    {
        var hidden = new HashSet<string>(_config.StartMenuHiddenApps ?? [], StringComparer.OrdinalIgnoreCase);
        bool hasApps = (_config.StartMenuPinnedApps ?? []).Any(p => !p.IsSeparator && !p.IsFolder && !hidden.Contains(p.Name));
        bool hasFolders = (_config.StartMenuFolders ?? []).Count > 0;
        return hasApps || hasFolders;
    }

    private void ApplyThemeAndLayout()
    {
        bool isLight = DockSkinService.IsLightSkin(_config.DockSkin);
        bool isFullscreen = _config.StartMenuLayoutMode != StartMenuLayoutMode.CompactFloating;
        bool isPeriodic = _config.StartMenuLayoutMode == StartMenuLayoutMode.PeriodicTable;

        _primaryText = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        _secondaryText = new SolidColorBrush(isLight ? Color.FromRgb(0x52, 0x59, 0x6A) : Color.FromRgb(0xA6, 0xAE, 0xBE));
        _tileHoverBg = new SolidColorBrush(isLight ? Color.FromArgb(0x16, 0x00, 0x00, 0x00) : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
        _tileSelectedBg = new SolidColorBrush(isLight ? Color.FromArgb(0x24, 0x00, 0x00, 0x00) : Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF));

        SectionTitleText.Foreground = _primaryText;
        CountBadgeText.Foreground = _secondaryText;
        SearchBox.Foreground = _primaryText;
        SearchPlaceholder.Foreground = _secondaryText;
        FolderTitleText.Foreground = _primaryText;
        FolderTitleEditBox.Foreground = _primaryText;
        CapsuleUserNameText.Foreground = _primaryText;
        CapsuleUserSubText.Foreground = _secondaryText;

        var controlBg = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
        var controlBorder = new SolidColorBrush(isLight ? Color.FromArgb(0x22, 0x00, 0x00, 0x00) : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
        SearchBarBorder.Background = controlBg;
        SearchBarBorder.BorderBrush = controlBorder;
        CountBadge.Background = controlBg;
        FolderHeaderDivider.Background = controlBorder;

        var palette = DockSkinService.GetPalette(_config.DockSkin);
        byte cardAlpha = (byte)Math.Clamp((int)Math.Round(Math.Clamp(_config.DockOpacity, 0.55, 0.96) * 255), 160, 245);
        byte borderAlpha = (byte)Math.Min((int)palette.PillBorderColor.A, 0x4D);
        var skinBorder = new SolidColorBrush(Color.FromArgb(borderAlpha, palette.PillBorderColor.R, palette.PillBorderColor.G, palette.PillBorderColor.B));

        FolderCard.Background = new SolidColorBrush(Color.FromArgb(cardAlpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B));
        FolderCard.BorderBrush = skinBorder;
        NamePromptCard.Background = FolderCard.Background;
        NamePromptCard.BorderBrush = skinBorder;
        NamePromptTitleText.Foreground = _primaryText;
        NamePromptBox.Foreground = _primaryText;
        FolderRenameBtn.Foreground = _primaryText;
        FolderCloseBtn.Foreground = _primaryText;

        var capsuleBtnBg = new SolidColorBrush(isLight ? Color.FromArgb(0x12, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        foreach (var btn in new[] { CapsuleExplorerBtn, CapsuleDownloadsBtn, CapsulePrefsBtn, CapsuleLockBtn })
            btn.Background = capsuleBtnBg;

        CapsulePowerIcon.Foreground = new SolidColorBrush(isLight ? Color.FromRgb(0xD9, 0x2D, 0x20) : Color.FromRgb(0xFF, 0x7B, 0x7B));
        CapsulePowerText.Foreground = new SolidColorBrush(isLight ? Color.FromRgb(0xB4, 0x23, 0x18) : Color.FromRgb(0xFF, 0xB4, 0xB4));

        foreach (var btn in new[] { RailExplorerBtn, RailDownloadsBtn, RailPrefsBtn, RailLockBtn, ClearSearchBtn, CapsuleExplorerBtn, CapsuleDownloadsBtn, CapsulePrefsBtn, CapsuleLockBtn })
            btn.Foreground = _primaryText;

        var dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;
        double scaleY = dpi.DpiScaleY <= 0 ? 1.0 : dpi.DpiScaleY;

        if (isFullscreen)
        {
            var bounds = _targetScreen.Bounds;
            Left = bounds.Left / scaleX;
            Top = bounds.Top / scaleY;
            Width = bounds.Width / scaleX;
            Height = bounds.Height / scaleY;

            int cols = isPeriodic ? 18 : GetActiveColumnCount();
            double availW = Math.Max(680, Width - (isPeriodic ? 40 : 64));
            const double contentOverhead = 48 + 26;
            double tileSlot = isPeriodic
                ? Math.Clamp(Math.Floor((availW - contentOverhead) / 18), 52, 84)
                : Math.Clamp(Math.Floor((availW - contentOverhead) / cols), 96, 148);
            _activeTileWidth = isPeriodic ? tileSlot - 6 : tileSlot - 16;
            _activeTileHeight = isPeriodic ? Math.Max(66, Math.Round(_activeTileWidth * 1.06)) : (_activeTileWidth >= 114 ? 114 : 98);
            _activeIconSize = isPeriodic ? Math.Max(24, Math.Round(_activeTileWidth * 0.42)) : (_activeTileWidth >= 114 ? 50 : 42);

            double opacityScale = Math.Clamp(_config.DockOpacity, 0.20, 1.0);
            byte fsAlpha = _config.DockSkin == DockSkin.Transparent
                ? (byte)Math.Clamp((int)Math.Round(opacityScale * 180), 40, 180)
                : (byte)Math.Clamp((int)Math.Round(opacityScale * 255), 55, 255);
            OuterHost.Background = new SolidColorBrush(Color.FromArgb(fsAlpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B));
            FullscreenBottomCapsule.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(fsAlpha + 16, 95, 255), palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B));
            FullscreenBottomCapsule.BorderBrush = skinBorder;
            FullscreenBottomCapsule.Margin = new Thickness(0, 10, 0, 0);
            RailColumnDef.Width = new GridLength(0);
            SideRailBorder.Visibility = Visibility.Collapsed;
            FullscreenTabsPanel.Visibility = Visibility.Visible;
            FullscreenBottomCapsule.Visibility = Visibility.Visible;

            PopupRoot.Background = System.Windows.Media.Brushes.Transparent;
            PopupRoot.BorderThickness = new Thickness(0);
            PopupRoot.CornerRadius = new CornerRadius(0);
            PopupRoot.Effect = null;
            PopupRoot.Width = cols * tileSlot + contentOverhead;
            PopupRoot.Height = Height;
            PopupRoot.HorizontalAlignment = HorizontalAlignment.Center;
            PopupRoot.VerticalAlignment = VerticalAlignment.Stretch;
            PopupRoot.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);

            ContentGrid.Margin = new Thickness(24, 24, 24, 14);
            SearchBarBorder.Width = 460;
            SearchBarBorder.HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            var wa = _targetScreen.WorkingArea;
            double waLeft = wa.Left / scaleX;
            double waTop = wa.Top / scaleY;
            double waWidth = wa.Width / scaleX;
            double waHeight = wa.Height / scaleY;

            int cols = GetActiveColumnCount();
            double availW = Math.Max(420, waWidth - 24);
            const double contentOverhead = 62 + 40 + 26;
            double desiredSlot = (cols <= 7 ? 94 : 86) + 6;
            double tileSlot = Math.Clamp(Math.Floor((availW - contentOverhead) / cols), 76, desiredSlot);
            _activeTileWidth = tileSlot - 6;
            _activeTileHeight = 96;
            _activeIconSize = 38;

            double panelW = cols * tileSlot + contentOverhead;
            double panelH = Math.Min(waHeight - 24, 636);

            RailColumnDef.Width = new GridLength(62);
            SideRailBorder.Visibility = Visibility.Visible;
            FullscreenTabsPanel.Visibility = Visibility.Collapsed;
            FullscreenBottomCapsule.Visibility = Visibility.Collapsed;

            SideRailBorder.Background = new SolidColorBrush(isLight
                ? Color.FromArgb(0x10, 0x00, 0x00, 0x00)
                : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
            SideRailBorder.BorderBrush = controlBorder;

            double targetLeft = waLeft + (waWidth - panelW) / 2.0;
            double targetTop = waTop + waHeight - panelH - 12;

            switch (_config.Position)
            {
                case DockPosition.Top:
                    targetTop = waTop + (_config.ShowTopBar ? _config.TopBarHeight : 0) + 12;
                    PopupRoot.RenderTransformOrigin = new System.Windows.Point(0.5, 0);
                    break;
                case DockPosition.Left:
                    targetLeft = waLeft + 14;
                    targetTop = waTop + (waHeight - panelH) / 2.0;
                    PopupRoot.RenderTransformOrigin = new System.Windows.Point(0, 0.5);
                    break;
                case DockPosition.Right:
                    targetLeft = waLeft + waWidth - panelW - 14;
                    targetTop = waTop + (waHeight - panelH) / 2.0;
                    PopupRoot.RenderTransformOrigin = new System.Windows.Point(1, 0.5);
                    break;
                default:
                    double dockReserve = _config.IconSize + _config.BottomOffset + 28;
                    targetTop = Math.Max(waTop + 12, waTop + waHeight - panelH - dockReserve);
                    PopupRoot.RenderTransformOrigin = new System.Windows.Point(0.5, 1);
                    break;
            }

            Left = Math.Max(waLeft + 8, Math.Min(targetLeft, waLeft + waWidth - panelW - 8));
            Top = Math.Max(waTop + 8, Math.Min(targetTop, waTop + waHeight - panelH - 8));
            Width = panelW;
            Height = panelH;
            PopupRoot.Width = panelW;
            PopupRoot.Height = panelH;
            OuterHost.Background = System.Windows.Media.Brushes.Transparent;
            DockSkinService.ApplyPopupSkin(this, _config);
        }

        UpdateTabButtonsVisual();
    }

    private void LoadUserProfile()
    {
        var profile = UserProfileService.GetProfile();
        RailAvatarCircle.ToolTip = $"{profile.DisplayName} ({profile.MachineName})";
        RailUserInitialText.Text = profile.Initial;
        CapsuleUserInitialText.Text = profile.Initial;
        CapsuleUserNameText.Text = profile.DisplayName;
        CapsuleUserSubText.Text = profile.MachineName;

        if (profile.Avatar is not null)
        {
            var brush = new ImageBrush(profile.Avatar) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);

            RailUserAvatarEllipse.Fill = brush;
            RailUserAvatarEllipse.Visibility = Visibility.Visible;
            RailUserInitialText.Visibility = Visibility.Collapsed;

            CapsuleUserAvatarEllipse.Fill = brush;
            CapsuleUserAvatarEllipse.Visibility = Visibility.Visible;
            CapsuleUserInitialText.Visibility = Visibility.Collapsed;
        }
    }

    private void PlayOpenAnimation()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PopupRoot.Opacity = 0;
        RootScale.ScaleX = 0.96;
        RootScale.ScaleY = 0.96;
        RootTranslate.Y = _config.StartMenuLayoutMode != StartMenuLayoutMode.CompactFloating
            ? 0
            : (_config.Position == DockPosition.Top ? -10 : 12);

        PopupRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        RootTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(RootTranslate.Y, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseWithAnimation()
    {
        if (_isClosing) return;
        _isClosing = true;
        var anim = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(110));
        anim.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, anim);
    }

    private void UpdateTabButtonsVisual()
    {
        bool isLight = DockSkinService.IsLightSkin(_config.DockSkin);
        bool isPeriodic = _config.StartMenuLayoutMode == StartMenuLayoutMode.PeriodicTable;
        bool isCombined = _config.StartMenuViewMode == StartMenuViewMode.Combined;
        var activeBg = TryFindResource("AccentBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
        var inactiveBg = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

        // Fullscreen capsules
        PinnedTabBtn.Visibility = (isCombined || isPeriodic) ? Visibility.Collapsed : Visibility.Visible;
        AllAppsTabBtn.Visibility = (isCombined || isPeriodic) ? Visibility.Collapsed : Visibility.Visible;
        PinnedTabBtn.Background = !_showingAllApps ? activeBg : inactiveBg;
        PinnedTabBtn.Foreground = !_showingAllApps ? System.Windows.Media.Brushes.White : _primaryText;
        AllAppsTabBtn.Background = _showingAllApps ? activeBg : inactiveBg;
        AllAppsTabBtn.Foreground = _showingAllApps ? System.Windows.Media.Brushes.White : _primaryText;

        bool showAlpha = !isPeriodic && (isCombined || _showingAllApps);
        bool showNewFolder = isPeriodic || isCombined || !_showingAllApps;
        NewFolderHeaderBtn.Visibility = showNewFolder ? Visibility.Visible : Visibility.Collapsed;
        EditModeHeaderBtn.Visibility = showNewFolder ? Visibility.Visible : Visibility.Collapsed;
        EditModeHeaderBtn.Content = _isEditMode ? "Done" : "Edit";
        EditModeHeaderBtn.Background = _isEditMode ? activeBg : inactiveBg;
        EditModeHeaderBtn.Foreground = _isEditMode ? System.Windows.Media.Brushes.White : _primaryText;
        EditModeBanner.Visibility = (_isEditMode && showNewFolder) ? Visibility.Visible : Visibility.Collapsed;

        GroupAlphaBtn.Visibility = showAlpha ? Visibility.Visible : Visibility.Collapsed;
        GroupAlphaBtn.Background = _config.StartMenuGroupByAlphabet ? activeBg : inactiveBg;
        GroupAlphaBtn.Foreground = _config.StartMenuGroupByAlphabet ? System.Windows.Media.Brushes.White : _primaryText;

        // Compact rail buttons
        RailPinnedBtn.Visibility = isCombined ? Visibility.Collapsed : Visibility.Visible;
        RailAllAppsBtn.Visibility = isCombined ? Visibility.Collapsed : Visibility.Visible;
        RailPinnedBtn.Background = !_showingAllApps ? activeBg : System.Windows.Media.Brushes.Transparent;
        RailPinnedBtn.Foreground = !_showingAllApps ? System.Windows.Media.Brushes.White : _primaryText;
        RailAllAppsBtn.Background = _showingAllApps ? activeBg : System.Windows.Media.Brushes.Transparent;
        RailAllAppsBtn.Foreground = _showingAllApps ? System.Windows.Media.Brushes.White : _primaryText;
        RailAlphaBtn.Visibility = showAlpha ? Visibility.Visible : Visibility.Collapsed;
        RailAlphaBtn.Background = _config.StartMenuGroupByAlphabet ? activeBg : System.Windows.Media.Brushes.Transparent;
        RailAlphaBtn.Foreground = _config.StartMenuGroupByAlphabet ? System.Windows.Media.Brushes.White : _primaryText;
        RailNewFolderBtn.Visibility = showNewFolder ? Visibility.Visible : Visibility.Collapsed;
        RailNewFolderBtn.Foreground = _primaryText;
        RailEditModeBtn.Visibility = showNewFolder ? Visibility.Visible : Visibility.Collapsed;
        RailEditModeBtn.Background = _isEditMode ? activeBg : System.Windows.Media.Brushes.Transparent;
        RailEditModeBtn.Foreground = _isEditMode ? System.Windows.Media.Brushes.White : _primaryText;
    }

    private List<LauncherEntry> GetVisiblePinnedEntries(HashSet<string> hiddenSet) =>
        (_config.StartMenuPinnedApps ?? [])
            .Where(p => !p.IsSeparator &&
                        !p.IsFolder &&
                        !hiddenSet.Contains(p.Name) &&
                        !p.ExecutablePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !p.ExecutablePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .Select(p => new LauncherEntry(
                p.Name,
                "Pinned",
                p.ExecutablePath,
                LauncherService.GetIconForEntryPath(p.ExecutablePath, p.CustomIconPath)))
            .ToList();

    private List<LauncherEntry> GetVisibleAllApps(HashSet<string> hiddenSet) =>
        LauncherService.GetInstalledApps()
            .Where(a => !hiddenSet.Contains(a.Title) &&
                        !a.FilePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !a.FilePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .ToList();

    private void RefreshView()
    {
        string query = SearchBox.Text.Trim();
        bool isSearching = !string.IsNullOrEmpty(query);
        ClearSearchBtn.Visibility = isSearching ? Visibility.Visible : Visibility.Collapsed;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        SectionHeaderBar.Visibility = isSearching ? Visibility.Collapsed : Visibility.Visible;

        var hiddenSet = new HashSet<string>(_config.StartMenuHiddenApps ?? [], StringComparer.OrdinalIgnoreCase);
        _pinnedFolders = _config.StartMenuFolders ?? [];

        if (isSearching)
        {
            _pinnedEntries = [];
            _currentEntries = LauncherService.Search(
                query,
                _config.StartMenuPinnedApps,
                _openPreferences,
                _restartDock,
                includeWebSearch: false,
                appsOnly: true);
            EmptyPinnedPanel.Visibility = Visibility.Collapsed;
            CountBadgeText.Text = _currentEntries.Count.ToString();
        }
        else if (_config.StartMenuLayoutMode == StartMenuLayoutMode.PeriodicTable)
        {
            _pinnedEntries = GetVisiblePinnedEntries(hiddenSet);
            _currentEntries = GetVisibleAllApps(hiddenSet);
            SectionTitleText.Text = "Periodic Table of Apps";
            EmptyPinnedPanel.Visibility = Visibility.Collapsed;
            CountBadgeText.Text = (_pinnedEntries.Count + _pinnedFolders.Count + _currentEntries.Count).ToString();
        }
        else if (_config.StartMenuViewMode == StartMenuViewMode.Combined)
        {
            _pinnedEntries = GetVisiblePinnedEntries(hiddenSet);
            _currentEntries = GetVisibleAllApps(hiddenSet);
            bool hasPinned = _pinnedEntries.Count > 0 || _pinnedFolders.Count > 0;
            SectionTitleText.Text = hasPinned ? "Pinned & All Apps" : "All Applications";
            EmptyPinnedPanel.Visibility = Visibility.Collapsed;
            CountBadgeText.Text = (_pinnedEntries.Count + _pinnedFolders.Count + _currentEntries.Count).ToString();
        }
        else if (_showingAllApps)
        {
            _pinnedEntries = [];
            SectionTitleText.Text = "All Applications";
            _currentEntries = GetVisibleAllApps(hiddenSet);
            EmptyPinnedPanel.Visibility = Visibility.Collapsed;
            CountBadgeText.Text = _currentEntries.Count.ToString();
        }
        else
        {
            SectionTitleText.Text = "Pinned Apps";
            _pinnedEntries = GetVisiblePinnedEntries(hiddenSet);
            _currentEntries = _pinnedEntries;
            EmptyPinnedPanel.Visibility = (_pinnedEntries.Count == 0 && _pinnedFolders.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
            CountBadgeText.Text = (_pinnedEntries.Count + _pinnedFolders.Count).ToString();
        }

        _selectedIndex = _currentEntries.Count > 0 ? 0 : -1;
        RenderTiles();
    }

    private int GetActiveColumnCount() =>
        _config.StartMenuLayoutMode switch
        {
            StartMenuLayoutMode.PeriodicTable => 18,
            StartMenuLayoutMode.FullscreenLaunchpad => Math.Clamp(_config.StartMenuFullscreenColumns, 7, 12),
            _ => Math.Clamp(_config.StartMenuCompactColumns, 4, 10)
        };

    private void RenderTiles()
    {
        TilesWrapPanel.Children.Clear();
        GroupedAppsPanel.Children.Clear();
        _tileBorders.Clear();
        _dropTargets.Clear();

        bool isFullscreen = _config.StartMenuLayoutMode != StartMenuLayoutMode.CompactFloating;
        double tileW = _activeTileWidth;
        double tileH = _activeTileHeight;
        double iconSize = _activeIconSize;
        bool isSearching = !string.IsNullOrWhiteSpace(SearchBox.Text);

        if (!isSearching && _config.StartMenuLayoutMode == StartMenuLayoutMode.PeriodicTable)
        {
            RenderPeriodicTable(tileW, tileH, iconSize);
            return;
        }

        bool isCombined = !isSearching && _config.StartMenuViewMode == StartMenuViewMode.Combined;
        bool useAlphabetGroups = !isSearching && (_showingAllApps || isCombined) && _config.StartMenuGroupByAlphabet;

        if (isCombined || useAlphabetGroups || (!isSearching && !_showingAllApps && _pinnedFolders.Count > 0))
        {
            TilesWrapPanel.Visibility = Visibility.Collapsed;
            GroupedAppsPanel.Visibility = Visibility.Visible;

            // 1. Pinned Folders + Pinned Apps (if in Pinned tab or Combined view)
            if (!isSearching && (!_showingAllApps || isCombined) && (_pinnedFolders.Count > 0 || _pinnedEntries.Count > 0))
            {
                if (isCombined)
                {
                    GroupedAppsPanel.Children.Add(new TextBlock
                    {
                        Text = "Pinned",
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = _secondaryText,
                        Margin = new Thickness(8, 2, 0, 6)
                    });
                }

                var pinnedWrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
                foreach (var folder in _pinnedFolders)
                    pinnedWrap.Children.Add(CreateFolderTile(folder, isFullscreen, tileW, tileH, iconSize));

                for (int i = 0; i < _pinnedEntries.Count; i++)
                {
                    var tile = CreateAppTile(_pinnedEntries[i], isCombined ? -1 : i, isFullscreen, tileW, tileH, iconSize);
                    if (!isCombined) _tileBorders.Add(tile);
                    pinnedWrap.Children.Add(tile);
                }
                GroupedAppsPanel.Children.Add(pinnedWrap);

                if (isCombined)
                {
                    GroupedAppsPanel.Children.Add(new Border
                    {
                        Height = 1,
                        Background = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                        Margin = new Thickness(6, 12, 6, 10)
                    });
                    GroupedAppsPanel.Children.Add(new TextBlock
                    {
                        Text = "All Applications",
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = _secondaryText,
                        Margin = new Thickness(8, 0, 0, 6)
                    });
                }
            }

            // 2. All Applications (either A-Z grouped or flat)
            if (isCombined || _showingAllApps)
            {
                if (useAlphabetGroups)
                {
                    var accent = TryFindResource("AccentBrush") as Brush ?? _primaryText;
                    var indexed = _currentEntries
                        .Select((entry, idx) => (entry, idx, key: GetAlphabetGroupKey(entry.Title)))
                        .GroupBy(x => x.key)
                        .OrderBy(g => g.Key == "#" ? " " : g.Key, StringComparer.Ordinal);

                    foreach (var group in indexed)
                    {
                        GroupedAppsPanel.Children.Add(new TextBlock
                        {
                            Text = group.Key,
                            FontSize = 13,
                            FontWeight = FontWeights.Bold,
                            Foreground = accent,
                            Margin = new Thickness(8, 10, 0, 6)
                        });

                        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
                        foreach (var item in group)
                        {
                            var tile = CreateAppTile(item.entry, item.idx, isFullscreen, tileW, tileH, iconSize);
                            _tileBorders.Add(tile);
                            wrap.Children.Add(tile);
                        }
                        GroupedAppsPanel.Children.Add(wrap);
                    }
                }
                else
                {
                    var allWrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
                    for (int i = 0; i < _currentEntries.Count; i++)
                    {
                        var tile = CreateAppTile(_currentEntries[i], i, isFullscreen, tileW, tileH, iconSize);
                        _tileBorders.Add(tile);
                        allWrap.Children.Add(tile);
                    }
                    GroupedAppsPanel.Children.Add(allWrap);
                }
            }
            return;
        }

        GroupedAppsPanel.Visibility = Visibility.Collapsed;
        TilesWrapPanel.Visibility = Visibility.Visible;

        for (int i = 0; i < _currentEntries.Count; i++)
        {
            var tile = CreateAppTile(_currentEntries[i], i, isFullscreen, tileW, tileH, iconSize);
            _tileBorders.Add(tile);
            TilesWrapPanel.Children.Add(tile);
        }
    }

    private sealed record PeriodicItem(
        int AtomicNumber,
        string Title,
        string Symbol,
        string Category,
        Color CategoryColor,
        bool IsPinned,
        LauncherEntry? AppEntry,
        StartMenuFolderConfig? Folder);

    private void RenderPeriodicTable(double tileW, double tileH, double iconSize)
    {
        TilesWrapPanel.Children.Clear();
        GroupedAppsPanel.Children.Clear();
        _tileBorders.Clear();
        _dropTargets.Clear();
        TilesWrapPanel.Visibility = Visibility.Collapsed;
        GroupedAppsPanel.Visibility = Visibility.Visible;

        var items = new List<PeriodicItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int num = 1;

        foreach (var folder in _pinnedFolders)
        {
            items.Add(new PeriodicItem(
                num++,
                folder.Name,
                BuildChemicalSymbol(folder.Name),
                "Pinned",
                Color.FromRgb(0xF5, 0x9E, 0x0B),
                true,
                null,
                folder));
        }

        foreach (var p in _pinnedEntries)
        {
            if (!seen.Add(p.FilePath)) continue;
            items.Add(new PeriodicItem(
                num++,
                p.Title,
                BuildChemicalSymbol(p.Title),
                "Pinned",
                Color.FromRgb(0xF5, 0x9E, 0x0B),
                true,
                p,
                null));
        }

        foreach (var app in _currentEntries)
        {
            if (!seen.Add(app.FilePath)) continue;
            var (cat, color) = ClassifyPeriodicCategory(app.Title);
            items.Add(new PeriodicItem(
                num++,
                app.Title,
                BuildChemicalSymbol(app.Title),
                cat,
                color,
                false,
                app,
                null));
        }

        // Category Legend Filter Bar
        var legendPanel = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12)
        };

        (string Key, string Label, Color DotColor)[] categories =
        [
            ("", "All", Color.FromRgb(0xE2, 0xE8, 0xF0)),
            ("Pinned", "Pinned & Folders", Color.FromRgb(0xF5, 0x9E, 0x0B)),
            ("Dev", "Developer", Color.FromRgb(0xA8, 0x55, 0xF7)),
            ("Web", "Web & Chat", Color.FromRgb(0x06, 0xB6, 0xD4)),
            ("Media", "Media & Design", Color.FromRgb(0xF4, 0x3F, 0x5E)),
            ("Office", "Office & Notes", Color.FromRgb(0x10, 0xB9, 0x81)),
            ("System", "System & Tools", Color.FromRgb(0x64, 0x74, 0x8B))
        ];

        foreach (var (key, label, dotColor) in categories)
        {
            bool active = string.Equals(_periodicCategoryFilter ?? "", key, StringComparison.OrdinalIgnoreCase);
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(4, 0, 4, 4),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(active
                    ? Color.FromArgb(0x40, dotColor.R, dotColor.G, dotColor.B)
                    : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(active ? dotColor : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1)
            };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(dotColor),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = _primaryText
            });
            chip.Child = sp;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                _periodicCategoryFilter = string.IsNullOrEmpty(key) ? null : (active ? null : key);
                RenderPeriodicTable(tileW, tileH, iconSize);
                e.Handled = true;
            };
            legendPanel.Children.Add(chip);
        }
        GroupedAppsPanel.Children.Add(legendPanel);

        // Classic 18-column Periodic Table slot coordinates (row 0..6, col 0..17)
        var mainSlots = new List<(int Row, int Col)>();
        mainSlots.Add((0, 0));
        mainSlots.Add((0, 17));
        for (int r = 1; r <= 2; r++)
        {
            mainSlots.Add((r, 0));
            mainSlots.Add((r, 1));
            for (int c = 12; c <= 17; c++) mainSlots.Add((r, c));
        }
        for (int r = 3; r <= 6; r++)
        {
            for (int c = 0; c <= 17; c++) mainSlots.Add((r, c));
        }

        var mainGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        for (int c = 0; c < 18; c++)
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tileW + 5) });
        for (int r = 0; r < 7; r++)
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tileH + 5) });

        int idx = 0;
        foreach (var (row, col) in mainSlots)
        {
            if (idx >= items.Count) break;
            var cell = CreatePeriodicElementCell(items[idx], tileW, tileH, iconSize);
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, col);
            mainGrid.Children.Add(cell);
            idx++;
        }
        GroupedAppsPanel.Children.Add(mainGrid);

        // Detached bottom "Lanthanide / Actinide" block for remaining apps
        if (idx < items.Count)
        {
            var extraGrid = new UniformGrid
            {
                Columns = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 4)
            };
            while (idx < items.Count)
            {
                extraGrid.Children.Add(CreatePeriodicElementCell(items[idx], tileW, tileH, iconSize));
                idx++;
            }
            GroupedAppsPanel.Children.Add(extraGrid);
        }
    }

    private Border CreatePeriodicElementCell(PeriodicItem item, double tileW, double tileH, double iconSize)
    {
        bool dimmed = !string.IsNullOrEmpty(_periodicCategoryFilter) &&
                      !string.Equals(item.Category, _periodicCategoryFilter, StringComparison.OrdinalIgnoreCase);

        var c = item.CategoryColor;
        var baseBg = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B));
        var hoverBg = new SolidColorBrush(Color.FromArgb(0x46, c.R, c.G, c.B));
        var baseBorder = new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B));
        var hoverBorder = new SolidColorBrush(c);

        var scale = new ScaleTransform(1.0, 1.0);
        var cell = new Border
        {
            Width = tileW,
            Height = tileH,
            Margin = new Thickness(2.5),
            CornerRadius = new CornerRadius(9),
            Background = baseBg,
            BorderBrush = baseBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 3, 4, 4),
            Cursor = System.Windows.Input.Cursors.Hand,
            Opacity = dimmed ? 0.22 : 1.0,
            ToolTip = $"{item.AtomicNumber:00} • {item.Title} ({item.Category})",
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top row: Atomic Number + 2-letter Symbol
        var topRow = new DockPanel();
        topRow.Children.Add(new TextBlock
        {
            Text = item.AtomicNumber.ToString("00"),
            FontSize = 8.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = _secondaryText
        });
        var rightSym = new TextBlock
        {
            Text = item.IsPinned ? $"★ {item.Symbol}" : item.Symbol,
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(
                (byte)Math.Min(255, c.R + 55),
                (byte)Math.Min(255, c.G + 55),
                (byte)Math.Min(255, c.B + 55))),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(rightSym, Dock.Right);
        topRow.Children.Add(rightSym);
        Grid.SetRow(topRow, 0);
        root.Children.Add(topRow);

        // Center: Icon or Folder Preview
        UIElement centerVisual;
        if (item.Folder is not null)
        {
            centerVisual = new Border
            {
                Width = iconSize + 2,
                Height = iconSize + 2,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                Padding = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = BuildFolderPreviewContent(item.Folder, iconSize)
            };
        }
        else if (item.AppEntry?.Icon is not null)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = item.AppEntry.Icon,
                Width = iconSize,
                Height = iconSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            centerVisual = img;
        }
        else
        {
            centerVisual = new TextBlock
            {
                Text = item.Symbol,
                FontSize = iconSize * 0.65,
                FontWeight = FontWeights.Bold,
                Foreground = _primaryText,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        Grid.SetRow(centerVisual, 1);
        root.Children.Add(centerVisual);

        // Bottom: App Name
        var nameText = new TextBlock
        {
            Text = item.Title,
            FontSize = 9,
            Foreground = _primaryText,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetRow(nameText, 2);
        root.Children.Add(nameText);

        cell.Child = root;

        cell.MouseEnter += (_, _) =>
        {
            System.Windows.Controls.Panel.SetZIndex(cell, 25);
            cell.Background = hoverBg;
            cell.BorderBrush = hoverBorder;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(110)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(110)));
        };
        cell.MouseLeave += (_, _) =>
        {
            System.Windows.Controls.Panel.SetZIndex(cell, 0);
            cell.Background = baseBg;
            cell.BorderBrush = baseBorder;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110)));
        };
        cell.MouseLeftButtonDown += (_, e) =>
        {
            if (!_isEditMode || item.AppEntry is null) return;
            _dragStartPoint = e.GetPosition(OuterHost);
            _dragSourceApp = item.AppEntry;
            _dragSourceTile = cell;
            _isDragging = false;
            cell.CaptureMouse();
            e.Handled = true;
        };
        cell.MouseMove += (_, e) =>
        {
            if (!_isEditMode || _dragSourceTile != cell || _dragSourceApp is null) return;
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var pos = e.GetPosition(OuterHost);
            if (!_isDragging && (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6))
            {
                _isDragging = true;
                StartDragGhost(_dragSourceApp, pos);
                cell.Opacity = 0.35;
            }
            if (_isDragging)
                UpdateDragVisual(pos);
        };
        cell.MouseLeftButtonUp += (_, e) =>
        {
            if (_dragSourceTile == cell)
            {
                bool wasDragging = _isDragging;
                var pos = e.GetPosition(OuterHost);
                cell.ReleaseMouseCapture();
                cell.Opacity = dimmed ? 0.22 : 1.0;
                if (wasDragging)
                {
                    CompleteDragDrop(pos);
                    e.Handled = true;
                    return;
                }
                ResetDragState();
            }

            if (_isEditMode)
            {
                e.Handled = true;
                return;
            }

            if (item.Folder is not null)
                OpenFolderOverlay(item.Folder);
            else if (item.AppEntry is not null)
                LaunchAndClose(item.AppEntry);
            e.Handled = true;
        };
        cell.MouseRightButtonUp += (_, e) =>
        {
            if (item.Folder is not null)
                ShowFolderContextMenu(item.Folder, cell);
            else if (item.AppEntry is not null)
                ShowAppContextMenu(item.AppEntry, cell);
            e.Handled = true;
        };

        _dropTargets.Add((cell, item.AppEntry, item.Folder, item.IsPinned));
        return cell;
    }

    private static string BuildChemicalSymbol(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Ap";
        var words = title.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2 && char.IsLetter(words[0][0]) && char.IsLetter(words[1][0]))
            return $"{char.ToUpperInvariant(words[0][0])}{char.ToLowerInvariant(words[1][0])}";

        var letters = title.Where(char.IsLetter).Take(2).ToArray();
        if (letters.Length == 2)
            return $"{char.ToUpperInvariant(letters[0])}{char.ToLowerInvariant(letters[1])}";
        if (letters.Length == 1)
            return char.ToUpperInvariant(letters[0]).ToString();
        return "Ap";
    }

    private static (string Category, Color Color) ClassifyPeriodicCategory(string title)
    {
        string t = title.ToLowerInvariant();
        if (t.Contains("code") || t.Contains("studio") || t.Contains("git") || t.Contains("terminal") ||
            t.Contains("powershell") || t.Contains("cmd") || t.Contains("burp") || t.Contains("python") ||
            t.Contains("node") || t.Contains("docker") || t.Contains("sql") || t.Contains("postman") ||
            t.Contains("antigravity") || t.Contains("autohotkey") || t.Contains("ahk") || t.Contains("beyond"))
            return ("Dev", Color.FromRgb(0xA8, 0x55, 0xF7));

        if (t.Contains("chrome") || t.Contains("brave") || t.Contains("edge") || t.Contains("firefox") ||
            t.Contains("discord") || t.Contains("zoom") || t.Contains("whatsapp") || t.Contains("telegram") ||
            t.Contains("teams") || t.Contains("slack") || t.Contains("mail") || t.Contains("outlook"))
            return ("Web", Color.FromRgb(0x06, 0xB6, 0xD4));

        if (t.Contains("spotify") || t.Contains("vlc") || t.Contains("media") || t.Contains("music") ||
            t.Contains("photo") || t.Contains("paint") || t.Contains("gimp") || t.Contains("figma") ||
            t.Contains("obs") || t.Contains("video") || t.Contains("camera") || t.Contains("clipchamp"))
            return ("Media", Color.FromRgb(0xF4, 0x3F, 0x5E));

        if (t.Contains("word") || t.Contains("excel") || t.Contains("powerpoint") || t.Contains("access") ||
            t.Contains("onenote") || t.Contains("notion") || t.Contains("obsidian") || t.Contains("notepad") ||
            t.Contains("office") || t.Contains("pdf") || t.Contains("claude") || t.Contains("chatgpt"))
            return ("Office", Color.FromRgb(0x10, 0xB9, 0x81));

        return ("System", Color.FromRgb(0x64, 0x74, 0x8B));
    }

    private static string GetAlphabetGroupKey(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "#";
        char first = title.TrimStart()[0];
        return char.IsLetter(first) ? char.ToUpperInvariant(first).ToString() : "#";
    }

    private Border CreateFolderTile(StartMenuFolderConfig folder, bool isFullscreen, double tileW, double tileH, double iconSize)
    {
        var scale = new ScaleTransform(1.0, 1.0);
        var tile = new Border
        {
            Width = tileW,
            Height = tileH,
            Margin = new Thickness(isFullscreen ? 8 : 3),
            CornerRadius = new CornerRadius(16),
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            Padding = new Thickness(6, 10, 6, 6),
            ToolTip = $"{folder.Name} ({folder.Apps.Count} apps)",
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale
        };

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var folderBox = new Border
        {
            Width = iconSize + 6,
            Height = iconSize + 6,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };

        folderBox.Child = BuildFolderPreviewContent(folder, iconSize);
        stack.Children.Add(folderBox);

        stack.Children.Add(new TextBlock
        {
            Text = folder.Name,
            FontSize = isFullscreen ? 12 : 11.5,
            Foreground = _primaryText,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 32,
            Width = tileW - 14
        });

        tile.Child = stack;

        tile.MouseEnter += (_, _) =>
        {
            tile.Background = _tileHoverBg;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)));
        };
        tile.MouseLeave += (_, _) =>
        {
            tile.Background = System.Windows.Media.Brushes.Transparent;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode) return;
            OpenFolderOverlay(folder);
            e.Handled = true;
        };
        tile.MouseRightButtonUp += (_, e) =>
        {
            ShowFolderContextMenu(folder, tile);
            e.Handled = true;
        };

        if (_isEditMode)
        {
            tile.BorderThickness = new Thickness(1);
            tile.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        }

        _dropTargets.Add((tile, null, folder, true));
        return tile;
    }

    private UIElement BuildFolderPreviewContent(StartMenuFolderConfig folder, double iconSize)
    {
        switch (_config.StartMenuFolderStyle)
        {
            case StartMenuFolderStyle.Grid3x3:
            {
                var grid = new UniformGrid { Columns = 3, Rows = 3 };
                double miniSize = Math.Max(8, (iconSize - 10) / 3.0);
                foreach (var app in folder.Apps.Take(9))
                    grid.Children.Add(CreateMiniIconElement(app, miniSize, 3));
                return grid;
            }
            case StartMenuFolderStyle.StackedFan:
            {
                var canvas = new Grid();
                var topApps = folder.Apps.Take(3).Reverse().ToList();
                double cardSize = Math.Max(18, iconSize * 0.62);
                for (int i = 0; i < topApps.Count; i++)
                {
                    int depth = topApps.Count - 1 - i;
                    var card = new Border
                    {
                        Width = cardSize,
                        Height = cardSize,
                        CornerRadius = new CornerRadius(6),
                        Background = new SolidColorBrush(Color.FromArgb(0xDD, 0x22, 0x27, 0x36)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF)),
                        BorderThickness = new Thickness(0.8),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                        RenderTransform = new TransformGroup
                        {
                            Children =
                            {
                                new RotateTransform(depth == 0 ? 0 : (depth == 1 ? -10 : 10)),
                                new TranslateTransform(depth == 0 ? 0 : (depth == 1 ? -4 : 4), depth * -2.5)
                            }
                        },
                        Child = CreateMiniIconElement(topApps[i], cardSize - 4, 4)
                    };
                    canvas.Children.Add(card);
                }
                return canvas;
            }
            case StartMenuFolderStyle.FolderBadge:
            {
                var grid = new Grid();
                grid.Children.Add(new TextBlock
                {
                    Text = "\uE8B7",
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    FontSize = iconSize * 0.58,
                    Foreground = TryFindResource("AccentBrush") as Brush ?? System.Windows.Media.Brushes.DodgerBlue,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
                grid.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromArgb(0xDD, 0x10, 0x14, 0x1E)),
                    Padding = new Thickness(4, 1, 4, 1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new TextBlock
                    {
                        Text = folder.Apps.Count.ToString(),
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = System.Windows.Media.Brushes.White
                    }
                });
                return grid;
            }
            default:
            {
                var grid = new UniformGrid { Columns = 2, Rows = 2 };
                double miniSize = Math.Max(12, (iconSize - 6) / 2.0);
                foreach (var app in folder.Apps.Take(4))
                    grid.Children.Add(CreateMiniIconElement(app, miniSize, 4));
                return grid;
            }
        }
    }

    private UIElement CreateMiniIconElement(PinnedAppConfig app, double size, double cornerRadius)
    {
        var icon = LauncherService.GetIconForEntryPath(app.ExecutablePath, app.CustomIconPath);
        if (icon is not null)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = icon,
                Width = size,
                Height = size,
                Margin = new Thickness(1)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(cornerRadius),
            Background = TryFindResource("AccentBrush") as Brush ?? System.Windows.Media.Brushes.DodgerBlue,
            Margin = new Thickness(1)
        };
    }

    private void OpenFolderOverlay(StartMenuFolderConfig folder)
    {
        _openFolder = folder;
        FolderTitleEditBox.Visibility = Visibility.Collapsed;
        FolderTitleText.Visibility = Visibility.Visible;
        FolderTitleText.Text = folder.Name;
        RenderFolderApps();
        FolderOverlay.Visibility = Visibility.Visible;
    }

    private void RenderFolderApps()
    {
        FolderAppsWrapPanel.Children.Clear();
        if (_openFolder is null) return;

        var hiddenSet = new HashSet<string>(_config.StartMenuHiddenApps ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var app in _openFolder.Apps.Where(a => !hiddenSet.Contains(a.Name)).ToList())
        {
            var entry = new LauncherEntry(
                app.Name,
                "Folder App",
                app.ExecutablePath,
                LauncherService.GetIconForEntryPath(app.ExecutablePath, app.CustomIconPath));

            var tile = CreateAppTile(entry, -1, false, 94, 102, 40, folderContext: _openFolder);
            FolderAppsWrapPanel.Children.Add(tile);
        }
    }

    private void CloseFolderOverlay()
    {
        FolderOverlay.Visibility = Visibility.Collapsed;
        _openFolder = null;
    }

    private void FolderOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == FolderOverlay)
            CloseFolderOverlay();
    }

    private void FolderCloseBtn_Click(object sender, RoutedEventArgs e) => CloseFolderOverlay();

    private void FolderRenameBtn_Click(object sender, RoutedEventArgs e) => BeginInlineFolderRename();

    private void FolderTitleText_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        BeginInlineFolderRename();
        e.Handled = true;
    }

    private void BeginInlineFolderRename()
    {
        if (_openFolder is null) return;
        FolderTitleEditBox.Text = _openFolder.Name;
        FolderTitleText.Visibility = Visibility.Collapsed;
        FolderTitleEditBox.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() =>
        {
            FolderTitleEditBox.Focus();
            FolderTitleEditBox.SelectAll();
        });
    }

    private void CommitInlineFolderRename()
    {
        if (FolderTitleEditBox.Visibility != Visibility.Visible) return;
        string newName = FolderTitleEditBox.Text.Trim();
        FolderTitleEditBox.Visibility = Visibility.Collapsed;
        FolderTitleText.Visibility = Visibility.Visible;

        if (_openFolder is not null && !string.IsNullOrWhiteSpace(newName) && !string.Equals(_openFolder.Name, newName, StringComparison.Ordinal))
        {
            _openFolder.Name = newName;
            FolderTitleText.Text = newName;
            _onStartPinsChanged();
            RefreshView();
        }
    }

    private void CancelInlineFolderRename()
    {
        FolderTitleEditBox.Visibility = Visibility.Collapsed;
        FolderTitleText.Visibility = Visibility.Visible;
    }

    private void FolderTitleEditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitInlineFolderRename();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelInlineFolderRename();
            e.Handled = true;
        }
    }

    private void FolderTitleEditBox_LostFocus(object sender, RoutedEventArgs e) => CommitInlineFolderRename();

    private void EditModeBtn_Click(object sender, RoutedEventArgs e)
    {
        _isEditMode = !_isEditMode;
        UpdateTabButtonsVisual();
        RenderTiles();
    }

    private void NewFolderHeaderBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowNamePrompt("New Folder", "New Folder", name =>
        {
            _config.StartMenuFolders ??= [];
            _config.StartMenuFolders.Add(new StartMenuFolderConfig { Name = name });
            _onStartPinsChanged();
            RefreshView();
        });
    }

    private Border CreateAppTile(
        LauncherEntry entry,
        int idx,
        bool isFullscreen,
        double tileW,
        double tileH,
        double iconSize,
        StartMenuFolderConfig? folderContext = null)
    {
        var scale = new ScaleTransform(1.0, 1.0);
        var tile = new Border
        {
            Width = tileW,
            Height = tileH,
            Margin = new Thickness(isFullscreen ? 8 : 3),
            CornerRadius = new CornerRadius(16),
            Background = idx >= 0 && idx == _selectedIndex ? _tileSelectedBg : System.Windows.Media.Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            Padding = new Thickness(6, 7, 6, 6),
            ToolTip = entry.Title,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale
        };

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (entry.Icon is not null)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = entry.Icon,
                Width = iconSize,
                Height = iconSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            stack.Children.Add(img);
        }
        else
        {
            var fallbackBadge = new Border
            {
                Width = iconSize,
                Height = iconSize,
                CornerRadius = new CornerRadius(12),
                Background = TryFindResource("AccentBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            fallbackBadge.Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.Title) ? "?" : entry.Title[..1].ToUpperInvariant(),
                FontSize = iconSize * 0.42,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(fallbackBadge);
        }

        stack.Children.Add(new TextBlock
        {
            Text = entry.Title,
            FontSize = isFullscreen ? 12 : 11.5,
            Foreground = _primaryText,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 32,
            Width = tileW - 14
        });

        tile.Child = stack;

        tile.MouseEnter += (_, _) =>
        {
            if (idx < 0 || _selectedIndex != idx)
                tile.Background = _tileHoverBg;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)));
        };
        tile.MouseLeave += (_, _) =>
        {
            tile.Background = idx >= 0 && _selectedIndex == idx ? _tileSelectedBg : System.Windows.Media.Brushes.Transparent;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
        };
        tile.MouseLeftButtonDown += (_, e) =>
        {
            if (!_isEditMode || folderContext is not null) return;
            _dragStartPoint = e.GetPosition(OuterHost);
            _dragSourceApp = entry;
            _dragSourceTile = tile;
            _isDragging = false;
            tile.CaptureMouse();
            e.Handled = true;
        };
        tile.MouseMove += (_, e) =>
        {
            if (!_isEditMode || _dragSourceTile != tile || _dragSourceApp is null) return;
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var pos = e.GetPosition(OuterHost);
            if (!_isDragging && (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6))
            {
                _isDragging = true;
                StartDragGhost(_dragSourceApp, pos);
                tile.Opacity = 0.35;
            }
            if (_isDragging)
                UpdateDragVisual(pos);
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (_dragSourceTile == tile)
            {
                bool wasDragging = _isDragging;
                var pos = e.GetPosition(OuterHost);
                tile.ReleaseMouseCapture();
                tile.Opacity = 1.0;
                if (wasDragging)
                {
                    CompleteDragDrop(pos);
                    e.Handled = true;
                    return;
                }
                ResetDragState();
            }

            if (_isEditMode)
            {
                e.Handled = true;
                return;
            }

            LaunchAndClose(entry);
            e.Handled = true;
        };
        tile.MouseRightButtonUp += (_, e) =>
        {
            ShowAppContextMenu(entry, tile, folderContext);
            e.Handled = true;
        };

        if (_isEditMode && folderContext is null)
        {
            tile.BorderThickness = new Thickness(1);
            tile.BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        }

        if (folderContext is null)
            _dropTargets.Add((tile, entry, null, entry.Subtitle == "Pinned"));

        return tile;
    }

    private void StartDragGhost(LauncherEntry entry, System.Windows.Point pos)
    {
        DragGhostCanvas.Children.Clear();
        _dragGhost = new Border
        {
            Width = 76,
            Height = 76,
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x1E, 0x24, 0x33)),
            BorderBrush = TryFindResource("AccentBrush") as Brush ?? System.Windows.Media.Brushes.DodgerBlue,
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(8),
            Opacity = 0.92
        };

        if (entry.Icon is not null)
        {
            var img = new System.Windows.Controls.Image { Source = entry.Icon, Width = 42, Height = 42 };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            _dragGhost.Child = img;
        }
        else
        {
            _dragGhost.Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.Title) ? "?" : entry.Title[..1].ToUpperInvariant(),
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        DragGhostCanvas.Children.Add(_dragGhost);
        DragGhostCanvas.Visibility = Visibility.Visible;
        Canvas.SetLeft(_dragGhost, pos.X - 38);
        Canvas.SetTop(_dragGhost, pos.Y - 38);
    }

    private void UpdateDragVisual(System.Windows.Point pos)
    {
        if (_dragGhost is not null)
        {
            Canvas.SetLeft(_dragGhost, pos.X - 38);
            Canvas.SetTop(_dragGhost, pos.Y - 38);
        }

        Border? hitTile = FindDropTargetTile(pos);
        if (_currentDropHighlight != hitTile)
        {
            if (_currentDropHighlight is not null)
                _currentDropHighlight.BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            _currentDropHighlight = hitTile;
            if (_currentDropHighlight is not null)
                _currentDropHighlight.BorderBrush = TryFindResource("AccentBrush") as Brush ?? System.Windows.Media.Brushes.DodgerBlue;
        }
    }

    private Border? FindDropTargetTile(System.Windows.Point posInOuter)
    {
        foreach (var (tile, appEntry, folder, _) in _dropTargets)
        {
            if (tile == _dragSourceTile) continue;
            if (appEntry is null && folder is null) continue;
            var topLeft = tile.TranslatePoint(new System.Windows.Point(0, 0), OuterHost);
            var rect = new Rect(topLeft, new System.Windows.Size(tile.ActualWidth, tile.ActualHeight));
            if (rect.Contains(posInOuter))
                return tile;
        }
        return null;
    }

    private void CompleteDragDrop(System.Windows.Point posInOuter)
    {
        var sourceApp = _dragSourceApp;
        var targetTile = FindDropTargetTile(posInOuter);
        ResetDragState();

        if (sourceApp is null || targetTile is null) return;

        var target = _dropTargets.FirstOrDefault(x => x.Tile == targetTile);
        if (target.Folder is not null)
        {
            AddAppToFolder(sourceApp, target.Folder);
            return;
        }

        if (target.AppEntry is not null && !string.Equals(target.AppEntry.FilePath, sourceApp.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            var created = new StartMenuFolderConfig
            {
                Name = "New Folder",
                Apps =
                [
                    new PinnedAppConfig { Name = target.AppEntry.Title, ExecutablePath = target.AppEntry.FilePath },
                    new PinnedAppConfig { Name = sourceApp.Title, ExecutablePath = sourceApp.FilePath }
                ]
            };
            _config.StartMenuFolders ??= [];
            _config.StartMenuFolders.Add(created);
            _config.StartMenuPinnedApps.RemoveAll(p =>
                string.Equals(p.ExecutablePath, target.AppEntry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.ExecutablePath, sourceApp.FilePath, StringComparison.OrdinalIgnoreCase));
            _onStartPinsChanged();
            RefreshView();
        }
    }

    private void ResetDragState()
    {
        _isDragging = false;
        _dragSourceApp = null;
        _dragSourceTile = null;
        _dragGhost = null;
        _currentDropHighlight = null;
        DragGhostCanvas.Children.Clear();
        DragGhostCanvas.Visibility = Visibility.Collapsed;
    }

    private void UpdateSelectionHighlight()
    {
        for (int i = 0; i < _tileBorders.Count; i++)
            _tileBorders[i].Background = i == _selectedIndex ? _tileSelectedBg : System.Windows.Media.Brushes.Transparent;

        if (_selectedIndex >= 0 && _selectedIndex < _tileBorders.Count)
            _tileBorders[_selectedIndex].BringIntoView();
    }

    private void LaunchAndClose(LauncherEntry entry, bool asAdmin = false)
    {
        CloseWithAnimation();
        LauncherService.Execute(entry, asAdmin);
    }

    private void ShowFolderContextMenu(StartMenuFolderConfig folder, FrameworkElement anchor)
    {
        _suppressDeactivate = true;
        var menu = new ContextMenu();
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => _suppressDeactivate = false);

        var openItem = new MenuItem { Header = "Open Folder" };
        openItem.Click += (_, _) => OpenFolderOverlay(folder);
        menu.Items.Add(openItem);

        var renameItem = new MenuItem { Header = "Rename Folder..." };
        renameItem.Click += (_, _) =>
        {
            ShowNamePrompt("Rename Folder", folder.Name, name =>
            {
                folder.Name = name;
                _onStartPinsChanged();
                RefreshView();
            });
        };
        menu.Items.Add(renameItem);

        menu.Items.Add(new Separator());

        var ungroupItem = new MenuItem { Header = "Ungroup (Move Apps to Pinned)" };
        ungroupItem.Click += (_, _) =>
        {
            foreach (var app in folder.Apps)
            {
                if (!_config.StartMenuPinnedApps.Any(p => string.Equals(p.ExecutablePath, app.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                    _config.StartMenuPinnedApps.Add(app);
            }
            _config.StartMenuFolders.Remove(folder);
            _onStartPinsChanged();
            RefreshView();
        };
        menu.Items.Add(ungroupItem);

        var deleteItem = new MenuItem { Header = "Delete Folder" };
        deleteItem.Click += (_, _) =>
        {
            _config.StartMenuFolders.Remove(folder);
            _onStartPinsChanged();
            RefreshView();
        };
        menu.Items.Add(deleteItem);

        menu.PlacementTarget = anchor;
        menu.IsOpen = true;
    }

    private void ShowAppContextMenu(LauncherEntry entry, FrameworkElement anchor, StartMenuFolderConfig? folderContext = null)
    {
        if (entry.CustomAction is not null || string.IsNullOrWhiteSpace(entry.FilePath))
            return;

        _suppressDeactivate = true;
        var menu = new ContextMenu();
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => _suppressDeactivate = false);

        var openItem = new MenuItem { Header = "Open" };
        openItem.Click += (_, _) => LaunchAndClose(entry);
        menu.Items.Add(openItem);

        if (!entry.FilePath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) &&
            !entry.FilePath.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
            !entry.FilePath.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
        {
            var adminItem = new MenuItem { Header = "Run as Administrator" };
            adminItem.Click += (_, _) => LaunchAndClose(entry, asAdmin: true);
            menu.Items.Add(adminItem);

            var locItem = new MenuItem { Header = "Open File Location" };
            locItem.Click += (_, _) =>
            {
                CloseWithAnimation();
                LauncherService.OpenFileLocation(entry.FilePath);
            };
            menu.Items.Add(locItem);
        }

        menu.Items.Add(new Separator());

        if (folderContext is not null)
        {
            var removeFolderItem = new MenuItem { Header = "Remove from Folder" };
            removeFolderItem.Click += (_, _) =>
            {
                folderContext.Apps.RemoveAll(a =>
                    string.Equals(a.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a.Name, entry.Title, StringComparison.OrdinalIgnoreCase));
                if (folderContext.Apps.Count == 0)
                {
                    _config.StartMenuFolders.Remove(folderContext);
                    CloseFolderOverlay();
                }
                else
                {
                    RenderFolderApps();
                }
                _onStartPinsChanged();
                RefreshView();
            };
            menu.Items.Add(removeFolderItem);
        }
        else
        {
            bool isPinnedToStart = _config.StartMenuPinnedApps.Any(p =>
                string.Equals(p.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Name, entry.Title, StringComparison.OrdinalIgnoreCase));

            var containingFolder = _config.StartMenuFolders.FirstOrDefault(f => f.Apps.Any(a =>
                string.Equals(a.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a.Name, entry.Title, StringComparison.OrdinalIgnoreCase)));

            if (containingFolder is not null)
            {
                var removeFromGroupItem = new MenuItem { Header = $"Remove from \"{containingFolder.Name}\"" };
                removeFromGroupItem.Click += (_, _) =>
                {
                    containingFolder.Apps.RemoveAll(a =>
                        string.Equals(a.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.Name, entry.Title, StringComparison.OrdinalIgnoreCase));
                    if (containingFolder.Apps.Count == 0)
                        _config.StartMenuFolders.Remove(containingFolder);
                    _onStartPinsChanged();
                    RefreshView();
                };
                menu.Items.Add(removeFromGroupItem);
            }
            else
            {
                var pinStartItem = new MenuItem { Header = isPinnedToStart ? "Unpin from Start" : "Pin to Start" };
                pinStartItem.Click += (_, _) =>
                {
                    if (isPinnedToStart)
                    {
                        _config.StartMenuPinnedApps.RemoveAll(p =>
                            string.Equals(p.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.Name, entry.Title, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        _config.StartMenuPinnedApps.Add(new PinnedAppConfig
                        {
                            Name = entry.Title,
                            ExecutablePath = entry.FilePath
                        });
                    }
                    _onStartPinsChanged();
                    RefreshView();
                };
                menu.Items.Add(pinStartItem);
            }
        }

        bool isPinnedToDock = _config.PinnedApps.Any(p =>
            !p.IsSeparator &&
            (string.Equals(p.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(p.Name, entry.Title, StringComparison.OrdinalIgnoreCase)));

        if (!isPinnedToDock && !entry.FilePath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var pinDockItem = new MenuItem { Header = "Pin to Dock" };
            pinDockItem.Click += (_, _) =>
            {
                _config.PinnedApps.Add(new PinnedAppConfig
                {
                    Name = entry.Title,
                    ExecutablePath = entry.FilePath
                });
                _onDockPinsChanged();
            };
            menu.Items.Add(pinDockItem);
        }

        menu.Items.Add(new Separator());

        var hideItem = new MenuItem { Header = "Hide from Start Menu" };
        hideItem.Click += (_, _) =>
        {
            _config.StartMenuHiddenApps ??= [];
            if (!_config.StartMenuHiddenApps.Any(x => string.Equals(x, entry.Title, StringComparison.OrdinalIgnoreCase)))
                _config.StartMenuHiddenApps.Add(entry.Title);

            _config.StartMenuPinnedApps.RemoveAll(p =>
                string.Equals(p.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Name, entry.Title, StringComparison.OrdinalIgnoreCase));

            foreach (var f in _config.StartMenuFolders)
            {
                f.Apps.RemoveAll(a =>
                    string.Equals(a.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a.Name, entry.Title, StringComparison.OrdinalIgnoreCase));
            }

            if (_openFolder is not null)
                RenderFolderApps();

            _onStartPinsChanged();
            RefreshView();
        };
        menu.Items.Add(hideItem);

        menu.PlacementTarget = anchor;
        menu.IsOpen = true;
    }

    private void AddAppToFolder(LauncherEntry entry, StartMenuFolderConfig folder)
    {
        if (!folder.Apps.Any(a => string.Equals(a.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            folder.Apps.Add(new PinnedAppConfig
            {
                Name = entry.Title,
                ExecutablePath = entry.FilePath
            });
        }
        _config.StartMenuPinnedApps.RemoveAll(p =>
            string.Equals(p.ExecutablePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, entry.Title, StringComparison.OrdinalIgnoreCase));

        if (_config.StartMenuViewMode == StartMenuViewMode.SeparateTabs && _showingAllApps)
        {
            _showingAllApps = false;
            UpdateTabButtonsVisual();
        }
        _onStartPinsChanged();
        RefreshView();
    }

    private void ShowNamePrompt(string title, string initial, Action<string> onConfirm)
    {
        _namePromptCallback = onConfirm;
        NamePromptTitleText.Text = title;
        NamePromptBox.Text = initial;
        NamePromptOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() =>
        {
            NamePromptBox.Focus();
            NamePromptBox.SelectAll();
        });
    }

    private void CloseNamePrompt()
    {
        NamePromptOverlay.Visibility = Visibility.Collapsed;
        _namePromptCallback = null;
    }

    private void NamePromptSave_Click(object sender, RoutedEventArgs e)
    {
        string text = NamePromptBox.Text.Trim();
        var cb = _namePromptCallback;
        CloseNamePrompt();
        if (!string.IsNullOrWhiteSpace(text))
            cb?.Invoke(text);
    }

    private void NamePromptCancel_Click(object sender, RoutedEventArgs e) => CloseNamePrompt();

    private void NamePromptOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == NamePromptOverlay)
            CloseNamePrompt();
    }

    private void NamePromptBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NamePromptSave_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseNamePrompt();
            e.Handled = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshView();

    private void ClearSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }

    private void PinnedTabBtn_Click(object sender, RoutedEventArgs e)
    {
        _showingAllApps = false;
        UpdateTabButtonsVisual();
        RefreshView();
    }

    private void AllAppsTabBtn_Click(object sender, RoutedEventArgs e)
    {
        _showingAllApps = true;
        UpdateTabButtonsVisual();
        RefreshView();
    }

    private void GroupAlphaBtn_Click(object sender, RoutedEventArgs e)
    {
        _config.StartMenuGroupByAlphabet = !_config.StartMenuGroupByAlphabet;
        _onStartPinsChanged();
        UpdateTabButtonsVisual();
        RenderTiles();
    }

    private void ImportFromDockBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var p in _config.PinnedApps.Where(x => !x.IsSeparator && !x.IsFolder))
        {
            if (!_config.StartMenuPinnedApps.Any(s => string.Equals(s.ExecutablePath, p.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
            {
                _config.StartMenuPinnedApps.Add(new PinnedAppConfig
                {
                    Name = p.Name,
                    ExecutablePath = p.ExecutablePath,
                    Arguments = p.Arguments,
                    CustomIconPath = p.CustomIconPath
                });
            }
        }
        _onStartPinsChanged();
        RefreshView();
    }

    private void FolderExplorerBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseWithAnimation();
        Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    private void FolderDownloadsBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseWithAnimation();
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{downloads}\"") { UseShellExecute = true });
    }

    private void OurDockPrefsBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseWithAnimation();
        _openPreferences();
    }

    private void LockBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseWithAnimation();
        PowerService.LockScreen();
    }

    private void PowerBtn_Click(object sender, RoutedEventArgs e) => OpenPowerMenu(RailPowerBtn);

    private void CapsulePowerBtn_Click(object sender, RoutedEventArgs e) => OpenPowerMenu(CapsulePowerBtn);

    private void OpenPowerMenu(FrameworkElement anchor)
    {
        _suppressDeactivate = true;
        var menu = new ContextMenu();
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => _suppressDeactivate = false);

        var lockItem = new MenuItem { Header = "Lock" };
        lockItem.Click += (_, _) => { CloseWithAnimation(); PowerService.LockScreen(); };
        var sleepItem = new MenuItem { Header = "Sleep" };
        sleepItem.Click += (_, _) => { CloseWithAnimation(); PowerService.Sleep(); };
        var signOutItem = new MenuItem { Header = "Sign Out" };
        signOutItem.Click += (_, _) => { CloseWithAnimation(); PowerService.SignOut(); };
        var restartItem = new MenuItem { Header = "Restart" };
        restartItem.Click += (_, _) => { CloseWithAnimation(); PowerService.RestartWindows(); };
        var shutdownItem = new MenuItem { Header = "Shut Down" };
        shutdownItem.Click += (_, _) => { CloseWithAnimation(); PowerService.ShutDownWindows(); };

        menu.Items.Add(lockItem);
        menu.Items.Add(sleepItem);
        menu.Items.Add(signOutItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(restartItem);
        menu.Items.Add(shutdownItem);

        menu.PlacementTarget = anchor;
        menu.IsOpen = true;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (NamePromptOverlay.Visibility == Visibility.Visible)
                CloseNamePrompt();
            else if (FolderOverlay.Visibility == Visibility.Visible)
                CloseFolderOverlay();
            else if (!string.IsNullOrEmpty(SearchBox.Text))
                SearchBox.Text = string.Empty;
            else
                CloseWithAnimation();
            e.Handled = true;
            return;
        }

        if (_currentEntries.Count == 0 ||
            FolderOverlay.Visibility == Visibility.Visible ||
            NamePromptOverlay.Visibility == Visibility.Visible) return;

        if (e.Key == Key.Right)
        {
            _selectedIndex = Math.Min(_currentEntries.Count - 1, _selectedIndex + 1);
            UpdateSelectionHighlight();
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            _selectedIndex = Math.Max(0, _selectedIndex - 1);
            UpdateSelectionHighlight();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            int cols = GetActiveColumnCount();
            _selectedIndex = Math.Min(_currentEntries.Count - 1, _selectedIndex + cols);
            UpdateSelectionHighlight();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            int cols = GetActiveColumnCount();
            _selectedIndex = Math.Max(0, _selectedIndex - cols);
            UpdateSelectionHighlight();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && _selectedIndex >= 0 && _selectedIndex < _currentEntries.Count)
        {
            LaunchAndClose(_currentEntries[_selectedIndex]);
            e.Handled = true;
        }
    }

    private void OuterHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_config.StartMenuLayoutMode == StartMenuLayoutMode.CompactFloating || _isEditMode)
            return;

        if (FolderOverlay.Visibility == Visibility.Visible || NamePromptOverlay.Visibility == Visibility.Visible)
            return;

        if (e.OriginalSource is DependencyObject src &&
            (IsDescendantOf(src, SearchBarBorder) ||
             IsDescendantOf(src, FullscreenBottomCapsule) ||
             IsDescendantOf(src, FullscreenTabsPanel) ||
             IsDescendantOf(src, EditModeBanner)))
        {
            return;
        }

        CloseWithAnimation();
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node is not null)
        {
            if (ReferenceEquals(node, ancestor))
                return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_suppressDeactivate ||
            NamePromptOverlay.Visibility == Visibility.Visible ||
            FolderOverlay.Visibility == Visibility.Visible)
            return;
        CloseWithAnimation();
    }
}
