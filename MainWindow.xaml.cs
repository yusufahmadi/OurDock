using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Application = System.Windows.Application;
using Color = System.Windows.Media.Color;
using DataFormats = System.Windows.DataFormats;
using DragEventArgs = System.Windows.DragEventArgs;
using Orientation = System.Windows.Controls.Orientation;

namespace OurDock;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly ObservableCollection<DockItem> _pinnedItems = [];
    private readonly ObservableCollection<DockItem> _runningItems = [];
    private readonly List<DockItem> _allRunningItems = [];
    private readonly List<DockItem> _overflowItems = [];
    private int _overflowPage;
    private int _overflowTotalPages = 1;
    private readonly Dictionary<string, string> _resolvedExeCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _syncTimer;
    private readonly DispatcherTimer _edgeRevealTimer;
    private bool _isDockSlidingOut;
    private bool _isDockAnimating;
    private int _dockSlideToken;
    private readonly List<MainWindow> _secondaryDocks = [];
    private readonly Screen? _assignedScreen;
    private readonly bool _isPrimaryInstance;

    private DockConfig _config = new();
    private IntPtr _hwnd;
    private NotifyIcon? _trayIcon;
    private SettingsWindow? _settingsWindow;
    private DockMenuWindow? _activeMenuWindow;
    private WindowPreviewPopup? _previewPopup;
    private BlurBackdropWindow? _backdropWindow;
    private SpotlightWindow? _spotlightWindow;
    private StartMenuWindow? _startMenuWindow;
    private WindowsKeyHookService? _windowsKeyHook;
    private WallpaperSwitcherWindow? _wallpaperSwitcherWindow;
    private WindowManagerPopupWindow? _windowManagerWindow;
    private uint _shellHookMsg;
    private const int SpotlightHotkeyId = 9001;
    private const int WallpaperHotkeyId = 9002;
    private const int WindowManagerHotkeyId = 9003;
    private readonly List<TopBarWindow> _topBarWindows = [];
    private readonly DispatcherTimer _previewShowTimer;
    private readonly DispatcherTimer _previewHideTimer;
    private DockItem? _hoveredPreviewItem;
    private FrameworkElement? _hoveredPreviewAnchor;
    private bool _isSyncing;
    private bool _suppressLayoutSync;
    private bool _showingPinnedApps = true;
    private bool _isWaveRendering;
    private bool _isWaveHovering;
    private System.Windows.Point _waveCursorPos;
    private DateTime _lastWaveFrameUtc = DateTime.MinValue;
    private DateTime _hideGraceUntil = DateTime.MinValue;
    private string _lastScreenDevice = string.Empty;
    private System.Windows.Point _dragStartPoint;
    private DockItem? _draggedItem;
    private bool _isDraggingReorder;
    private bool _wasReordered;
    private bool? _lastRecycleBinEmpty;
    private bool? _appliedHideTaskbar;
    private int _appliedTopBarReservePx = -1;
    private BackdropStyle? _appliedBackdropStyle;
    private string? _appliedAppLogoPath;

    private double _tileSize = 48;
    private double _imageSize = 38;
    private CornerRadius _tileCornerRadius = new(12);
    private CornerRadius _pillCornerRadius = new(22);
    private CornerRadius _pillOuterCornerRadius = new(23);
    private Thickness _pillPadding = new(12, 8, 12, 6);
    private Thickness _itemMargin = new(5, 3, 5, 1);
    private double _separatorWidth = 1;
    private double _separatorHeight = 28;
    private Thickness _separatorMargin = new(6, 0, 6, 2);
    private Orientation _dockOrientation = Orientation.Horizontal;
    private System.Windows.Media.Brush _tileBackgroundBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    private System.Windows.Media.Brush _separatorBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    private System.Windows.Media.Brush _dockOuterBorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00));
    private System.Windows.Media.Brush _dockBorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
    private System.Windows.Media.Brush _runningDotBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF));
    private System.Windows.Media.Brush _activeDotBrush = new SolidColorBrush(Color.FromRgb(0x66, 0xD9, 0xFF));

    public double TileSize
    {
        get => _tileSize;
        set { if (Math.Abs(_tileSize - value) > 0.1) { _tileSize = value; OnPropertyChanged(); } }
    }

    public double ImageSize
    {
        get => _imageSize;
        set { if (Math.Abs(_imageSize - value) > 0.1) { _imageSize = value; OnPropertyChanged(); } }
    }

    public CornerRadius TileCornerRadius
    {
        get => _tileCornerRadius;
        set { if (_tileCornerRadius != value) { _tileCornerRadius = value; OnPropertyChanged(); } }
    }

    public CornerRadius PillCornerRadius
    {
        get => _pillCornerRadius;
        set { if (_pillCornerRadius != value) { _pillCornerRadius = value; OnPropertyChanged(); } }
    }

    public CornerRadius PillOuterCornerRadius
    {
        get => _pillOuterCornerRadius;
        set { if (_pillOuterCornerRadius != value) { _pillOuterCornerRadius = value; OnPropertyChanged(); } }
    }

    public Thickness PillPadding
    {
        get => _pillPadding;
        set { if (_pillPadding != value) { _pillPadding = value; OnPropertyChanged(); } }
    }

    public Thickness ItemMargin
    {
        get => _itemMargin;
        set { if (_itemMargin != value) { _itemMargin = value; OnPropertyChanged(); } }
    }

    public double SeparatorWidth
    {
        get => _separatorWidth;
        set { if (Math.Abs(_separatorWidth - value) > 0.1) { _separatorWidth = value; OnPropertyChanged(); } }
    }

    public double SeparatorHeight
    {
        get => _separatorHeight;
        set { if (Math.Abs(_separatorHeight - value) > 0.1) { _separatorHeight = value; OnPropertyChanged(); } }
    }

    public Thickness SeparatorMargin
    {
        get => _separatorMargin;
        set { if (_separatorMargin != value) { _separatorMargin = value; OnPropertyChanged(); } }
    }

    public Orientation DockOrientation
    {
        get => _dockOrientation;
        set { if (_dockOrientation != value) { _dockOrientation = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush TileBackgroundBrush
    {
        get => _tileBackgroundBrush;
        set { if (!Equals(_tileBackgroundBrush, value)) { _tileBackgroundBrush = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush SeparatorBrush
    {
        get => _separatorBrush;
        set { if (!Equals(_separatorBrush, value)) { _separatorBrush = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush DockOuterBorderBrush
    {
        get => _dockOuterBorderBrush;
        set { if (!Equals(_dockOuterBorderBrush, value)) { _dockOuterBorderBrush = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush DockBorderBrush
    {
        get => _dockBorderBrush;
        set { if (!Equals(_dockBorderBrush, value)) { _dockBorderBrush = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush RunningDotBrush
    {
        get => _runningDotBrush;
        set { if (!Equals(_runningDotBrush, value)) { _runningDotBrush = value; OnPropertyChanged(); } }
    }

    public System.Windows.Media.Brush ActiveDotBrush
    {
        get => _activeDotBrush;
        set { if (!Equals(_activeDotBrush, value)) { _activeDotBrush = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public MainWindow() : this(null, true)
    {
    }

    internal MainWindow(Screen? assignedScreen, bool isPrimaryInstance)
    {
        _assignedScreen = assignedScreen;
        _isPrimaryInstance = isPrimaryInstance;

        InitializeComponent();
        DataContext = this;

        PinnedItemsControl.ItemsSource = _pinnedItems;
        RunningItemsControl.ItemsSource = _runningItems;

        _syncTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2000)
        };
        _syncTimer.Tick += async (_, _) => await SyncWindowsAsync();

        // Fast edge poll so a hidden dock reveals instantly when the cursor touches its screen edge
        _edgeRevealTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _edgeRevealTimer.Tick += (_, _) =>
        {
            if (Visibility == Visibility.Visible || _config.AutoHideMode == AutoHideMode.Never)
                return;

            if (WindowTracker.IsCursorNearDockEdge(_config.Position, ResolveTargetScreen()))
                _ = SyncWindowsAsync();
        };
        _previewShowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _previewShowTimer.Tick += (_, _) =>
        {
            _previewShowTimer.Stop();
            ShowHoveredPreview();
        };

        _previewHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _previewHideTimer.Tick += (_, _) =>
        {
            _previewHideTimer.Stop();
            if (_previewPopup is { IsMouseOver: true }) return;
            _previewPopup?.HidePreview();
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

        int exStyle = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, exStyle | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);

        _config = ConfigManager.Load();
        ApplyVisualConfig();
        LoadPinnedApps();

        if (_isPrimaryInstance)
        {
            InitTrayIcon();
            SyncMultiDisplayWindows();
            RegisterHotkeysAndShellHook();
            _windowsKeyHook = new WindowsKeyHookService(Dispatcher);
            _windowsKeyHook.WindowsKeyTapped += () =>
            {
                if (_config.UseCustomStartMenu)
                    ToggleCustomStartMenu(Screen.FromPoint(System.Windows.Forms.Cursor.Position));
            };
            SyncWindowsKeyHook();
            LauncherService.WarmUpCache();
            NotificationCenterService.NewNotificationArrived += OnNewNotificationArrived;
            _ = NotificationCenterService.StartListeningAsync();
            _ = CheckForUpdatesOnStartupAsync();
        }

        PositionDock();
        WindowSnapshotService.SnapshotUpdated += OnSharedWindowSnapshotUpdated;
        WindowSnapshotService.Acquire();
        _snapshotAcquired = true;
        await SyncWindowsAsync();
        _syncTimer.Start();
        UpdateEdgeRevealTimerState();

        SizeChanged += (_, _) =>
        {
            if (!_suppressLayoutSync)
            {
                PositionDock(animate: IsLoaded && Visibility == Visibility.Visible);
                SyncBackdrop();
            }
        };
        LocationChanged += (_, _) => SyncBackdrop();
    }

    internal void ApplyExternalConfig(DockConfig config)
    {
        _config = config;
        ApplyVisualConfig();
        ResetAllDockHosts();
        LoadPinnedApps();
        _ = SyncWindowsAsync();
    }

    internal void ApplyLiveAppearanceConfig(DockConfig config)
    {
        _config = config;
        ApplyDockDimensionsAndOpacity();
    }

    private void ApplyDockDimensionsAndOpacity()
    {
        TileSize = Math.Clamp(_config.IconSize, 20, 64);
        ImageSize = _config.CleanIconStyle
            ? Math.Max(14, Math.Floor(TileSize - Math.Max(4, TileSize * 0.12)))
            : Math.Max(14, Math.Round(TileSize * 0.78));

        double tileRadius = Math.Clamp(TileSize * 0.25, 6, 16);
        TileCornerRadius = new CornerRadius(tileRadius);

        double pillRadius = BlurBackdropWindow.UsesBlurWindow(_config.BackdropStyle)
            ? (_config.CleanIconStyle ? Math.Clamp(TileSize * 0.36, 10, 20) : 8)
            : Math.Clamp(TileSize * 0.44, 12, 24);
        PillCornerRadius = new CornerRadius(pillRadius);
        PillOuterCornerRadius = new CornerRadius(pillRadius + 1);

        double padH = _config.CleanIconStyle ? (TileSize < 30 ? 7 : 10) : (TileSize < 30 ? 8 : 12);
        double padV = _config.CleanIconStyle ? (TileSize < 30 ? 4 : 5) : (TileSize < 30 ? 5 : 7);
        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;

        DockOrientation = isVertical ? Orientation.Vertical : Orientation.Horizontal;
        PillPadding = isVertical
            ? new Thickness(padV, padH, padV, padH)
            : new Thickness(padH, padV, padH, Math.Max(2, padV - 2));

        double itemGap = _config.CleanIconStyle ? (TileSize < 30 ? 2.5 : 3.5) : (TileSize < 30 ? 3 : 5);
        ItemMargin = isVertical
            ? new Thickness(2, itemGap, 2, itemGap)
            : new Thickness(itemGap, 3, itemGap, 1);

        if (isVertical)
        {
            SeparatorWidth = Math.Max(16, TileSize * 0.65);
            SeparatorHeight = 1;
            SeparatorMargin = new Thickness(0, 6, 0, 6);
        }
        else
        {
            SeparatorWidth = 1;
            SeparatorHeight = Math.Max(18, TileSize * 0.65);
            SeparatorMargin = new Thickness(6, 0, 6, 2);
        }

        StartSeparator.Width = SeparatorWidth;
        StartSeparator.Height = SeparatorHeight;
        StartSeparator.Margin = SeparatorMargin;

        DockSeparator.Width = SeparatorWidth;
        DockSeparator.Height = SeparatorHeight;
        DockSeparator.Margin = SeparatorMargin;

        RecycleBinSeparator.Width = SeparatorWidth;
        RecycleBinSeparator.Height = SeparatorHeight;
        RecycleBinSeparator.Margin = SeparatorMargin;

        OuterRoot.Margin = _config.Position switch
        {
            DockPosition.Top => new Thickness(20, 8, 20, 24),
            DockPosition.Left => new Thickness(8, 20, 24, 20),
            DockPosition.Right => new Thickness(24, 20, 8, 20),
            _ => new Thickness(20, 24, 20, 8)
        };

        var palette = DockSkinService.GetPalette(_config.DockSkin);
        AccentService.ApplyFromConfig(_config);
        if (!string.IsNullOrWhiteSpace(_config.UiFontFamily))
            FontFamily = new System.Windows.Media.FontFamily(_config.UiFontFamily);

        double rawAlpha = Math.Clamp(_config.DockOpacity, 0.25, 1.0);
        Color pillColor;
        if (_config.BackdropStyle == BackdropStyle.None)
        {
            // Keep alpha=1 so the pill remains hit-testable for right-click while visually transparent.
            pillColor = Color.FromArgb(1, 0, 0, 0);
        }
        else
        {
            double effectiveAlpha = _config.BackdropStyle == BackdropStyle.SolidGlass
                ? rawAlpha
                : rawAlpha * 0.45;
            byte alpha = (byte)(effectiveAlpha * 255);
            pillColor = Color.FromArgb(alpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B);
        }
        if (DockPill.Background is SolidColorBrush existingBrush && !existingBrush.IsFrozen)
            existingBrush.Color = pillColor;
        else
            DockPill.Background = new SolidColorBrush(pillColor);

        TileBackgroundBrush = _config.CleanIconStyle
            ? System.Windows.Media.Brushes.Transparent
            : CreateFrozenBrush(palette.TileBackgroundColor);
        SeparatorBrush = CreateFrozenBrush(palette.SeparatorColor);
        DockOuterBorderBrush = CreateFrozenBrush(palette.OuterRimColor);
        DockBorderBrush = CreateFrozenBrush(palette.PillBorderColor);
        RunningDotBrush = CreateFrozenBrush(palette.RunningDotColor);
        ActiveDotBrush = AccentService.GlowBrush;

        PositionDock();
        SyncBackdrop();
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void ApplyVisualConfig()
    {
        var rbVis = _config.ShowRecycleBin ? Visibility.Visible : Visibility.Collapsed;
        RecycleBinSeparator.Visibility = rbVis;
        RecycleBinContainer.Visibility = rbVis;

        var prefVis = _config.ShowPreferencesInDock ? Visibility.Visible : Visibility.Collapsed;
        PreferencesContainer.Visibility = prefVis;
        PreferencesSeparator.Visibility = (_config.ShowPreferencesInDock && !_config.ShowRecycleBin)
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_config.ShowRecycleBin && RecycleBinImage.Source is null)
        {
            bool empty = RecycleBinService.IsEmpty();
            _lastRecycleBinEmpty = empty;
            RecycleBinImage.Source = RecycleBinService.GetIcon(empty);
        }

        if (BlurBackdropWindow.UsesBlurWindow(_config.BackdropStyle))
        {
            bool created = _backdropWindow is null;
            _backdropWindow ??= new BlurBackdropWindow();
            if (created || _appliedBackdropStyle != _config.BackdropStyle)
            {
                _backdropWindow.ApplyBackdrop(_config.BackdropStyle);
                _appliedBackdropStyle = _config.BackdropStyle;
            }
        }
        else
        {
            _backdropWindow?.Hide();
            _appliedBackdropStyle = _config.BackdropStyle;
        }

        if (_isPrimaryInstance)
        {
            int topBarPx = _config.ShowTopBar ? GetTopBarHeightDevicePx() : 0;
            if (_appliedHideTaskbar != _config.HideWindowsTaskbar || _appliedTopBarReservePx != topBarPx)
            {
                TaskbarService.SetTaskbarVisible(!_config.HideWindowsTaskbar, topBarPx);
                _appliedHideTaskbar = _config.HideWindowsTaskbar;
                _appliedTopBarReservePx = topBarPx;
            }

            if (!string.Equals(_appliedAppLogoPath, _config.CustomAppLogoPath, StringComparison.Ordinal))
            {
                if (_trayIcon is not null)
                    _trayIcon.Icon = LoadAppIcon();
                if (_settingsWindow is { IsLoaded: true })
                    _settingsWindow.Icon = IconHelper.LoadCustomImage(_config.CustomAppLogoPath) ?? Icon;
                _appliedAppLogoPath = _config.CustomAppLogoPath;
            }
        }

        SyncTopBar();
        ApplyDockDimensionsAndOpacity();
    }

    private void SyncTopBar()
    {
        if (!_isPrimaryInstance) return;

        if (!_config.ShowTopBar)
        {
            foreach (var bar in _topBarWindows)
                bar.Close();
            _topBarWindows.Clear();
            return;
        }

        var screens = Screen.AllScreens;
        if (_topBarWindows.Count != screens.Length)
        {
            foreach (var bar in _topBarWindows)
                bar.Close();
            _topBarWindows.Clear();

            foreach (var screen in screens)
            {
                var bar = new TopBarWindow();
                bar.PreferencesRequested += OpenSettings;
                bar.WidgetSettingsRequested += OpenSettings;
                bar.RestartRequested += async () => await RestartDockAsync();
                bar.RestartAsAdminRequested += RestartAsAdministrator;
                bar.SpotlightRequested += OpenSpotlight;
                bar.WallpaperSwitcherRequested += OpenWallpaperSwitcher;
                bar.RightWidgetOrderChanged += order =>
                {
                    _config.TopBarRightOrder = [.. order];
                    ConfigManager.Save(_config);
                    SyncTopBar();
                };
                bar.WidgetConfigChanged += SyncTopBar;
                bar.HideTopBarRequested += () =>
                {
                    _config.ShowTopBar = false;
                    ConfigManager.Save(_config);
                    ApplyVisualConfig();
                    foreach (var sec in _secondaryDocks)
                        sec.ApplyExternalConfig(_config);
                };
                bar.QuitRequested += ExitApp;
                bar.Show();
                bar.UpdateConfig(_config, _hwnd, screen);
                _topBarWindows.Add(bar);
            }
        }
        else
        {
            for (int i = 0; i < screens.Length; i++)
            {
                _topBarWindows[i].UpdateConfig(_config, _hwnd, screens[i]);
            }
        }
    }

    private void SyncBackdrop()
    {
        if (_backdropWindow is null || _hwnd == IntPtr.Zero) return;
        if (_isDockAnimating)
            return;
        if (Visibility != Visibility.Visible || !BlurBackdropWindow.UsesBlurWindow(_config.BackdropStyle))
        {
            if (_backdropWindow.IsVisible)
                _backdropWindow.Hide();
            return;
        }

        _backdropWindow.SyncToPill(DockPill, _hwnd, PillCornerRadius.TopLeft);
    }

    private void SyncMultiDisplayWindows()
    {
        if (!_isPrimaryInstance) return;

        foreach (var sec in _secondaryDocks)
        {
            sec.Close();
        }
        _secondaryDocks.Clear();

        if (_config.MultiDisplayMode != MultiDisplayMode.AllDisplays)
            return;

        var primary = Screen.PrimaryScreen;
        foreach (var screen in Screen.AllScreens)
        {
            if (primary is not null &&
                string.Equals(screen.DeviceName, primary.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var sec = new MainWindow(screen, isPrimaryInstance: false);
            sec.Show();
            _secondaryDocks.Add(sec);
        }
    }

    private Screen ResolveTargetScreen()
    {
        if (_assignedScreen is not null)
            return _assignedScreen;

        if (_config.MultiDisplayMode == MultiDisplayMode.ActiveDisplayOnly)
            return WindowTracker.GetActiveScreen();

        return Screen.PrimaryScreen ?? Screen.AllScreens[0];
    }

    private bool ShouldShowPinnedAppsOnScreen(Screen targetScreen)
    {
        if (_config.MultiDisplayMode == MultiDisplayMode.PrimaryOnly ||
            _config.MultiDisplayPinnedAppsMode == MultiDisplayPinnedAppsMode.AllDisplays)
        {
            return true;
        }

        if (_config.MultiDisplayMode == MultiDisplayMode.ActiveDisplayOnly)
        {
            return Screen.PrimaryScreen is null ||
                   string.Equals(targetScreen.DeviceName, Screen.PrimaryScreen.DeviceName, StringComparison.OrdinalIgnoreCase);
        }

        return _isPrimaryInstance;
    }

    private void LoadPinnedApps(Screen? screen = null)
    {
        _pinnedItems.Clear();

        var targetScreen = screen ?? ResolveTargetScreen();
        bool showPinned = ShouldShowPinnedAppsOnScreen(targetScreen);
        _showingPinnedApps = showPinned;

        StartButtonContainer.Visibility = _config.ShowStartButton ? Visibility.Visible : Visibility.Collapsed;
        StartSeparator.Visibility = (_config.ShowStartButton && ((showPinned && _config.PinnedApps.Count > 0) || _runningItems.Count > 0))
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_config.ShowStartButton)
        {
            StartButtonImage.Source = IconHelper.LoadCustomImage(_config.CustomStartLogoPath)
                                      ?? IconHelper.CreateDefaultWindowsStartIcon();
        }

        if (!showPinned)
            return;

        foreach (var app in _config.PinnedApps)
        {
            if (app.IsSeparator)
            {
                _pinnedItems.Add(new DockItem
                {
                    Name = "Separator",
                    IsPinned = true,
                    IsSeparator = true
                });
                continue;
            }

            _pinnedItems.Add(new DockItem
            {
                Name = app.Name,
                ExecutablePath = app.ExecutablePath,
                Arguments = app.Arguments,
                IsPinned = true,
                IsFolder = app.IsFolder,
                Icon = IconHelper.LoadCustomImage(app.CustomIconPath)
                       ?? (app.IsFolder
                           ? IconHelper.GetIconForPath(app.ExecutablePath)
                           : IconHelper.GetIconForExecutable(app.ExecutablePath))
            });
        }
    }

    private TranslateTransform EnsureSlideTransform()
    {
        if (OuterRoot.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
            return existing;

        var slide = new TranslateTransform();
        OuterRoot.RenderTransform = slide;
        return slide;
    }

    private (double X, double Y) GetSlideHiddenOffset()
    {
        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;
        double distance = (isVertical ? OuterRoot.ActualWidth : OuterRoot.ActualHeight) + 24;

        return _config.Position switch
        {
            DockPosition.Top => (0, -distance),
            DockPosition.Left => (-distance, 0),
            DockPosition.Right => (distance, 0),
            _ => (0, distance)
        };
    }

    private void HideDockAnimated()
    {
        if (_isDockSlidingOut || Visibility != Visibility.Visible) return;

        _isDockSlidingOut = true;
        _isDockAnimating = true;
        int token = ++_dockSlideToken;
        _backdropWindow?.Hide();

        var slide = EnsureSlideTransform();
        var (offX, offY) = GetSlideHiddenOffset();
        var duration = TimeSpan.FromMilliseconds(170);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };

        var done = new DoubleAnimation(0.0, duration) { EasingFunction = ease };
        done.Completed += (_, _) =>
        {
            if (token != _dockSlideToken || !_isDockSlidingOut) return;

            _isDockSlidingOut = false;
            _isDockAnimating = false;
            Visibility = Visibility.Hidden;
            _backdropWindow?.Hide();
        };

        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offX, duration) { EasingFunction = ease });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offY, duration) { EasingFunction = ease });
        OuterRoot.BeginAnimation(OpacityProperty, done);
    }

    private void ShowDockAnimated(Screen targetScreen)
    {
        int token = ++_dockSlideToken;
        bool wasHidden = Visibility != Visibility.Visible;
        _isDockSlidingOut = false;
        _isDockAnimating = true;

        var slide = EnsureSlideTransform();

        if (wasHidden)
        {
            Visibility = Visibility.Visible;
            PositionDock(targetScreen);
            UpdateLayout();

            var (offX, offY) = GetSlideHiddenOffset();
            slide.X = offX;
            slide.Y = offY;
            OuterRoot.Opacity = 0.0;
        }

        var duration = TimeSpan.FromMilliseconds(wasHidden ? 230 : 140);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var fade = new DoubleAnimation(1.0, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (token != _dockSlideToken) return;

            OuterRoot.BeginAnimation(OpacityProperty, null);
            OuterRoot.Opacity = 1.0;
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            slide.BeginAnimation(TranslateTransform.YProperty, null);
            slide.X = 0;
            slide.Y = 0;
            _isDockAnimating = false;
            SyncBackdrop();
        };

        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, duration) { EasingFunction = ease });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, duration) { EasingFunction = ease });
        OuterRoot.BeginAnimation(OpacityProperty, fade);
    }

    private async Task SyncWindowsAsync()
    {
        if (_isSyncing || _activeMenuWindow is not null) return;
        _isSyncing = true;

        try
        {
            if (_isPrimaryInstance && _config.HideWindowsTaskbar)
                TaskbarService.EnsureTaskbarsHidden();

            var targetScreen = ResolveTargetScreen();
            bool screenChanged = !string.Equals(_lastScreenDevice, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase);

            var displayMode = _config.MultiDisplayMode;
            var appsMode = _config.MultiDisplayAppsMode;
            var targetDevice = targetScreen.DeviceName;
            bool isPrimary = displayMode == MultiDisplayMode.ActiveDisplayOnly
                ? (Screen.PrimaryScreen is null || string.Equals(targetDevice, Screen.PrimaryScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                : _isPrimaryInstance;

            var shared = WindowSnapshotService.Latest;
            var (shouldHide, windows, rbEmpty) = await Task.Run(() =>
            {
                bool hide = WindowTracker.ShouldAutoHide(_hwnd, _config.AutoHideMode, _config.Position, targetScreen);
                var list = hide
                    ? []
                    : WindowTracker.FilterWindowsForScreen(
                        shared.Windows,
                        displayMode,
                        appsMode,
                        targetDevice,
                        isPrimary);
                bool? empty = (!hide && _config.ShowRecycleBin) ? shared.RecycleBinEmpty : null;
                return (hide, list, empty);
            });

            if (rbEmpty.HasValue && rbEmpty.Value != _lastRecycleBinEmpty)
            {
                _lastRecycleBinEmpty = rbEmpty.Value;
                RecycleBinImage.Source = RecycleBinService.GetIcon(rbEmpty.Value);
            }

            if (shouldHide)
            {
                if (IsMouseOver || _previewPopup is { IsMouseOver: true } || DateTime.UtcNow < _hideGraceUntil)
                    return;

                if (Visibility == Visibility.Visible)
                    HideDockAnimated();
                UpdateEdgeRevealTimerState(forceHidden: true);
                return;
            }

            UpdateEdgeRevealTimerState(forceHidden: false);

            bool needsShow = Visibility != Visibility.Visible || _isDockSlidingOut;

            bool runningChanged = false;
            _suppressLayoutSync = true;
            try
            {
                bool showPinned = ShouldShowPinnedAppsOnScreen(targetScreen);
                if (showPinned != _showingPinnedApps)
                {
                    LoadPinnedApps(targetScreen);
                    runningChanged = true;
                }

                var matchedHandles = new HashSet<IntPtr>();
            foreach (var pinned in _pinnedItems)
            {
                if (pinned.IsStartButton || pinned.IsSeparator) continue;

                string pinnedExe = ResolveMatchExecutable(pinned.ExecutablePath);
                var matches = windows.Where(w =>
                    !string.IsNullOrEmpty(w.ExecutablePath) &&
                    !string.IsNullOrEmpty(pinnedExe) &&
                    string.Equals(w.ExecutablePath, pinnedExe, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (matches.Count > 0)
                {
                    var primaryMatch = matches.FirstOrDefault(m => m.IsForeground) ?? matches[0];
                    string oldBadge = pinned.BadgeText;
                    string newBadge = _config.ShowNotificationBadges ? BadgeHelper.ExtractBadgeText(matches) : string.Empty;
                    pinned.IsRunning = true;
                    pinned.IsActive = matches.Any(m => m.IsForeground);
                    pinned.IsMinimized = matches.All(m => m.IsMinimized);
                    pinned.WindowHandle = primaryMatch.Handle;
                    pinned.RunningWindows = matches;
                    pinned.BadgeText = newBadge;
                    if (_config.BounceIconOnAttention && !pinned.IsActive &&
                        !string.IsNullOrEmpty(newBadge) && newBadge != oldBadge)
                    {
                        PlayAttentionBounce(pinned);
                    }
                    if (pinned.Icon is null)
                        pinned.Icon = IconHelper.GetIconForExecutable(primaryMatch.ExecutablePath, primaryMatch.Handle);

                    foreach (var w in matches)
                        matchedHandles.Add(w.Handle);
                }
                else
                {
                    pinned.IsRunning = false;
                    pinned.IsActive = false;
                    pinned.IsMinimized = false;
                    pinned.WindowHandle = IntPtr.Zero;
                    pinned.RunningWindows = [];
                    pinned.BadgeText = string.Empty;
                }
            }

            var unpinnedGroups = windows
                .Where(w => !matchedHandles.Contains(w.Handle))
                .GroupBy(w => string.IsNullOrEmpty(w.ExecutablePath) ? w.Handle.ToString() : w.ExecutablePath.ToLowerInvariant())
                .Select(g => g.ToList())
                .ToList();

            for (int i = _allRunningItems.Count - 1; i >= 0; i--)
            {
                var item = _allRunningItems[i];
                bool stillExists = unpinnedGroups.Any(group =>
                {
                    var rep = group[0];
                    return (!string.IsNullOrEmpty(rep.ExecutablePath) &&
                            string.Equals(rep.ExecutablePath, item.ExecutablePath, StringComparison.OrdinalIgnoreCase)) ||
                           group.Any(w => w.Handle == item.WindowHandle);
                });

                if (!stillExists)
                {
                    _allRunningItems.RemoveAt(i);
                    runningChanged = true;
                }
            }

            foreach (var group in unpinnedGroups)
            {
                var rep = group.FirstOrDefault(x => x.IsForeground) ?? group[0];
                var existing = _allRunningItems.FirstOrDefault(item =>
                    (!string.IsNullOrEmpty(rep.ExecutablePath) &&
                     string.Equals(item.ExecutablePath, rep.ExecutablePath, StringComparison.OrdinalIgnoreCase)) ||
                    group.Any(w => w.Handle == item.WindowHandle));

                if (existing is not null)
                {
                    string oldBadge = existing.BadgeText;
                    string newBadge = _config.ShowNotificationBadges ? BadgeHelper.ExtractBadgeText(group) : string.Empty;
                    existing.WindowHandle = rep.Handle;
                    existing.IsActive = group.Any(w => w.IsForeground);
                    existing.IsMinimized = group.All(w => w.IsMinimized);
                    existing.IsRunning = true;
                    existing.Name = rep.ProcessName;
                    existing.RunningWindows = group;
                    existing.BadgeText = newBadge;
                    if (_config.BounceIconOnAttention && !existing.IsActive &&
                        !string.IsNullOrEmpty(newBadge) && newBadge != oldBadge)
                    {
                        PlayAttentionBounce(existing);
                    }
                }
                else
                {
                    runningChanged = true;
                    _allRunningItems.Add(new DockItem
                    {
                        Name = rep.ProcessName,
                        ExecutablePath = rep.ExecutablePath,
                        IsPinned = false,
                        IsRunning = true,
                        IsActive = group.Any(w => w.IsForeground),
                        IsMinimized = group.All(w => w.IsMinimized),
                        WindowHandle = rep.Handle,
                        RunningWindows = group,
                        BadgeText = _config.ShowNotificationBadges ? BadgeHelper.ExtractBadgeText(group) : string.Empty,
                        Icon = IconHelper.GetIconForExecutable(rep.ExecutablePath, rep.Handle)
                    });
                }
            }

            ApplyOverflowSplit(targetScreen, ref runningChanged);

            var sepVis = (_pinnedItems.Count > 0 && (_runningItems.Count > 0 || _overflowItems.Count > 0))
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (DockSeparator.Visibility != sepVis)
            {
                DockSeparator.Visibility = sepVis;
                runningChanged = true;
            }

            var startSepVis = (_config.ShowStartButton && (_pinnedItems.Count > 0 || _runningItems.Count > 0 || _overflowItems.Count > 0))
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (StartSeparator.Visibility != startSepVis)
            {
                StartSeparator.Visibility = startSepVis;
                runningChanged = true;
            }
            }
            finally
            {
                _suppressLayoutSync = false;
            }

            if (screenChanged || runningChanged)
            {
                _lastScreenDevice = targetScreen.DeviceName;
                UpdateLayout();
                PositionDock(targetScreen);
                SyncBackdrop();
            }

            if (needsShow)
            {
                _hideGraceUntil = DateTime.UtcNow.AddSeconds(1.5);
                ShowDockAnimated(targetScreen);
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private bool _snapshotAcquired;
    private void ReleaseSnapshotIfAcquired()
    {
        if (!_snapshotAcquired) return;
        _snapshotAcquired = false;
        WindowSnapshotService.SnapshotUpdated -= OnSharedWindowSnapshotUpdated;
        WindowSnapshotService.Release();
    }

    private void OnSharedWindowSnapshotUpdated()
    {
        _ = SyncWindowsAsync();
    }

    private void UpdateEdgeRevealTimerState(bool? forceHidden = null)
    {
        bool shouldPollEdge = _config.AutoHideMode != AutoHideMode.Never &&
                              (forceHidden ?? (Visibility != Visibility.Visible));
        if (shouldPollEdge)
        {
            if (!_edgeRevealTimer.IsEnabled)
                _edgeRevealTimer.Start();
        }
        else if (_edgeRevealTimer.IsEnabled)
        {
            _edgeRevealTimer.Stop();
        }
    }

    private string ResolveMatchExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        if (_resolvedExeCache.TryGetValue(path, out var cached))
            return cached;

        string resolved = path;
        if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var (targetPath, _, _) = ShortcutResolver.Resolve(path);
            if (!string.IsNullOrWhiteSpace(targetPath) &&
                !string.Equals(Path.GetExtension(targetPath), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                resolved = targetPath;
            }
            else if (Path.GetFileNameWithoutExtension(path).Contains("Explorer", StringComparison.OrdinalIgnoreCase))
            {
                resolved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            }
        }

        _resolvedExeCache[path] = resolved;
        return resolved;
    }

    private void ApplyOverflowSplit(Screen targetScreen, ref bool runningChanged)
    {
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;
        double maxLength = isVertical
            ? (targetScreen.WorkingArea.Height / dpiY) * 0.80
            : (targetScreen.WorkingArea.Width / dpiX) * 0.80;

        double gap = TileSize < 30 ? 6 : 10;
        double slotSize = TileSize + gap;
        int sepCount = _pinnedItems.Count(p => p.IsSeparator);
        int pinnedAppCount = _pinnedItems.Count - sepCount;

        double fixedUsed = 64
            + (_config.ShowStartButton ? slotSize + 13 : 0)
            + (_config.ShowRecycleBin ? slotSize + 13 : 0)
            + (_config.ShowPreferencesInDock ? slotSize + (_config.ShowRecycleBin ? 0 : 13) : 0)
            + (pinnedAppCount * slotSize)
            + (sepCount * 13)
            + (_pinnedItems.Count > 0 && _allRunningItems.Count > 0 ? 13 : 0);

        double availableForRunning = maxLength - fixedUsed;
        bool hasOverflow = _allRunningItems.Count * slotSize > availableForRunning;

        List<DockItem> targetVisible;
        if (!hasOverflow)
        {
            _overflowPage = 0;
            _overflowTotalPages = 1;
            _overflowItems.Clear();
            targetVisible = [.. _allRunningItems];
        }
        else
        {
            int pageSize = Math.Max(1, (int)Math.Floor((availableForRunning - slotSize) / slotSize));
            _overflowTotalPages = Math.Max(1, (int)Math.Ceiling((double)_allRunningItems.Count / pageSize));
            _overflowPage = Math.Clamp(_overflowPage, 0, _overflowTotalPages - 1);

            int start = _overflowPage * pageSize;
            targetVisible = _allRunningItems.Skip(start).Take(pageSize).ToList();

            _overflowItems.Clear();
            for (int i = 0; i < _allRunningItems.Count; i++)
            {
                if (i < start || i >= start + targetVisible.Count)
                    _overflowItems.Add(_allRunningItems[i]);
            }
        }

        bool sameVisible = _runningItems.Count == targetVisible.Count &&
                           Enumerable.Range(0, targetVisible.Count).All(i => ReferenceEquals(_runningItems[i], targetVisible[i]));
        if (!sameVisible)
        {
            _runningItems.Clear();
            foreach (var item in targetVisible)
                _runningItems.Add(item);
            runningChanged = true;
        }

        var backVis = (hasOverflow && _overflowPage == 0) ? Visibility.Visible : Visibility.Collapsed;
        var frontVis = (hasOverflow && _overflowPage > 0) ? Visibility.Visible : Visibility.Collapsed;

        if (OverflowContainer.Visibility != backVis)
        {
            OverflowContainer.Visibility = backVis;
            runningChanged = true;
        }
        if (OverflowFrontContainer.Visibility != frontVis)
        {
            OverflowFrontContainer.Visibility = frontVis;
            runningChanged = true;
        }

        if (hasOverflow)
        {
            OverflowCountText.Text = _overflowItems.Count.ToString();
            OverflowFrontCountText.Text = $"{_overflowPage + 1}/{_overflowTotalPages}";
        }
    }

    private void OverflowButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CycleOverflowPage(1);
    }

    private void Dock_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_overflowTotalPages <= 1) return;
        int step = e.Delta < 0 ? 1 : -1;
        CycleOverflowPage(step);
        e.Handled = true;
    }

    private void CycleOverflowPage(int step)
    {
        if (_overflowTotalPages <= 1) return;

        _overflowPage = (_overflowPage + step + _overflowTotalPages) % _overflowTotalPages;
        bool changed = false;
        var screen = ResolveTargetScreen();
        ApplyOverflowSplit(screen, ref changed);
        if (changed)
        {
            UpdateLayout();
            PositionDock(screen);
            SyncBackdrop();
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            await Task.Delay(8000);
            if (!_config.AutoCheckForUpdates) return;
            if (_config.LastUpdateCheckUtc is not null &&
                (DateTime.UtcNow - _config.LastUpdateCheckUtc.Value).TotalHours < 12)
            {
                return;
            }

            var res = await UpdateCheckerService.CheckForUpdatesAsync();
            if (!res.Success) return;

            _config.LastUpdateCheckUtc = DateTime.UtcNow;
            ConfigManager.Save(_config);

            if (!res.UpdateAvailable) return;

            await Dispatcher.InvokeAsync(async () =>
            {
                bool hasDirectAsset = !string.IsNullOrWhiteSpace(res.DownloadUrl);
                string body = hasDirectAsset
                    ? $"OurDock v{res.LatestVersion} is available (current: v{res.CurrentVersion}).\n\nDownload and install now? OurDock will replace itself and restart automatically."
                    : $"OurDock v{res.LatestVersion} is available (current: v{res.CurrentVersion}).\n\nOpen the GitHub Releases page to download?";

                if (!ModernDialogWindow.Confirm(
                    "Update Available",
                    body,
                    confirmText: hasDirectAsset ? "Update Now" : "Open Releases",
                    cancelText: "Later",
                    glyph: "\uE896"))
                {
                    return;
                }

                if (!hasDirectAsset)
                {
                    UpdateCheckerService.OpenUrl(res.ReleaseUrl);
                    return;
                }

                var (ok, stagedExe, err) = await UpdateCheckerService.DownloadUpdateAsync(res);
                if (!ok)
                {
                    ModernDialogWindow.Alert("Update Failed", $"Could not download update:\n{err}", okText: "OK", glyph: "\uE7BA");
                    return;
                }

                if (!UpdateCheckerService.ApplyUpdateAndRestart(stagedExe, out string applyErr))
                {
                    ModernDialogWindow.Alert("Update Failed", $"Could not apply update:\n{applyErr}", okText: "OK", glyph: "\uE7BA");
                }
            });
        }
        catch (Exception ex)
        {
            LogService.Warn("Updater", "Startup update check failed", ex);
        }
    }

    private void PositionDock(Screen? screen = null, bool animate = false)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        var target = screen ?? ResolveTargetScreen();
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var wa = _config.HideWindowsTaskbar ? target.Bounds : target.WorkingArea;
        double left = wa.Left * dpiX;
        double top = wa.Top * dpiY;
        double width = wa.Width * dpiX;
        double height = wa.Height * dpiY;
        double offset = _config.BottomOffset;

        double targetLeft;
        double targetTop;
        switch (_config.Position)
        {
            case DockPosition.Top:
                targetLeft = left + (width - ActualWidth) / 2.0;
                targetTop = top - 8 + offset + (_config.ShowTopBar ? Math.Clamp(_config.TopBarHeight, 24, 48) : 0);
                break;

            case DockPosition.Left:
                targetLeft = left - 8 + offset;
                targetTop = top + (height - ActualHeight) / 2.0;
                break;

            case DockPosition.Right:
                targetLeft = left + width - ActualWidth + 8 - offset;
                targetTop = top + (height - ActualHeight) / 2.0;
                break;

            case DockPosition.Bottom:
            default:
                targetLeft = left + (width - ActualWidth) / 2.0;
                targetTop = top + height - ActualHeight + 8 - offset;
                break;
        }

        if (animate && !double.IsNaN(Left) && !double.IsNaN(Top) &&
            (Math.Abs(Left - targetLeft) > 2.0 || Math.Abs(Top - targetTop) > 2.0))
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(130);
            if (Math.Abs(Left - targetLeft) > 1.0)
                BeginAnimation(LeftProperty, new DoubleAnimation(Left, targetLeft, dur) { EasingFunction = ease });
            if (Math.Abs(Top - targetTop) > 1.0)
                BeginAnimation(TopProperty, new DoubleAnimation(Top, targetTop, dur) { EasingFunction = ease });
        }
        else
        {
            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);
            Left = targetLeft;
            Top = targetTop;
        }
    }

    private (double LiftX, double LiftY) GetLiftVector(double magnitude)
    {
        return _config.Position switch
        {
            DockPosition.Top => (0, magnitude),
            DockPosition.Left => (magnitude, 0),
            DockPosition.Right => (-magnitude, 0),
            _ => (0, -magnitude)
        };
    }

    private void DockItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_config.LockIconDragging) return;
        if (sender is not FrameworkElement { DataContext: DockItem item }) return;
        if (!item.IsPinned || item.IsStartButton) return;

        _dragStartPoint = e.GetPosition(DockPill);
        _draggedItem = item;
        _isDraggingReorder = false;
        _wasReordered = false;
    }

    private void DockItem_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggedItem is null || e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement container) return;

        var currentPos = e.GetPosition(DockPill);
        if (!_isDraggingReorder)
        {
            if (Math.Abs(currentPos.X - _dragStartPoint.X) < 6 &&
                Math.Abs(currentPos.Y - _dragStartPoint.Y) < 6)
            {
                return;
            }

            _isDraggingReorder = true;
            _wasReordered = true;
            _previewShowTimer.Stop();
            _previewPopup?.HidePreview();
            container.CaptureMouse();
        }

        int currentIdx = _pinnedItems.IndexOf(_draggedItem);
        if (currentIdx < 0) return;

        int targetIdx = GetPinnedIndexAtPosition(e.GetPosition(PinnedItemsControl));
        if (targetIdx < 0 || targetIdx == currentIdx || targetIdx >= _pinnedItems.Count)
            return;

        _pinnedItems.Move(currentIdx, targetIdx);

        if (currentIdx < _config.PinnedApps.Count && targetIdx < _config.PinnedApps.Count)
        {
            var moved = _config.PinnedApps[currentIdx];
            _config.PinnedApps.RemoveAt(currentIdx);
            _config.PinnedApps.Insert(targetIdx, moved);
        }
    }

    private void DockItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement container && container.IsMouseCaptured)
            container.ReleaseMouseCapture();

        if (_isDraggingReorder)
        {
            _isDraggingReorder = false;
            _draggedItem = null;
            ConfigManager.Save(_config);
            foreach (var sec in _secondaryDocks)
                sec.ApplyExternalConfig(_config);
            e.Handled = true;
            return;
        }

        _draggedItem = null;
    }

    private int GetPinnedIndexAtPosition(System.Windows.Point posInItemsControl)
    {
        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;

        for (int i = 0; i < _pinnedItems.Count; i++)
        {
            if (PinnedItemsControl.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement elem)
                continue;

            var topLeft = elem.TransformToAncestor(PinnedItemsControl).Transform(new System.Windows.Point(0, 0));
            if (isVertical)
            {
                if (posInItemsControl.Y >= topLeft.Y && posInItemsControl.Y <= topLeft.Y + elem.ActualHeight)
                    return i;
            }
            else
            {
                if (posInItemsControl.X >= topLeft.X && posInItemsControl.X <= topLeft.X + elem.ActualWidth)
                    return i;
            }
        }

        return -1;
    }

    private void DockItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (_wasReordered)
        {
            _wasReordered = false;
            return;
        }

        if (sender is not FrameworkElement container || container.DataContext is not DockItem item)
            return;
        if (item.IsSeparator) return;

        _hideGraceUntil = DateTime.UtcNow.AddSeconds(2.0);
        HideDockTooltip();
        _previewShowTimer.Stop();
        _previewPopup?.HidePreview();

        if (FindIconHost(container) is { } host)
            PlayClickPulse(host);

        if (item.IsStartButton)
        {
            OpenWindowsStartMenu(ResolveTargetScreen());
            if (FindIconHost(container) is { } startHost)
            {
                _ = Dispatcher.BeginInvoke(async () =>
                {
                    await Task.Delay(240);
                    AnimateHost(startHost, 1.0, 0, 0, 180, new QuinticEase { EasingMode = EasingMode.EaseOut });
                });
            }
            return;
        }

        if (item.IsFolder)
        {
            var stack = new FolderStackPopupWindow(item.ExecutablePath, item.Name, _config.DockSkin);
            stack.ShowNearAnchor(container, ResolveTargetScreen(), _config.Position);
            return;
        }

        if (item.IsRunning && item.RunningWindows.Count > 1)
        {
            // Cycle to the next open window if one is currently active, otherwise activate the primary window
            int activeIdx = item.RunningWindows.FindIndex(w => w.IsForeground);
            var target = activeIdx >= 0
                ? item.RunningWindows[(activeIdx + 1) % item.RunningWindows.Count]
                : item.RunningWindows[0];
            WindowTracker.ActivateOrToggleWindow(target.Handle);
        }
        else if (item.IsRunning && item.WindowHandle != IntPtr.Zero)
        {
            WindowTracker.ActivateOrToggleWindow(item.WindowHandle);
        }
        else
        {
            LaunchItem(item);
        }
    }

    private void DockItem_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        if (sender is not FrameworkElement container || container.DataContext is not DockItem item) return;
        if (item.IsSeparator || item.IsStartButton) return;

        e.Handled = true;
        HideDockTooltip();
        if (FindIconHost(container) is { } host)
            PlayClickPulse(host);

        if (item.IsFolder)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{item.ExecutablePath}\"")
                {
                    UseShellExecute = true
                });
            }
            catch { }
            return;
        }

        if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
            LaunchItem(item);
    }

    private void DockItem_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            sender is FrameworkElement { DataContext: DockItem { IsSeparator: false, IsStartButton: false, IsFolder: false } })
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void DockItem_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (sender is not FrameworkElement container || container.DataContext is not DockItem item) return;
        if (item.IsSeparator || item.IsStartButton || item.IsFolder) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;

        e.Handled = true;
        if (FindIconHost(container) is { } host)
            PlayClickPulse(host);

        string joinedArgs = string.Join(" ", files.Select(f => $"\"{f}\""));
        string fullArgs = string.IsNullOrWhiteSpace(item.Arguments)
            ? joinedArgs
            : $"{item.Arguments} {joinedArgs}";
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.ExecutablePath, fullArgs)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            LaunchItem(item);
        }
    }

    private void DockItem_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_activeMenuWindow is not null || _isDraggingReorder) return;
        if (sender is not FrameworkElement container) return;
        if (container.DataContext is DockItem { IsSeparator: true }) return;

        ShowDockTooltip(container);

        _previewHideTimer.Stop();
        if (container.DataContext is DockItem item &&
            item.IsRunning &&
            !item.IsStartButton &&
            item.RunningWindows.Count > 0)
        {
            _hoveredPreviewItem = item;
            _hoveredPreviewAnchor = container;
            _previewShowTimer.Stop();
            _previewShowTimer.Start();
        }
        else
        {
            _previewShowTimer.Stop();
            _previewHideTimer.Start();
        }

        switch (_config.AnimationStyle)
        {
            case DockAnimationStyle.ScaleUp:
                if (FindIconHost(container) is { } scaleHost)
                {
                    var (lx, ly) = GetLiftVector(6);
                    AnimateHost(scaleHost, 1.28, lx, ly, 190, new QuinticEase { EasingMode = EasingMode.EaseOut });
                }
                break;

            case DockAnimationStyle.Bounce:
                if (FindIconHost(container) is { } bounceHost)
                {
                    var (lx, ly) = GetLiftVector(10);
                    AnimateHost(bounceHost, 1.24, lx, ly, 260, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 });
                }
                break;

            case DockAnimationStyle.GlowLift:
                if (FindIconHost(container) is { } glowHost)
                {
                    var (lx, ly) = GetLiftVector(5);
                    AnimateHost(glowHost, 1.18, lx, ly, 170, new CubicEase { EasingMode = EasingMode.EaseOut });
                    SetGlowState(glowHost, true);
                }
                break;

            case DockAnimationStyle.NeighborWave:
                break;
        }
    }

    private void DockItem_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        HideDockTooltip();
        if (_activeMenuWindow is not null) return;
        if (sender is not FrameworkElement container) return;

        _previewShowTimer.Stop();
        _previewHideTimer.Start();

        if (_config.AnimationStyle == DockAnimationStyle.NeighborWave) return;

        if (FindIconHost(container) is { } host)
        {
            AnimateHost(host, 1.0, 0, 0, 210, new QuinticEase { EasingMode = EasingMode.EaseOut });
            if (_config.AnimationStyle == DockAnimationStyle.GlowLift)
                SetGlowState(host, false);
        }
    }

    private void DockPill_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_activeMenuWindow is not null) return;
        if (_config.AnimationStyle != DockAnimationStyle.NeighborWave) return;

        _waveCursorPos = e.GetPosition(DockPill);
        _isWaveHovering = true;

        if (!_isWaveRendering)
        {
            _isWaveRendering = true;
            _lastWaveFrameUtc = DateTime.UtcNow;
            CompositionTarget.Rendering += OnWaveRendering;
        }
    }

    private void DockPill_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_activeMenuWindow is not null) return;
        if (_config.AnimationStyle != DockAnimationStyle.NeighborWave) return;
        _isWaveHovering = false;
    }

    private void OnWaveRendering(object? sender, EventArgs e)
    {
        if (_config.AnimationStyle != DockAnimationStyle.NeighborWave)
        {
            StopWaveRendering();
            ResetAllDockHosts();
            return;
        }

        var hosts = GetAllDockIconHosts();
        if (hosts.Count == 0)
        {
            StopWaveRendering();
            return;
        }

        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;
        double radius = Math.Max(40, TileSize * 1.75);
        double twoSigmaSq = 2.0 * radius * radius;
        var now = DateTime.UtcNow;
        double dt = _lastWaveFrameUtc == DateTime.MinValue
            ? 0.016
            : Math.Clamp((now - _lastWaveFrameUtc).TotalSeconds, 0.001, 0.05);
        _lastWaveFrameUtc = now;
        double lerp = 1.0 - Math.Exp(-14.0 * dt);
        bool anyMoving = false;

        foreach (var host in hosts)
        {
            if (host.ActualWidth <= 0) continue;

            var (scale, translate) = EnsureMutableTransform(host);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            translate.BeginAnimation(TranslateTransform.XProperty, null);
            translate.BeginAnimation(TranslateTransform.YProperty, null);

            double targetScale = 1.0;
            double targetX = 0.0;
            double targetY = 0.0;

            if (_isWaveHovering)
            {
                var center = host.TransformToAncestor(DockPill).Transform(
                    new System.Windows.Point(host.ActualWidth / 2.0, host.ActualHeight / 2.0));
                double restX = center.X - translate.X;
                double restY = center.Y - translate.Y;
                double dist = isVertical ? (_waveCursorPos.Y - restY) : (_waveCursorPos.X - restX);
                double factor = Math.Exp(-(dist * dist) / twoSigmaSq);
                if (factor < 0.01) factor = 0;

                targetScale = 1.0 + (0.36 * factor);
                (targetX, targetY) = GetLiftVector(8.0 * factor);
            }

            double nextScale = scale.ScaleX + (targetScale - scale.ScaleX) * lerp;
            double nextX = translate.X + (targetX - translate.X) * lerp;
            double nextY = translate.Y + (targetY - translate.Y) * lerp;

            if (Math.Abs(targetScale - nextScale) > 0.002 ||
                Math.Abs(targetX - nextX) > 0.05 ||
                Math.Abs(targetY - nextY) > 0.05)
            {
                anyMoving = true;
            }
            else
            {
                nextScale = targetScale;
                nextX = targetX;
                nextY = targetY;
            }

            scale.ScaleX = nextScale;
            scale.ScaleY = nextScale;
            translate.X = nextX;
            translate.Y = nextY;
        }

        if (!_isWaveHovering && !anyMoving)
        {
            StopWaveRendering();
        }
    }

    private void StopWaveRendering()
    {
        if (_isWaveRendering)
        {
            CompositionTarget.Rendering -= OnWaveRendering;
            _isWaveRendering = false;
        }
    }

    private void ResetAllDockHosts()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var host in GetAllDockIconHosts())
        {
            AnimateHost(host, 1.0, 0, 0, 160, ease);
            SetGlowState(host, false);
        }
    }

    private List<Border> GetAllDockIconHosts()
    {
        var list = new List<Border>();
        if (StartButtonContainer.Visibility == Visibility.Visible)
            list.Add(StartButtonIconHost);
        CollectHosts(PinnedItemsControl, list);
        CollectHosts(RunningItemsControl, list);
        if (RecycleBinContainer.Visibility == Visibility.Visible)
            list.Add(IconHost);
        return list;
    }

    private static void CollectHosts(ItemsControl control, List<Border> results)
    {
        for (int i = 0; i < control.Items.Count; i++)
        {
            if (control.ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject container &&
                FindIconHost(container) is { } host)
            {
                results.Add(host);
            }
        }
    }

    private static Border? FindIconHost(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Border border && border.Name == "IconHost")
                return border;

            var nested = FindIconHost(child);
            if (nested is not null)
                return nested;
        }
        return null;
    }

    private static (ScaleTransform Scale, TranslateTransform Translate) EnsureMutableTransform(Border host)
    {
        if (host.RenderTransform is TransformGroup group &&
            !group.IsFrozen &&
            group.Children.Count >= 2 &&
            group.Children[0] is ScaleTransform s && !s.IsFrozen &&
            group.Children[1] is TranslateTransform t && !t.IsFrozen)
        {
            return (s, t);
        }

        var scale = new ScaleTransform(1, 1);
        var translate = new TranslateTransform(0, 0);
        var newGroup = new TransformGroup();
        newGroup.Children.Add(scale);
        newGroup.Children.Add(translate);
        host.RenderTransform = newGroup;
        return (scale, translate);
    }

    private static void AnimateHost(Border host, double targetScale, double targetX, double targetY, int durationMs, IEasingFunction easing)
    {
        var (scale, translate) = EnsureMutableTransform(host);

        var duration = TimeSpan.FromMilliseconds(durationMs);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, duration) { EasingFunction = easing });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(targetY, duration) { EasingFunction = easing });
    }

    private static void SetGlowState(Border host, bool active)
    {
        if (active)
        {
            host.BorderBrush = new SolidColorBrush(AccentService.GlowWithAlpha(0xCC));
            host.Background = new SolidColorBrush(AccentService.GlowWithAlpha(0x45));
        }
        else
        {
            host.BorderBrush = System.Windows.Media.Brushes.Transparent;
            host.ClearValue(Border.BackgroundProperty);
        }
    }

    private void PlayClickPulse(Border host)
    {
        var (_, translate) = EnsureMutableTransform(host);
        var (peakX, peakY) = GetLiftVector(12);

        var prop = (_config.Position is DockPosition.Left or DockPosition.Right)
            ? TranslateTransform.XProperty
            : TranslateTransform.YProperty;
        double peak = (_config.Position is DockPosition.Left or DockPosition.Right) ? peakX : peakY;

        var bounce = new DoubleAnimationUsingKeyFrames();
        bounce.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        translate.BeginAnimation(prop, bounce);
    }

    private void RecycleBin_Click(object sender, MouseButtonEventArgs e)
    {
        _hideGraceUntil = DateTime.UtcNow.AddSeconds(2.0);
        PlayClickPulse(IconHost);
        RecycleBinService.Open(ResolveTargetScreen());
    }

    private void RecycleBin_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Open Recycle Bin", () => RecycleBinService.Open(ResolveTargetScreen()));
        menu.AddItem("Empty Recycle Bin", () =>
        {
            RecycleBinService.Empty(_hwnd);
            _lastRecycleBinEmpty = null;
            _ = SyncWindowsAsync();
        }, isDestructive: true);

        ShowDockMenuWindow(menu);
        e.Handled = true;
    }

    private void PreferencesDockItem_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenSettings();
    }

    private void PreferencesDockItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = new DockMenuWindow();
        menu.AddItem("Open Preferences", OpenSettings);
        menu.AddSeparator();
        menu.AddItem("Quit", ExitApp, isDestructive: true);
        ShowDockMenuWindow(menu);
    }

    private void SyncWindowsKeyHook()
    {
        if (!_isPrimaryInstance || _windowsKeyHook is null) return;
        _windowsKeyHook.SetEnabled(_config.UseCustomStartMenu && _config.InterceptWindowsKey);
    }

    public void ToggleCustomStartMenu(Screen? targetScreen = null)
    {
        if (!_isPrimaryInstance)
        {
            if (System.Windows.Application.Current.MainWindow is MainWindow primary)
                primary.ToggleCustomStartMenu(targetScreen);
            return;
        }

        if (_startMenuWindow is { IsVisible: true })
        {
            _startMenuWindow.CloseWithAnimation();
            _startMenuWindow = null;
            return;
        }

        var screen = targetScreen ?? Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        _startMenuWindow = new StartMenuWindow(
            _config,
            screen,
            openPreferences: () => OpenSettings(),
            restartDock: () => _ = RestartDockAsync(),
            onStartPinsChanged: () => ConfigManager.Save(_config),
            onDockPinsChanged: () =>
            {
                ConfigManager.Save(_config);
                LoadPinnedApps();
                foreach (var sec in _secondaryDocks)
                    sec.ApplyExternalConfig(_config);
                _ = SyncWindowsAsync();
            });
        _startMenuWindow.Closed += (_, _) => _startMenuWindow = null;
        _startMenuWindow.Show();
        _startMenuWindow.Activate();
    }

    private void OpenWindowsStartMenu(Screen? targetScreen = null)
    {
        if (_config.UseCustomStartMenu)
        {
            ToggleCustomStartMenu(targetScreen);
            return;
        }

        if (targetScreen is not null && TryInvokeTaskbarStartButton(targetScreen))
            return;

        if (targetScreen is not null &&
            Screen.PrimaryScreen is not null &&
            !string.Equals(targetScreen.DeviceName, Screen.PrimaryScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            OpenSpotlight();
            return;
        }

        Win32.keybd_event(Win32.VK_LWIN, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(Win32.VK_LWIN, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static bool TryInvokeTaskbarStartButton(Screen targetScreen)
    {
        try
        {
            IntPtr taskbarHwnd = FindVisibleTaskbarForScreen(targetScreen);
            if (taskbarHwnd == IntPtr.Zero)
                return false;

            var root = System.Windows.Automation.AutomationElement.FromHandle(taskbarHwnd);
            if (root is null)
                return false;

            var startBtn = root.FindFirst(
                System.Windows.Automation.TreeScope.Descendants,
                new System.Windows.Automation.OrCondition(
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "StartButton"),
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Start")));

            if (startBtn is null)
                return false;

            if (startBtn.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out var patternObj) &&
                patternObj is System.Windows.Automation.InvokePattern invoke)
            {
                invoke.Invoke();
                return true;
            }

            var rect = startBtn.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0)
            {
                bool hasOldPos = Win32.GetCursorPos(out var oldPos);
                int clickX = (int)Math.Round(rect.Left + rect.Width / 2.0);
                int clickY = (int)Math.Round(rect.Top + rect.Height / 2.0);
                Win32.SetCursorPos(clickX, clickY);
                Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                if (hasOldPos)
                    Win32.SetCursorPos(oldPos.X, oldPos.Y);
                return true;
            }
        }
        catch
        {
            // Fallback to Win key
        }
        return false;
    }

    private static IntPtr FindVisibleTaskbarForScreen(Screen targetScreen)
    {
        var primary = Win32.FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero &&
            Win32.IsWindowVisible(primary) &&
            string.Equals(Screen.FromHandle(primary).DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return primary;
        }

        IntPtr secondary = IntPtr.Zero;
        while ((secondary = Win32.FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
        {
            if (Win32.IsWindowVisible(secondary) &&
                string.Equals(Screen.FromHandle(secondary).DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                return secondary;
            }
        }

        return IntPtr.Zero;
    }

    private void DockItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DockItem item })
            return;

        var menu = new DockMenuWindow();

        if (item.IsStartButton)
        {
            ShowStartPowerMenu();
            e.Handled = true;
            return;
        }

        if (item.IsSeparator)
        {
            menu.AddItem("Remove separator", async () => await RemoveSeparatorAsync(item));
            menu.AddSeparator();
            menu.AddItem("Lock icon dragging", ToggleLockIconDragging, isChecked: _config.LockIconDragging);
            menu.AddItem("Preferences", OpenSettings);
            menu.AddItem("Quit", ExitApp, isDestructive: true);

            ShowDockMenuWindow(menu);
            e.Handled = true;
            return;
        }
        menu.AddItem(item.IsFolder ? "Open in File Explorer" : item.Name, () => LaunchItem(item));

        if (!item.IsFolder && !string.IsNullOrWhiteSpace(item.ExecutablePath))
        {
            menu.AddItem("Run as admin", () => LaunchItem(item, asAdmin: true));
        }

        if (item.IsPinned)
        {
            menu.AddItem("Unpin from Dock", async () => await UnpinItemAsync(item));
        }
        else if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
        {
            menu.AddItem("Pin to Dock", async () => await PinExecutableAsync(item.ExecutablePath, item.Arguments, item.Name));
        }

        if (item.IsRunning && item.WindowHandle != IntPtr.Zero)
        {
            var screens = Screen.AllScreens;
            if (screens.Length > 1)
            {
                menu.AddSeparator();
                int curIdx = WindowTracker.GetScreenIndex(item.WindowHandle);
                for (int i = 0; i < screens.Length; i++)
                {
                    int targetIdx = i;
                    var targetScreen = screens[i];
                    string label = targetScreen.Primary
                        ? $"Move to Display {i + 1} (Primary)"
                        : $"Move to Display {i + 1}";
                    menu.AddItem(label, () =>
                    {
                        foreach (var w in item.RunningWindows)
                            WindowTracker.MoveWindowToScreen(w.Handle, targetScreen, focusAfterMove: w.Handle == item.WindowHandle);
                        if (item.RunningWindows.Count == 0)
                            WindowTracker.MoveWindowToScreen(item.WindowHandle, targetScreen, focusAfterMove: true);
                        _ = SyncWindowsAsync();
                    }, isChecked: i == curIdx);
                }
            }

            menu.AddSeparator();
            if (_config.ShowEndTaskInMenu)
            {
                menu.AddItem("Kill Task", () => EndTask(item.WindowHandle), isDestructive: true);
            }
            menu.AddItem("Exit", () => Win32.PostMessage(item.WindowHandle, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero));
        }

        ShowDockMenuWindow(menu);
        e.Handled = true;
    }

    private void Dock_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (!_config.EnableDockRightClickMenu)
        {
            e.Handled = true;
            return;
        }

        var menu = new DockMenuWindow();
        menu.AddItem("Add App Icon", async () => await AddAppFromDialogAsync());
        menu.AddItem("Add Separator", async () => await AddSeparatorAsync());
        if (_config.ContextMenuShowLockDragging)
            menu.AddItem("Lock Icon Dragging", ToggleLockIconDragging, isChecked: _config.LockIconDragging);
        if (_config.ContextMenuShowTaskbarToggle)
            menu.AddItem(_config.HideWindowsTaskbar ? "Show Taskbar" : "Hide Taskbar", ToggleWindowsTaskbar);

        if (_config.ContextMenuShowTaskManager)
        {
            menu.AddSeparator();
            menu.AddItem("Task Manager", NetworkStatusService.OpenTaskManager);
        }

        menu.AddSeparator();
        menu.AddItem("Preferences", OpenSettings);
        if (_config.ContextMenuShowRestart)
        {
            menu.AddItem("Restart OurDock", async () => await RestartDockAsync());
            if (!IsRunningAsAdministrator())
                menu.AddItem("Restart as Administrator", RestartAsAdministrator);
        }
        if (_config.ContextMenuShowQuit)
            menu.AddItem("Quit", ExitApp, isDestructive: true);

        ShowDockMenuWindow(menu);
        e.Handled = true;
    }

    private int GetTopBarHeightDevicePx()
    {
        var source = PresentationSource.FromVisual(this);
        double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        double baseHeight = Math.Clamp(_config.TopBarHeight, 24, 48);
        if (_config.TopBarStyle == TopBarStyle.FloatingIslands)
            baseHeight = Math.Max(baseHeight + 6, 34);
        return (int)Math.Round(baseHeight * scaleY);
    }

    private void ToggleWindowsTaskbar()
    {
        _config.HideWindowsTaskbar = !_config.HideWindowsTaskbar;
        ConfigManager.Save(_config);
        int topBarPx = _config.ShowTopBar ? GetTopBarHeightDevicePx() : 0;
        TaskbarService.SetTaskbarVisible(!_config.HideWindowsTaskbar, topBarPx);
        PositionDock();
        SyncBackdrop();
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
    }

    private async Task AddAppFromDialogAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*",
            Title = "Add Application to OurDock"
        };

        if (dialog.ShowDialog() != true) return;
        var (targetPath, args, name) = ShortcutResolver.Resolve(dialog.FileName);
        await PinExecutableAsync(targetPath, args, name);
    }

    private async Task AddSeparatorAsync()
    {
        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = "─── Separator ───",
            IsSeparator = true
        });
        ConfigManager.Save(_config);
        LoadPinnedApps();
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
        await SyncWindowsAsync();
    }

    private void StartButton_Click(object sender, MouseButtonEventArgs e)
    {
        _hideGraceUntil = DateTime.UtcNow.AddSeconds(2.0);
        HideDockTooltip();
        _previewShowTimer.Stop();
        _previewPopup?.HidePreview();
        PlayClickPulse(StartButtonIconHost);
        OpenWindowsStartMenu(ResolveTargetScreen());
        _ = Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(240);
            AnimateHost(StartButtonIconHost, 1.0, 0, 0, 180, new QuinticEase { EasingMode = EasingMode.EaseOut });
        });
        e.Handled = true;
    }

    private void StartButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        ShowStartPowerMenu();
        e.Handled = true;
    }

    internal static DockMenuWindow BuildStartPowerMenu()
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Desktop", NetworkStatusService.ShowDesktop);
        menu.AddSeparator();
        menu.AddItem("Run", NetworkStatusService.OpenRunDialog);
        menu.AddItem("Search", NetworkStatusService.OpenSearch);
        menu.AddItem("File Explorer", () => NetworkStatusService.OpenShell("explorer.exe"));
        menu.AddItem("Settings", () => NetworkStatusService.OpenSettingsUri("ms-settings:"));
        menu.AddItem("Task Manager", NetworkStatusService.OpenTaskManager);
        menu.AddSeparator();
        menu.AddItem("Terminal (Admin)", () => NetworkStatusService.OpenTerminal(asAdmin: true));
        menu.AddItem("Terminal", () => NetworkStatusService.OpenTerminal(asAdmin: false));
        menu.AddItem("Computer Management", () => NetworkStatusService.OpenShell("compmgmt.msc"));
        menu.AddItem("Disk Management", () => NetworkStatusService.OpenShell("diskmgmt.msc"));
        menu.AddItem("Network Connections", () => NetworkStatusService.OpenShell("ncpa.cpl"));
        menu.AddItem("Device Manager", () => NetworkStatusService.OpenShell("devmgmt.msc"));
        menu.AddItem("System", () => NetworkStatusService.OpenSettingsUri("ms-settings:about"));
        menu.AddItem("Event Viewer", () => NetworkStatusService.OpenShell("eventvwr.msc"));
        menu.AddItem("Power Options", () => NetworkStatusService.OpenSettingsUri("ms-settings:powersleep"));
        menu.AddItem("Mobility Center", () => NetworkStatusService.OpenShell("mblctr.exe"));
        menu.AddItem("Installed apps", () => NetworkStatusService.OpenSettingsUri("ms-settings:appsfeatures"));
        return menu;
    }

    private void ShowStartPowerMenu()
        => ShowDockMenuWindow(BuildStartPowerMenu());

    private async Task RemoveSeparatorAsync(DockItem item)
    {
        int idx = _pinnedItems.IndexOf(item);
        if (idx >= 0 && idx < _config.PinnedApps.Count && _config.PinnedApps[idx].IsSeparator)
        {
            _config.PinnedApps.RemoveAt(idx);
            ConfigManager.Save(_config);
            LoadPinnedApps();
            foreach (var sec in _secondaryDocks)
                sec.ApplyExternalConfig(_config);
            await SyncWindowsAsync();
        }
    }

    private void ToggleLockIconDragging()
    {
        _config.LockIconDragging = !_config.LockIconDragging;
        ConfigManager.Save(_config);
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
    }

    private async Task RestartDockAsync()
    {
        _config = ConfigManager.Load();
        _appliedHideTaskbar = null;
        _appliedTopBarReservePx = -1;
        _appliedBackdropStyle = null;
        _appliedAppLogoPath = null;
        ApplyVisualConfig();
        ResetAllDockHosts();
        LoadPinnedApps();
        SyncMultiDisplayWindows();
        await SyncWindowsAsync();
    }

    private void ShowDockTooltip(FrameworkElement anchor)
    {
        string? label = anchor.DataContext is DockItem item
            ? item.Name
            : (anchor == StartButtonContainer ? "Start"
                : anchor == RecycleBinContainer ? "Recycle Bin"
                : anchor == PreferencesContainer ? "OurDock Preferences"
                : anchor == OverflowContainer ? "More Running Apps"
                : null);

        if (string.IsNullOrWhiteSpace(label))
        {
            HideDockTooltip();
            return;
        }

        DockTooltipText.Text = label;
        bool isLight = DockSkinService.IsLightSkin(_config.DockSkin);
        DockTooltipBorder.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0xEC, 0xF5, 0xF7, 0xFB)
            : Color.FromArgb(0xEC, 0x14, 0x17, 0x20));
        DockTooltipBorder.BorderBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(0x32, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        DockTooltipText.Foreground = new SolidColorBrush(isLight
            ? Color.FromRgb(0x18, 0x1B, 0x24)
            : Color.FromRgb(0xF4, 0xF6, 0xFA));

        DockTooltipPopup.PlacementTarget = anchor;
        DockTooltipPopup.Placement = _config.Position switch
        {
            DockPosition.Top => System.Windows.Controls.Primitives.PlacementMode.Bottom,
            DockPosition.Left => System.Windows.Controls.Primitives.PlacementMode.Right,
            DockPosition.Right => System.Windows.Controls.Primitives.PlacementMode.Left,
            _ => System.Windows.Controls.Primitives.PlacementMode.Top
        };
        DockTooltipPopup.HorizontalOffset = _config.Position switch
        {
            DockPosition.Left => 4,
            DockPosition.Right => -4,
            _ => 0
        };
        DockTooltipPopup.VerticalOffset = _config.Position switch
        {
            DockPosition.Top => 4,
            DockPosition.Bottom => -4,
            _ => 0
        };
        DockTooltipPopup.IsOpen = true;
    }

    private void HideDockTooltip()
    {
        if (DockTooltipPopup.IsOpen)
            DockTooltipPopup.IsOpen = false;
    }

    private void ShowHoveredPreview()
    {
        if (_activeMenuWindow is not null ||
            _hoveredPreviewItem is null ||
            _hoveredPreviewAnchor is null ||
            !_hoveredPreviewItem.IsRunning ||
            _hoveredPreviewItem.RunningWindows.Count == 0)
        {
            return;
        }

        HideDockTooltip();

        if (_previewPopup is null)
        {
            _previewPopup = new WindowPreviewPopup();
            _previewPopup.MouseEnter += (_, _) => _previewHideTimer.Stop();
            _previewPopup.MouseLeave += (_, _) => _previewHideTimer.Start();
            _previewPopup.WindowSelected += hWnd =>
            {
                _hideGraceUntil = DateTime.UtcNow.AddSeconds(2.0);
                WindowTracker.ActivateOrToggleWindow(hWnd);
            };
            _previewPopup.WindowClosed += async _ => await SyncWindowsAsync();
        }

        _previewPopup.ShowPreviews(_hoveredPreviewItem.RunningWindows, _hoveredPreviewAnchor, _config.Position);
    }

    private void ShowDockMenuWindow(DockMenuWindow menu)
    {
        _activeMenuWindow?.Close();
        _previewShowTimer.Stop();
        _previewPopup?.HidePreview();

        _isWaveHovering = false;
        StopWaveRendering();

        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeMenuWindow, menu))
                _activeMenuWindow = null;

            ResetAllDockHosts();
        };

        _activeMenuWindow = menu;
        menu.ShowAtCursor();
    }

    public void OpenSettings() => OpenSettings(null);

    public void OpenSettings(string? initialCategory)
    {
        if (!_isPrimaryInstance && Application.Current.MainWindow is MainWindow primary)
        {
            primary.OpenSettings(initialCategory);
            return;
        }

        if (_settingsWindow is { IsLoaded: true })
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            if (!string.IsNullOrWhiteSpace(initialCategory))
                _settingsWindow.SelectCategory(initialCategory);
            _settingsWindow.Topmost = true;
            _settingsWindow.Topmost = false;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _config,
            onConfigChanged: async () =>
            {
                ApplyVisualConfig();
                ResetAllDockHosts();
                LoadPinnedApps();
                SyncMultiDisplayWindows();
                SyncWindowsKeyHook();
                foreach (var sec in _secondaryDocks)
                    sec.ApplyExternalConfig(_config);
                await SyncWindowsAsync();
            },
            onAppearanceChanged: () =>
            {
                ApplyDockDimensionsAndOpacity();
                SyncTopBar();
                foreach (var sec in _secondaryDocks)
                    sec.ApplyLiveAppearanceConfig(_config);
            });
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        if (!string.IsNullOrWhiteSpace(initialCategory))
            _settingsWindow.SelectCategory(initialCategory);
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private static void EndTask(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        try
        {
            Win32.GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != 0)
            {
                using var proc = Process.GetProcessById((int)pid);
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore access denied or already exited
        }
    }

    internal static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private void RestartAsAdministrator()
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        App.ReleaseSingleInstanceMutexStatic();
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            });
            ExitApp();
        }
        catch
        {
            // User cancelled UAC prompt; keep current instance running
        }
    }

    private static void LaunchItem(DockItem item, bool asAdmin = false)
    {
        if (string.IsNullOrWhiteSpace(item.ExecutablePath)) return;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = item.ExecutablePath,
                Arguments = item.Arguments,
                UseShellExecute = true
            };
            if (asAdmin)
                psi.Verb = "runas";

            Process.Start(psi);
        }
        catch
        {
            // Ignore launch failures or cancelled UAC prompts
        }
    }

    private async Task PinExecutableAsync(string path, string arguments = "", string? customName = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        string resolvedNew = ResolveMatchExecutable(path);
        if (_config.PinnedApps.Any(p =>
            string.Equals(p.ExecutablePath, path, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(resolvedNew) &&
             string.Equals(ResolveMatchExecutable(p.ExecutablePath), resolvedNew, StringComparison.OrdinalIgnoreCase))))
            return;

        var name = string.IsNullOrWhiteSpace(customName)
            ? AppNameHelper.GetFriendlyName(path)
            : customName;

        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = name,
            ExecutablePath = path,
            Arguments = arguments
        });
        ConfigManager.Save(_config);
        LoadPinnedApps();
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
        await SyncWindowsAsync();
    }

    private async Task UnpinItemAsync(DockItem item)
    {
        _config.PinnedApps.RemoveAll(p =>
            string.Equals(p.ExecutablePath, item.ExecutablePath, StringComparison.OrdinalIgnoreCase));
        ConfigManager.Save(_config);
        LoadPinnedApps();
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
        await SyncWindowsAsync();
    }

    private void Dock_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private async void Dock_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;

        foreach (var file in files)
        {
            if (Directory.Exists(file))
            {
                await PinFolderAsync(file);
                continue;
            }

            var ext = Path.GetExtension(file);
            if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var (targetPath, args, name) = ShortcutResolver.Resolve(file);
                await PinExecutableAsync(targetPath, args, name);
            }
        }
    }

    private async Task PinFolderAsync(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        string normalized = folderPath.TrimEnd('\\', '/');
        if (_config.PinnedApps.Any(p => string.Equals(p.ExecutablePath.TrimEnd('\\', '/'), normalized, StringComparison.OrdinalIgnoreCase)))
            return;

        string name = Path.GetFileName(normalized);
        if (string.IsNullOrWhiteSpace(name))
            name = normalized;

        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = name,
            ExecutablePath = normalized,
            IsFolder = true
        });
        ConfigManager.Save(_config);
        LoadPinnedApps();
        foreach (var sec in _secondaryDocks)
            sec.ApplyExternalConfig(_config);
        await SyncWindowsAsync();
    }

    private System.Drawing.Icon LoadAppIcon()
    {
        var customIcon = IconHelper.LoadRoundedTrayIcon(_config.CustomAppLogoPath);
        if (customIcon is not null)
            return customIcon;

        try
        {
            var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo?.Stream is not null)
                return new System.Drawing.Icon(streamInfo.Stream);
        }
        catch
        {
            // Fallback to default system icon
        }
        return System.Drawing.SystemIcons.Application;
    }

    private void InitTrayIcon()
    {
        _trayIcon = new NotifyIcon
        {
            Text = "OurDock",
            Icon = LoadAppIcon(),
            Visible = true
        };
        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
                Dispatcher.BeginInvoke(OpenSettings);
        };
        _trayIcon.MouseUp += (_, args) =>
        {
            if (args.Button == MouseButtons.Right)
                Dispatcher.BeginInvoke(ShowTrayContextMenu);
        };
    }

    private void ShowTrayContextMenu()
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Preferences", OpenSettings);
        menu.AddItem("Restart dock", async () => await RestartDockAsync());
        menu.AddItem("Open Config Folder", () =>
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OurDock");
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        });
        menu.AddSeparator();
        menu.AddItem("Quit", ExitApp, isDestructive: true);

        _activeMenuWindow?.Close();
        _activeMenuWindow = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeMenuWindow, menu))
                _activeMenuWindow = null;
        };
        menu.ShowAtCursor(showBottomCaret: false);
    }

    private void RegisterHotkeysAndShellHook()
    {
        if (_hwnd == IntPtr.Zero) return;

        var source = System.Windows.Interop.HwndSource.FromHwnd(_hwnd);
        source?.AddHook(WndProc);

        Win32.RegisterHotKey(_hwnd, SpotlightHotkeyId, Win32.MOD_ALT | Win32.MOD_NOREPEAT, Win32.VK_SPACE);
        Win32.RegisterHotKey(_hwnd, WallpaperHotkeyId, Win32.MOD_ALT | Win32.MOD_NOREPEAT, Win32.VK_W);
        Win32.RegisterHotKey(_hwnd, WindowManagerHotkeyId, Win32.MOD_ALT | Win32.MOD_NOREPEAT, Win32.VK_M);

        _shellHookMsg = Win32.RegisterWindowMessage("SHELLHOOK");
        Win32.RegisterShellHookWindow(_hwnd);
    }

    private void UnregisterHotkeysAndShellHook()
    {
        if (_hwnd == IntPtr.Zero) return;
        Win32.UnregisterHotKey(_hwnd, SpotlightHotkeyId);
        Win32.UnregisterHotKey(_hwnd, WallpaperHotkeyId);
        Win32.UnregisterHotKey(_hwnd, WindowManagerHotkeyId);
        Win32.DeregisterShellHookWindow(_hwnd);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == SpotlightHotkeyId)
        {
            OpenSpotlight();
            handled = true;
        }
        else if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == WallpaperHotkeyId)
        {
            if (_config.EnableWallpaperSwitcherHotkey)
                OpenWallpaperSwitcher();
            handled = true;
        }
        else if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == WindowManagerHotkeyId)
        {
            OpenWindowManager();
            handled = true;
        }
        else if (_shellHookMsg != 0 && msg == (int)_shellHookMsg)
        {
            int code = wParam.ToInt32();
            if (_config.BounceIconOnAttention && (code == Win32.HSHELL_FLASH || code == Win32.HSHELL_REDRAW))
            {
                IntPtr targetHwnd = lParam;
                var match = _pinnedItems.Concat(_runningItems)
                    .FirstOrDefault(i => i.IsRunning && !i.IsActive && i.RunningWindows.Any(w => w.Handle == targetHwnd));
                if (match is not null)
                    PlayAttentionBounce(match);
            }
        }
        return IntPtr.Zero;
    }

    private void OpenSpotlight()
    {
        if (!_isPrimaryInstance && Application.Current.MainWindow is MainWindow primary)
        {
            primary.OpenSpotlight();
            return;
        }

        if (_spotlightWindow is { IsVisible: true })
        {
            _spotlightWindow.Close();
            _spotlightWindow = null;
            return;
        }

        _spotlightWindow = new SpotlightWindow(_config, OpenSettings, async () => await RestartDockAsync());
        _spotlightWindow.Closed += (_, _) => _spotlightWindow = null;
        _spotlightWindow.ShowCenteredOnActiveScreen();
    }

    public void OpenWallpaperSwitcher(FrameworkElement? anchor = null, double topBarHeight = 0)
    {
        if (!_isPrimaryInstance && Application.Current.MainWindow is MainWindow primary)
        {
            primary.OpenWallpaperSwitcher(anchor, topBarHeight);
            return;
        }

        if (_wallpaperSwitcherWindow is { IsVisible: true })
        {
            _wallpaperSwitcherWindow.Close();
            _wallpaperSwitcherWindow = null;
            return;
        }

        _wallpaperSwitcherWindow = new WallpaperSwitcherWindow(_config, () =>
        {
            if (_config.TintFromWallpaper)
                ApplyVisualConfig();
        });
        _wallpaperSwitcherWindow.Closed += (_, _) => _wallpaperSwitcherWindow = null;
        _wallpaperSwitcherWindow.ShowSwitcher(anchor, topBarHeight);
    }

    public void OpenWindowManager()
    {
        if (!_isPrimaryInstance && Application.Current.MainWindow is MainWindow primary)
        {
            primary.OpenWindowManager();
            return;
        }

        if (_windowManagerWindow is { IsVisible: true })
        {
            _windowManagerWindow.Close();
            _windowManagerWindow = null;
            return;
        }

        var theme = DockSkinService.IsLightSkin(_config.DockSkin) ? TopBarTheme.Light : TopBarTheme.Dark;
        var fg = Win32.GetForegroundWindow();
        _windowManagerWindow = new WindowManagerPopupWindow(theme, _config, fg);
        _windowManagerWindow.Closed += (_, _) => _windowManagerWindow = null;
        _windowManagerWindow.ShowCenteredOnActiveScreen();
    }

    private NotificationToastWindow? _activeToastWindow;

    private void OnNewNotificationArrived(AppNotificationEntry entry)
    {
        if (!entry.IsAlarm && (!_config.ShowNotificationToastBanners || _config.NotificationDoNotDisturb))
            return;
        if (!entry.IsAlarm && _config.MutedNotificationApps?.Any(a => string.Equals(a, entry.AppName, StringComparison.OrdinalIgnoreCase)) == true)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            if (_activeToastWindow is { IsAlarm: true } && !entry.IsAlarm)
                return;

            try { _activeToastWindow?.Close(); } catch { }
            double barH = _config.ShowTopBar ? Math.Max(34, _config.TopBarHeight) : 12;
            var toast = new NotificationToastWindow(entry, _config, barH, () =>
            {
                NotificationCenterService.OpenNotificationApp(entry);
            });
            _activeToastWindow = toast;
            toast.Closed += (_, _) => { if (_activeToastWindow == toast) _activeToastWindow = null; };
            toast.Show();
        });
    }

    private void PlayAttentionBounce(DockItem item)
    {
        if (_isWaveHovering || _isDraggingReorder || Visibility != Visibility.Visible) return;

        var host = FindHostForDockItem(PinnedItemsControl, item) ?? FindHostForDockItem(RunningItemsControl, item);
        if (host is null || host.IsMouseOver) return;

        var (_, translate) = EnsureMutableTransform(host);
        bool isVertical = _config.Position is DockPosition.Left or DockPosition.Right;
        var prop = isVertical ? TranslateTransform.XProperty : TranslateTransform.YProperty;

        var (hop1X, hop1Y) = GetLiftVector(11);
        var (hop2X, hop2Y) = GetLiftVector(6);
        double h1 = isVertical ? hop1X : hop1Y;
        double h2 = isVertical ? hop2X : hop2Y;

        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(h1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(h2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(500)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        translate.BeginAnimation(prop, anim);
    }

    private static Border? FindHostForDockItem(ItemsControl control, DockItem target)
    {
        int idx = control.Items.IndexOf(target);
        if (idx < 0) return null;
        if (control.ItemContainerGenerator.ContainerFromIndex(idx) is not DependencyObject container)
            return null;
        return FindIconHost(container);
    }

    private void ExitApp()
    {
        if (!_isPrimaryInstance && Application.Current.MainWindow is MainWindow primary)
        {
            primary.ExitApp();
            return;
        }

        if (_isPrimaryInstance)
        {
            UnregisterHotkeysAndShellHook();
            TaskbarService.SetTaskbarVisible(true);
        }

        _spotlightWindow?.Close();
        _startMenuWindow?.Close();
        _windowsKeyHook?.Dispose();
        _syncTimer.Stop();
        _edgeRevealTimer.Stop();
        ReleaseSnapshotIfAcquired();
        _previewShowTimer.Stop();
        _previewHideTimer.Stop();
        _previewPopup?.Close();
        _backdropWindow?.Close();
        foreach (var bar in _topBarWindows)
            bar.Close();
        _topBarWindows.Clear();
        StopWaveRendering();
        _settingsWindow?.Close();
        foreach (var sec in _secondaryDocks)
            sec.Close();
        _secondaryDocks.Clear();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        Application.Current.Shutdown();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_isPrimaryInstance)
        {
            UnregisterHotkeysAndShellHook();
            TaskbarService.SetTaskbarVisible(true);
        }

        _spotlightWindow?.Close();
        _startMenuWindow?.Close();
        _windowsKeyHook?.Dispose();
        _syncTimer.Stop();
        _edgeRevealTimer.Stop();
        ReleaseSnapshotIfAcquired();
        _previewShowTimer.Stop();
        _previewHideTimer.Stop();
        _previewPopup?.Close();
        _backdropWindow?.Close();
        foreach (var bar in _topBarWindows)
            bar.Close();
        _topBarWindows.Clear();
        StopWaveRendering();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
    }
}
