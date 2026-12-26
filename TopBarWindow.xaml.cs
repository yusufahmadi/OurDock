using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Color = System.Windows.Media.Color;

namespace OurDock;

public partial class TopBarWindow : Window
{
    private readonly SystemStatusService _statusService = new();
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _hoverOpenTimer;
    private readonly Dictionary<string, FrameworkElement> _rightWidgetsByKey;
    private IntPtr _hwnd;
    private IntPtr _mainDockHwnd;
    private DockConfig _config = new();
    private Screen _targetScreen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
    private FrameworkElement? _dragCandidateWidget;
    private System.Windows.Point _dragStartPoint;
    private bool _isDraggingWidget;
    private bool _wasWidgetReordered;
    private bool _suppressClickAfterDrag;
    private string _lastMediaAppId = string.Empty;
    private IntPtr _lastForegroundHwnd;
    private (string AppName, string ExePath, IntPtr Hwnd) _activeAppInfo = ("Desktop", string.Empty, IntPtr.Zero);
    private string _lastMediaPillText = string.Empty;
    private string _lastMediaLyricsFetchKey = string.Empty;
    private DateTime _lastMediaSessionUtc = DateTime.MinValue;
    private DateTime _lastMediaTextSeenUtc = DateTime.MinValue;
    private TopBarStyle? _lastAppliedStyle;
    private NetworkSnapshot _cachedNetwork = new(false, "Wi-Fi", true);
    private Storyboard? _eqStoryboard;
    private bool _isEqAnimating;
    private FrameworkElement? _pendingHoverAnchor;
    private Window? _activePopup;
    private FrameworkElement? _activePopupAnchor;
    private FrameworkElement? _suppressedHoverAnchor;
    private FrameworkElement? _lastClosedAnchor;
    private DateTime _lastClosedUtc = DateTime.MinValue;
    private IntPtr _mouseHookHandle = IntPtr.Zero;
    private Win32.LowLevelMouseProc? _mouseHookProc;
    private Win32.RECT _activeAnchorScreenRect;
    private BlurBackdropWindow? _backdropWindow;
    private int _lastCpuPct = -1;
    private int _lastRamPct = -1;
    private IntPtr _lastFgHwnd = new(-1);
    private bool? _lastMediaPlaying;
    private bool _isRefreshing;
    private static DateTime _lastInternalVolumeScrollUtc = DateTime.MinValue;
    private VolumeOsdWindow? _volumeOsdWindow;
    private DispatcherTimer? _volumeInlineTimer;

    private static readonly SolidColorBrush BrushGreen = CreateFrozenBrush(Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly SolidColorBrush BrushYellow = CreateFrozenBrush(Color.FromRgb(0xFA, 0xCC, 0x15));
    private static readonly SolidColorBrush BrushRed = CreateFrozenBrush(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly SolidColorBrush BrushWifiDim = CreateFrozenBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private static readonly System.Windows.Media.Geometry PlayGeo = CreateFrozenGeometry("M 2,1.5 L 8.5,5 L 2,8.5 Z");
    private static readonly System.Windows.Media.Geometry PauseGeo = CreateFrozenGeometry("M 2,1.5 L 4,1.5 L 4,8.5 L 2,8.5 Z M 6,1.5 L 8,1.5 L 8,8.5 L 6,8.5 Z");

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static System.Windows.Media.Geometry CreateFrozenGeometry(string pathData)
    {
        var g = System.Windows.Media.Geometry.Parse(pathData);
        g.Freeze();
        return g;
    }

    private static SolidColorBrush GetUsageBrush(int pct) => pct switch
    {
        < 55 => BrushGreen,
        < 80 => BrushYellow,
        _ => BrushRed
    };

    public event Action? PreferencesRequested;
    public event Action<string?>? WidgetSettingsRequested;
    public event Action? RestartRequested;
    public event Action? RestartAsAdminRequested;
    public event Action? HideTopBarRequested;
    public event Action? SpotlightRequested;
    public event Action<FrameworkElement, double>? WallpaperSwitcherRequested;
    public event Action? QuitRequested;
    public event Action<List<string>>? RightWidgetOrderChanged;
    public event Action? WidgetConfigChanged;

    public TopBarWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => SyncBackdrop();
        LocationChanged += (_, _) => SyncBackdrop();
        IsVisibleChanged += (_, _) => SyncBackdrop();
        Closed += (_, _) =>
        {
            UninstallOutsideClickHook();
            FocusTimerService.StateChanged -= OnFocusTimerStateChanged;
            NotificationCenterService.NotificationCountChanged -= OnNotificationCountChanged;
            TopBarDataHub.Updated -= OnSharedSnapshotUpdated;
            TopBarDataHub.VolumeChanged -= OnExternalVolumeChanged;
            TopBarDataHub.Unsubscribe(this);
            _backdropWindow?.Close();
            _backdropWindow = null;
            _volumeInlineTimer?.Stop();
            _volumeOsdWindow?.Close();
            _volumeOsdWindow = null;
        };

        _rightWidgetsByKey = new Dictionary<string, FrameworkElement>(StringComparer.OrdinalIgnoreCase)
        {
            ["Media"] = MediaPill,
            ["Timer"] = TimerPill,
            ["SystemStats"] = StatsPill,
            ["Battery"] = BatteryPill,
            ["Wifi"] = WifiPill,
            ["Spotlight"] = SpotlightBtn,
            ["Notifications"] = NotificationsBtn,
            ["WindowManager"] = WindowManagerBtn,
            ["Wallpaper"] = WallpaperBtn,
            ["SystemTray"] = TrayBtn,
            ["ControlCenter"] = ControlCenterBtn,
            ["Clock"] = ClockPill,
            ["Profile"] = ProfileBtn
        };

        foreach (var widget in _rightWidgetsByKey.Values)
        {
            widget.PreviewMouseLeftButtonDown += RightWidget_PreviewMouseLeftButtonDown;
            widget.PreviewMouseMove += RightWidget_PreviewMouseMove;
            widget.PreviewMouseLeftButtonUp += RightWidget_PreviewMouseLeftButtonUp;
            widget.LostMouseCapture += RightWidget_LostMouseCapture;
            widget.MouseRightButtonUp += WidgetPill_RightClick;
        }
        MergedStatusPill.MouseRightButtonUp += WidgetPill_RightClick;

        LoadProfileBadge();
        NotificationCenterService.NotificationCountChanged += OnNotificationCountChanged;
        UpdateNotificationBadge(NotificationCenterService.CachedCount);

        BarGrid.SizeChanged += (_, _) => UpdateCornerWingsGeometry();
        LeftIsland.SizeChanged += (_, _) => UpdateCornerWingsGeometry();
        CenterIsland.SizeChanged += (_, _) => UpdateCornerWingsGeometry();
        CenterIsland.IsVisibleChanged += (_, _) => UpdateCornerWingsGeometry();
        RightIsland.SizeChanged += (_, _) => UpdateCornerWingsGeometry();

        _tickTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _tickTimer.Tick += async (_, _) => await RefreshAsync();

        _hoverOpenTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(140)
        };
        _hoverOpenTimer.Tick += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            if (_pendingHoverAnchor is not null && !_isDraggingWidget)
            {
                var anchor = _pendingHoverAnchor;
                _pendingHoverAnchor = null;
                OpenPopupForAnchor(anchor);
            }
        };

        FrameworkElement[] hoverPopupPills =
        [
            MediaPill, TimerPill, StatsPill, BatteryPill, WifiPill,
            TrayBtn, ControlCenterBtn, MergedStatusPill, ClockPill, ProfileBtn
        ];
        foreach (var pill in hoverPopupPills)
        {
            pill.MouseEnter += PopupPill_MouseEnter;
            pill.MouseLeave += PopupPill_MouseLeave;
        }

        FocusTimerService.StateChanged += OnFocusTimerStateChanged;
        UpdateTimerPillText();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, exStyle | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);

        PositionOnScreen();
        TopBarDataHub.Updated += OnSharedSnapshotUpdated;
        TopBarDataHub.VolumeChanged += OnExternalVolumeChanged;
        TopBarDataHub.Subscribe(this);
        _tickTimer.Start();
        await RefreshAsync();
    }

    public void UpdateConfig(DockConfig config, IntPtr mainDockHwnd, Screen targetScreen)
    {
        bool styleChanged = _lastAppliedStyle.HasValue && _lastAppliedStyle.Value != config.TopBarStyle;
        _config = config;
        if (!string.IsNullOrWhiteSpace(config.UiFontFamily))
            FontFamily = new System.Windows.Media.FontFamily(config.UiFontFamily);
        double fs = Math.Clamp(config.UiFontSize, 10, 16);
        FontSize = fs;
        ActiveAppText.FontSize = fs;
        RightClockText.FontSize = fs;
        MediaTrackText.FontSize = Math.Max(10, fs - 0.5);
        MediaTrackTextClone.FontSize = MediaTrackText.FontSize;
        CpuStatsText.FontSize = Math.Max(10, fs - 0.5);
        RamStatsText.FontSize = Math.Max(10, fs - 0.5);
        WifiText.FontSize = Math.Max(10, fs - 0.5);
        BatteryText.FontSize = Math.Max(10, fs - 0.5);
        TimerPillText.FontSize = Math.Max(10, fs - 0.5);
        NetSpeedStatsText.FontSize = Math.Max(9, fs - 2.0);
        _mainDockHwnd = mainDockHwnd;
        _targetScreen = targetScreen;
        TopBarDataHub.SetPowerSavingEnabled(config.EnablePowerSavingMode);

        ApplyTheme(config, animateTransition: styleChanged);
        ApplyRightWidgetVisibility(config);
        ApplyRightWidgetOrder(config);

        var customLogo = IconHelper.LoadCustomImage(config.CustomAppLogoPath);
        if (customLogo is not null)
            TopBarLogo.Source = customLogo;

        PositionOnScreen(animateHeight: styleChanged);
        UpdateClockText();
        UpdateFixedPillWidths();
        UpdateNotificationBadge(NotificationCenterService.CachedCount);
        _lastAppliedStyle = config.TopBarStyle;
        Dispatcher.BeginInvoke(SyncBackdrop, DispatcherPriority.Loaded);
    }

    public static TopBarWidgetZone GetWidgetZone(DockConfig config, string key)
    {
        if (config.TopBarWidgetZones is not null &&
            config.TopBarWidgetZones.TryGetValue(key, out var zone))
        {
            return zone;
        }

        if (string.Equals(key, "Clock", StringComparison.OrdinalIgnoreCase))
        {
            return config.TopBarClockPosition switch
            {
                TopBarClockPosition.Center => TopBarWidgetZone.Center,
                TopBarClockPosition.Left => TopBarWidgetZone.Left,
                _ => TopBarWidgetZone.Right
            };
        }

        if (string.Equals(key, "Media", StringComparison.OrdinalIgnoreCase))
        {
            return config.TopBarMediaPosition switch
            {
                TopBarMediaPosition.Center => TopBarWidgetZone.Center,
                TopBarMediaPosition.Left => TopBarWidgetZone.Left,
                _ => TopBarWidgetZone.Right
            };
        }

        return TopBarWidgetZone.Right;
    }

    private bool IsWidgetHidden(string key)
    {
        if (_config.TopBarHiddenWidgets?.Any(w => string.Equals(w, key, StringComparison.OrdinalIgnoreCase)) == true)
            return true;

        bool isPrimaryScreen = Screen.PrimaryScreen is null ||
            string.Equals(_targetScreen.DeviceName, Screen.PrimaryScreen.DeviceName, StringComparison.OrdinalIgnoreCase);
        if (isPrimaryScreen)
            return false;

        if (_config.TopBarWidgetDisplayOverrides is not null &&
            _config.TopBarWidgetDisplayOverrides.TryGetValue(key, out var ov) &&
            ov != WidgetDisplayOverride.UseGlobal)
        {
            return ov == WidgetDisplayOverride.PrimaryOnly;
        }

        return _config.TopBarWidgetsDisplayMode switch
        {
            TopBarWidgetsDisplayMode.PrimaryOnlyStrict => true,
            TopBarWidgetsDisplayMode.PrimaryOnlyKeepClock => !string.Equals(key, "Clock", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private void ApplyRightWidgetVisibility(DockConfig config)
    {
        bool merged = config.TopBarStatusPillMode == StatusPillMode.Merged;
        if (IsWidgetHidden("Media"))
            MediaPill.Visibility = Visibility.Collapsed;
        TimerPill.Visibility = IsWidgetHidden("Timer") ? Visibility.Collapsed : Visibility.Visible;
        StatsPill.Visibility = IsWidgetHidden("SystemStats") ? Visibility.Collapsed : Visibility.Visible;
        WifiPill.Visibility = (merged || IsWidgetHidden("Wifi")) ? Visibility.Collapsed : Visibility.Visible;
        SpotlightBtn.Visibility = IsWidgetHidden("Spotlight") ? Visibility.Collapsed : Visibility.Visible;
        NotificationsBtn.Visibility = IsWidgetHidden("Notifications") ? Visibility.Collapsed : Visibility.Visible;
        WindowManagerBtn.Visibility = IsWidgetHidden("WindowManager") ? Visibility.Collapsed : Visibility.Visible;
        WallpaperBtn.Visibility = IsWidgetHidden("Wallpaper") ? Visibility.Collapsed : Visibility.Visible;
        TrayBtn.Visibility = IsWidgetHidden("SystemTray")
            ? Visibility.Collapsed
            : Visibility.Visible;
        ControlCenterBtn.Visibility = (merged || IsWidgetHidden("ControlCenter")) ? Visibility.Collapsed : Visibility.Visible;
        MergedStatusPill.Visibility = (merged && !IsWidgetHidden("ControlCenter")) ? Visibility.Visible : Visibility.Collapsed;
        ClockPill.Visibility = IsWidgetHidden("Clock") ? Visibility.Collapsed : Visibility.Visible;
        ProfileBtn.Visibility = IsWidgetHidden("Profile") ? Visibility.Collapsed : Visibility.Visible;
        if (merged || IsWidgetHidden("Battery"))
            BatteryPill.Visibility = Visibility.Collapsed;
    }

    private TopBarTheme GetEffectivePopupTheme()
        => DockSkinService.IsLightSkin(_config.DockSkin)
            ? TopBarTheme.Light
            : TopBarTheme.Dark;

    private void UpdateClockText()
    {
        RightClockText.Text = ClockFormatter.Format(DateTime.Now, _config.TopBarClockFormat, _config.CustomClockFormat);
    }

    private void UpdateFixedPillWidths()
    {
        try
        {
            CpuStatsText.MinWidth = Math.Ceiling(MeasureTextWidth(CpuStatsText, "CPU 100%")) + 2;
            RamStatsText.MinWidth = Math.Ceiling(MeasureTextWidth(RamStatsText, "RAM 100%")) + 2;
            NetSpeedStatsText.MinWidth = Math.Ceiling(MeasureTextWidth(NetSpeedStatsText, "↓ 999.9 MB/s")) + 2;

            // Measure clock using widest digits (23:58:58 on the 28th) so seconds/minutes never resize the wing
            var now = DateTime.Now;
            var sampleDate = new DateTime(now.Year, now.Month, Math.Min(28, DateTime.DaysInMonth(now.Year, now.Month)), 23, 58, 58);
            string sampleClock = ClockFormatter.Format(sampleDate, _config.TopBarClockFormat, _config.CustomClockFormat);
            RightClockText.MinWidth = Math.Ceiling(MeasureTextWidth(RightClockText, sampleClock)) + 4;
        }
        catch
        {
            // Ignore measurement errors before visual tree is ready
        }
    }

    private double MeasureTextWidth(System.Windows.Controls.TextBlock tb, string sampleText)
    {
        var typeface = new Typeface(tb.FontFamily ?? FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch);
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(
            sampleText,
            System.Globalization.CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            tb.FontSize,
            System.Windows.Media.Brushes.White,
            dip);
        return ft.WidthIncludingTrailingWhitespace;
    }

    private void ApplyTheme(DockConfig config, bool animateTransition = false)
    {
        SolidColorBrush barBg;
        SolidColorBrush barBorder;
        SolidColorBrush pillBg;
        SolidColorBrush dividerBg;
        SolidColorBrush primary;
        SolidColorBrush secondary;

        var palette = DockSkinService.GetPalette(config.DockSkin);
        bool isLightSkin = DockSkinService.IsLightSkin(config.DockSkin);
        bool usesBlur = BlurBackdropWindow.UsesBlurWindow(config.BackdropStyle) && config.TopBarStyle != TopBarStyle.CornerWings;
        if (config.BackdropStyle == BackdropStyle.None)
        {
            barBg = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        }
        else
        {
            double maxAlpha = usesBlur
                ? (isLightSkin ? 175 : 155)
                : (config.DockSkin == DockSkin.Transparent ? 145 : (isLightSkin ? 240 : 215));
            byte skinAlpha = (byte)(Math.Clamp(config.DockOpacity, 0.25, 1.0) * maxAlpha);
            barBg = new SolidColorBrush(Color.FromArgb(
                skinAlpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B));
        }
        barBorder = new SolidColorBrush(palette.PillBorderColor);
        pillBg = new SolidColorBrush(palette.TileBackgroundColor);
        dividerBg = new SolidColorBrush(palette.SeparatorColor);
        primary = isLightSkin
            ? new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20))
            : new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
        secondary = isLightSkin
            ? new SolidColorBrush(Color.FromRgb(0x4A, 0x51, 0x62))
            : new SolidColorBrush(palette.RunningDotColor);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(200);

        CornerWingsPath.Visibility = config.TopBarStyle == TopBarStyle.CornerWings
            ? Visibility.Visible
            : Visibility.Collapsed;

        switch (config.TopBarStyle)
        {
            case TopBarStyle.FloatingIslands:
                BarContainer.Background = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderBrush = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderThickness = new Thickness(0);
                ApplyPadding(BarContainer, new Thickness(10, 3, 10, 3), animateTransition, dur, ease);

                ApplyCustomIsland(LeftIsland, LeftIslandTransform, barBg, barBorder,
                    new CornerRadius(12), new Thickness(1), new Thickness(8, 2, 10, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -3.0, dur, ease);
                ApplyCustomIsland(CenterIsland, CenterIslandTransform, barBg, barBorder,
                    new CornerRadius(12), new Thickness(1), new Thickness(10, 2, 10, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -3.0, dur, ease);
                ApplyCustomIsland(RightIsland, RightIslandTransform, barBg, barBorder,
                    new CornerRadius(12), new Thickness(1), new Thickness(8, 2, 8, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -3.0, dur, ease);
                break;

            case TopBarStyle.Notch:
                BarContainer.Background = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderBrush = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderThickness = new Thickness(0);
                ApplyPadding(BarContainer, new Thickness(10, 0, 10, 2), animateTransition, dur, ease);

                var notchBg = isLightSkin
                    ? barBg
                    : new SolidColorBrush(Color.FromArgb(0xF2, 0x0A, 0x0C, 0x10));
                ApplyCustomIsland(LeftIsland, LeftIslandTransform, barBg, barBorder,
                    new CornerRadius(10), new Thickness(1), new Thickness(8, 2, 10, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -2.0, dur, ease);
                ApplyCustomIsland(CenterIsland, CenterIslandTransform, notchBg, barBorder,
                    new CornerRadius(0, 0, 14, 14), new Thickness(1, 0, 1, 1), new Thickness(14, 3, 14, 5),
                    System.Windows.VerticalAlignment.Top, 118, animateTransition, -4.0, dur, ease);
                ApplyCustomIsland(RightIsland, RightIslandTransform, barBg, barBorder,
                    new CornerRadius(10), new Thickness(1), new Thickness(8, 2, 8, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -2.0, dur, ease);
                break;

            case TopBarStyle.CornerWings:
                BarContainer.Background = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderBrush = System.Windows.Media.Brushes.Transparent;
                BarContainer.BorderThickness = new Thickness(0);
                ApplyPadding(BarContainer, new Thickness(0), animateTransition, dur, ease);

                CornerWingsPath.Fill = barBg;
                CornerWingsPath.Stroke = barBorder;
                if (animateTransition)
                    CornerWingsPath.BeginAnimation(OpacityProperty, new DoubleAnimation(0.65, 1.0, dur) { EasingFunction = ease });
                else
                {
                    CornerWingsPath.BeginAnimation(OpacityProperty, null);
                    CornerWingsPath.Opacity = 1.0;
                }

                ApplyCustomIsland(LeftIsland, LeftIslandTransform,
                    System.Windows.Media.Brushes.Transparent, System.Windows.Media.Brushes.Transparent,
                    new CornerRadius(0), new Thickness(0), new Thickness(10, 2, 16, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -2.0, dur, ease);
                ApplyCustomIsland(CenterIsland, CenterIslandTransform,
                    System.Windows.Media.Brushes.Transparent, System.Windows.Media.Brushes.Transparent,
                    new CornerRadius(0), new Thickness(0), new Thickness(16, 2, 16, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -2.0, dur, ease);
                ApplyCustomIsland(RightIsland, RightIslandTransform,
                    System.Windows.Media.Brushes.Transparent, System.Windows.Media.Brushes.Transparent,
                    new CornerRadius(0), new Thickness(0), new Thickness(16, 2, 10, 2),
                    System.Windows.VerticalAlignment.Center, 0, animateTransition, -2.0, dur, ease);
                Dispatcher.BeginInvoke(UpdateCornerWingsGeometry, DispatcherPriority.Loaded);
                break;

            case TopBarStyle.FullWidth:
            default:
                BarContainer.Background = barBg;
                BarContainer.BorderBrush = barBorder;
                BarContainer.BorderThickness = new Thickness(0, 0, 0, 1);
                ApplyPadding(BarContainer, new Thickness(12, 0, 12, 0), animateTransition, dur, ease);

                ClearIslandStyle(LeftIsland, LeftIslandTransform, animateTransition, dur, ease);
                ClearIslandStyle(CenterIsland, CenterIslandTransform, animateTransition, dur, ease);
                ClearIslandStyle(RightIsland, RightIslandTransform, animateTransition, dur, ease);
                break;
        }

        MediaPill.Background = pillBg;
        TimerPill.Background = pillBg;
        TimerIconPath.Stroke = primary;
        TimerPillText.Foreground = FocusTimerService.IsRunning
            ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99))
            : primary;
        StatsPill.Background = pillBg;
        BatteryPill.Background = pillBg;
        WifiPill.Background = pillBg;
        ClockPill.Background = pillBg;
        LeftDivider.Background = dividerBg;

        ActiveAppText.Foreground = primary;
        RightClockText.Foreground = primary;
        CpuStatsText.Foreground = secondary;
        RamStatsText.Foreground = secondary;
        NetSpeedStatsText.Foreground = secondary;
        BatteryText.Foreground = secondary;
        WifiText.Foreground = secondary;
        MediaTrackText.Foreground = secondary;
        MediaTrackTextClone.Foreground = secondary;
        MediaPrevBtn.Foreground = primary;
        MediaPlayBtn.Foreground = primary;
        MediaNextBtn.Foreground = primary;
        SpotlightBtn.Foreground = primary;
        NotificationsBtn.Foreground = primary;
        WindowManagerBtn.Foreground = primary;
        WallpaperBtn.Foreground = primary;
        TrayBtn.Foreground = primary;
        ControlCenterBtn.Foreground = primary;
        MergedVolBody.Fill = primary;
        MergedVolWave1.Stroke = primary;
        MergedVolWave2.Stroke = primary;

        var eqBrush = GetContrastAccentBrush(primary.Color.R < 0x80);
        EqBar1.Background = eqBrush;
        EqBar2.Background = eqBrush;
        EqBar3.Background = eqBrush;
        EqBar4.Background = eqBrush;
        EqBar5.Background = eqBrush;

        SyncBackdrop();
    }

    private static SolidColorBrush GetContrastAccentBrush(bool isLight)
    {
        var c = AccentService.PrimaryColor;
        double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

        if (!isLight && lum < 0.58)
        {
            double t = Math.Clamp((0.62 - lum) / Math.Max(0.05, 1.0 - lum), 0.25, 0.72);
            c = Color.FromRgb(
                (byte)Math.Round(c.R + (255 - c.R) * t),
                (byte)Math.Round(c.G + (255 - c.G) * t),
                (byte)Math.Round(c.B + (255 - c.B) * t));
        }
        else if (isLight && lum > 0.45)
        {
            double t = Math.Clamp((lum - 0.38) / Math.Max(0.05, lum), 0.20, 0.65);
            c = Color.FromRgb(
                (byte)Math.Round(c.R * (1.0 - t)),
                (byte)Math.Round(c.G * (1.0 - t)),
                (byte)Math.Round(c.B * (1.0 - t)));
        }

        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private void SyncBackdrop()
    {
        if (_hwnd == IntPtr.Zero ||
            !IsVisible ||
            _config.TopBarStyle == TopBarStyle.CornerWings ||
            !BlurBackdropWindow.UsesBlurWindow(_config.BackdropStyle))
        {
            if (_backdropWindow is { IsVisible: true })
                _backdropWindow.Hide();
            return;
        }

        _backdropWindow ??= new BlurBackdropWindow();
        _backdropWindow.ApplyBackdrop(_config.BackdropStyle);

        var targets = new List<(FrameworkElement Element, double CornerRadiusDip)>();
        if (_config.TopBarStyle == TopBarStyle.FullWidth)
        {
            targets.Add((BarContainer, 0));
        }
        else
        {
            if (LeftIsland.Visibility == Visibility.Visible)
                targets.Add((LeftIsland, LeftIsland.CornerRadius.TopLeft));
            if (CenterIsland.Visibility == Visibility.Visible)
                targets.Add((CenterIsland, CenterIsland.CornerRadius.TopLeft));
            if (RightIsland.Visibility == Visibility.Visible)
                targets.Add((RightIsland, RightIsland.CornerRadius.TopLeft));
        }

        _backdropWindow.SyncToElements(this, _hwnd, targets);
    }

    private void UpdateCornerWingsGeometry()
    {
        if (_config.TopBarStyle != TopBarStyle.CornerWings)
            return;

        double w = BarGrid.ActualWidth;
        if (w <= 20) return;

        const double strip = 4.0;
        double barH = Math.Max(BarGrid.ActualHeight, 28.0);
        double yL = barH;
        double yR = barH;
        double yC = barH;

        double xL = Math.Clamp(LeftIsland.ActualWidth + 6.0, 24.0, w * 0.45);
        double xR = Math.Clamp(w - RightIsland.ActualWidth - 6.0, w * 0.55, w - 24.0);

        double rL = Math.Clamp((yL - strip) * 0.42, 4.0, 11.0);
        double rR = Math.Clamp((yR - strip) * 0.42, 4.0, 11.0);
        double rC = Math.Clamp((yC - strip) * 0.42, 4.0, 11.0);

        bool hasCenter = CenterIsland.Visibility == Visibility.Visible && CenterIsland.ActualWidth > 8;
        double xC1 = 0, xC2 = 0;
        if (hasCenter)
        {
            double cw = CenterIsland.ActualWidth + 12.0;
            xC1 = (w - cw) * 0.5;
            xC2 = xC1 + cw;
            if (xC1 - rC <= xL + rL + 8 || xC2 + rC >= xR - rR - 8)
                hasCenter = false;
        }

        var fig = new PathFigure
        {
            StartPoint = new System.Windows.Point(0, 0),
            IsClosed = true,
            IsFilled = true
        };

        // Top edge to top-right, down right side to bottom of Right Wing
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, 0), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, yR), true));

        // Right Wing: bottom-left convex corner + top-left inverted concave flare
        fig.Segments.Add(new LineSegment(new System.Windows.Point(xR + rR, yR), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(xR, yR),
            new System.Windows.Point(xR, yR - rR), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(xR, strip + rR), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(xR, strip),
            new System.Windows.Point(xR - rR, strip), true));

        // Optional Center Island with inverted concave flares on both sides
        if (hasCenter)
        {
            fig.Segments.Add(new LineSegment(new System.Windows.Point(xC2 + rC, strip), true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new System.Windows.Point(xC2, strip),
                new System.Windows.Point(xC2, strip + rC), true));
            fig.Segments.Add(new LineSegment(new System.Windows.Point(xC2, yC - rC), true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new System.Windows.Point(xC2, yC),
                new System.Windows.Point(xC2 - rC, yC), true));

            fig.Segments.Add(new LineSegment(new System.Windows.Point(xC1 + rC, yC), true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new System.Windows.Point(xC1, yC),
                new System.Windows.Point(xC1, yC - rC), true));
            fig.Segments.Add(new LineSegment(new System.Windows.Point(xC1, strip + rC), true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new System.Windows.Point(xC1, strip),
                new System.Windows.Point(xC1 - rC, strip), true));
        }

        // Left Wing: top-right inverted concave flare + bottom-right convex corner
        fig.Segments.Add(new LineSegment(new System.Windows.Point(xL + rL, strip), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(xL, strip),
            new System.Windows.Point(xL, strip + rL), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(xL, yL - rL), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(xL, yL),
            new System.Windows.Point(xL - rL, yL), true));

        fig.Segments.Add(new LineSegment(new System.Windows.Point(0, yL), true));

        var geom = new PathGeometry();
        geom.Figures.Add(fig);
        geom.Freeze();
        CornerWingsPath.Data = geom;
    }

    private static void ApplyPadding(
        System.Windows.Controls.Border border,
        Thickness target,
        bool animate,
        TimeSpan dur,
        IEasingFunction ease)
    {
        if (animate)
        {
            border.BeginAnimation(
                System.Windows.Controls.Border.PaddingProperty,
                new ThicknessAnimation(target, dur) { EasingFunction = ease });
        }
        else
        {
            border.BeginAnimation(System.Windows.Controls.Border.PaddingProperty, null);
            border.Padding = target;
        }
    }

    private static void ApplyCustomIsland(
        System.Windows.Controls.Border island,
        TranslateTransform transform,
        SolidColorBrush bg,
        SolidColorBrush border,
        CornerRadius cornerRadius,
        Thickness borderThickness,
        Thickness padding,
        System.Windows.VerticalAlignment vAlign,
        double minWidth,
        bool animate,
        double slideFromY,
        TimeSpan dur,
        IEasingFunction ease)
    {
        island.Background = bg;
        island.BorderBrush = border;
        island.BorderThickness = borderThickness;
        island.CornerRadius = cornerRadius;
        island.VerticalAlignment = vAlign;
        island.MinWidth = minWidth;
        ApplyPadding(island, padding, animate, dur, ease);
        if (animate)
        {
            island.BeginAnimation(OpacityProperty, new DoubleAnimation(0.65, 1.0, dur) { EasingFunction = ease });
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slideFromY, 0.0, dur) { EasingFunction = ease });
        }
        else
        {
            island.BeginAnimation(OpacityProperty, null);
            island.Opacity = 1.0;
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
        }
    }

    private static void ClearIslandStyle(
        System.Windows.Controls.Border island,
        TranslateTransform transform,
        bool animate,
        TimeSpan dur,
        IEasingFunction ease)
    {
        island.Background = System.Windows.Media.Brushes.Transparent;
        island.BorderBrush = System.Windows.Media.Brushes.Transparent;
        island.BorderThickness = new Thickness(0);
        island.CornerRadius = new CornerRadius(0);
        island.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        island.MinWidth = 0;
        ApplyPadding(island, new Thickness(0), animate, dur, ease);
        if (animate)
        {
            island.BeginAnimation(OpacityProperty, new DoubleAnimation(0.7, 1.0, dur) { EasingFunction = ease });
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(2.0, 0.0, dur) { EasingFunction = ease });
        }
        else
        {
            island.BeginAnimation(OpacityProperty, null);
            island.Opacity = 1.0;
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
        }
    }

    private void PositionOnScreen(bool animateHeight = false)
    {
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var b = _targetScreen.Bounds;
        Left = b.Left * dpiX;
        Top = b.Top * dpiY;
        Width = b.Width * dpiX;
        double baseHeight = Math.Clamp(_config.TopBarHeight, 24, 48);
        double targetHeight = _config.TopBarStyle == TopBarStyle.FloatingIslands
            ? Math.Max(baseHeight + 6, 34)
            : baseHeight;

        if (animateHeight && Math.Abs(Height - targetHeight) > 0.5)
        {
            BeginAnimation(HeightProperty, new DoubleAnimation(targetHeight, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            BeginAnimation(HeightProperty, null);
            Height = targetHeight;
        }
    }

    private void OnSharedSnapshotUpdated(TopBarSnapshot snap)
    {
        ApplySharedSnapshot(snap);
    }

    private void OnExternalVolumeChanged(int percent, bool isMuted, bool isExternal)
    {
        UpdateVolumeBadge(percent, isMuted);

        if (_activePopup is QuickSettingsPopupWindow qs)
        {
            qs.SyncVolumeFromExternal(percent, isMuted);
            return;
        }
        if (_activePopup is ControlCenterWindow cc)
        {
            cc.SyncVolumeFromExternal(percent, isMuted);
            return;
        }

        if (System.Windows.Application.Current?.Windows.OfType<Window>().Any(w => w is QuickSettingsPopupWindow or ControlCenterWindow) == true)
            return;
        if (!isExternal || !_config.ShowVolumeOsdOnExternalChange)
            return;
        if ((DateTime.UtcNow - _lastInternalVolumeScrollUtc).TotalMilliseconds < 450)
            return;

        bool isPrimaryScreen = Screen.PrimaryScreen is null ||
            string.Equals(_targetScreen.DeviceName, Screen.PrimaryScreen.DeviceName, StringComparison.OrdinalIgnoreCase);
        if (!isPrimaryScreen || !IsVisible)
            return;

        var volAnchor = _config.TopBarStatusPillMode == StatusPillMode.Merged
            ? (FrameworkElement)MergedStatusPill
            : ControlCenterBtn;
        if (volAnchor.Visibility != Visibility.Visible)
            return;

        ShowVolumeFeedback(percent, isMuted, volAnchor);
    }

    private async Task RefreshAsync()
    {
        if (_isRefreshing) return;
        _isRefreshing = true;
        try
        {
            if (!_config.ShowTopBar)
            {
                if (IsVisible) Hide();
                SetEqualizerAnimating(false);
                return;
            }

            UpdateClockText();

            bool shouldHide = await Task.Run(() =>
                _config.AutoHideMode is AutoHideMode.FullscreenOnly or AutoHideMode.FullscreenOrMaximized &&
                WindowTracker.ShouldAutoHide(_mainDockHwnd, AutoHideMode.FullscreenOnly, DockPosition.Top, _targetScreen));

            if (shouldHide)
            {
                if (Visibility == Visibility.Visible)
                    Visibility = Visibility.Hidden;
                SetEqualizerAnimating(false);
                return;
            }

            if (Visibility != Visibility.Visible)
            {
                Visibility = Visibility.Visible;
                PositionOnScreen();
            }

            ApplySharedSnapshot(TopBarDataHub.Latest);
        }
        catch (Exception ex)
        {
            LogService.Warn("TopBarWindow", "RefreshAsync failed", ex);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void ApplySharedSnapshot(TopBarSnapshot snap)
    {
        if (!_config.ShowTopBar || Visibility != Visibility.Visible)
            return;

        var stats = snap.Stats;
        var media = snap.Media;
        var network = snap.Network;
        var appInfo = snap.Foreground;
        if (appInfo.Hwnd != IntPtr.Zero)
            _lastForegroundHwnd = appInfo.Hwnd;

        UpdateVolumeBadge(snap.VolumePercent, snap.IsMuted);

        if (network is not null)
            _cachedNetwork = network;

        if (appInfo.Hwnd == _mainDockHwnd || appInfo.Hwnd == _hwnd)
            appInfo = _activeAppInfo;

        _activeAppInfo = appInfo;
        ActiveAppText.Text = appInfo.AppName;
        if (appInfo.Hwnd != _lastFgHwnd)
        {
            _lastFgHwnd = appInfo.Hwnd;
            var appIcon = (!string.Equals(appInfo.AppName, "Desktop", StringComparison.OrdinalIgnoreCase) &&
                           (appInfo.Hwnd != IntPtr.Zero || !string.IsNullOrWhiteSpace(appInfo.ExePath)))
                ? IconHelper.GetIconForExecutable(appInfo.ExePath, appInfo.Hwnd)
                : null;
            if (appIcon is not null)
            {
                ActiveAppIcon.Source = appIcon;
                ActiveAppIcon.Visibility = Visibility.Visible;
            }
            else
            {
                ActiveAppIcon.Visibility = Visibility.Collapsed;
            }
        }

        if (stats.CpuPercent != _lastCpuPct)
        {
            _lastCpuPct = stats.CpuPercent;
            CpuDonutArc.Stroke = GetUsageBrush(stats.CpuPercent);
            CpuDonutArc.Data = SystemStatusService.BuildDonutArcGeometry(12, 2.0, stats.CpuPercent);
            CpuStatsText.Text = $"CPU {stats.CpuPercent}%";
        }

        if (stats.RamPercent != _lastRamPct)
        {
            _lastRamPct = stats.RamPercent;
            RamDonutArc.Stroke = GetUsageBrush(stats.RamPercent);
            RamDonutArc.Data = SystemStatusService.BuildDonutArcGeometry(12, 2.0, stats.RamPercent);
            RamStatsText.Text = $"RAM {stats.RamPercent}%";
        }

        _lastMediaAppId = media.SourceAppId;
        if (media.HasSession)
            _lastMediaSessionUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(media.DisplayText))
            _lastMediaTextSeenUtc = DateTime.UtcNow;

        bool withinTrackSwitchGrace =
            (!media.HasSession && (DateTime.UtcNow - _lastMediaSessionUtc).TotalSeconds < 4.0) ||
            (media.HasSession && string.IsNullOrWhiteSpace(media.DisplayText) && (DateTime.UtcNow - _lastMediaTextSeenUtc).TotalSeconds < 4.0);
        bool showMedia = (media.HasSession || withinTrackSwitchGrace) && !IsWidgetHidden("Media");
        var targetMediaVis = showMedia ? Visibility.Visible : Visibility.Collapsed;
        if (MediaPill.Visibility != targetMediaVis)
        {
            MediaPill.Visibility = targetMediaVis;
            UpdateRightWidgetMargins();
        }

        bool isPlayingNow = media.HasSession && media.IsPlaying;
        if (_lastMediaPlaying != isPlayingNow)
        {
            _lastMediaPlaying = isPlayingNow;
            MediaPlayPath.Data = isPlayingNow ? PauseGeo : PlayGeo;
        }

        if (showMedia && !string.IsNullOrWhiteSpace(media.DisplayText))
        {
            string pillText = ResolveMediaPillText(media);
            UpdateMediaPillMarquee(pillText);
            MediaTextViewport.Visibility = Visibility.Visible;
            MediaArtBadge.Visibility = Visibility.Visible;
            if (media.Thumbnail is not null)
            {
                MediaArtImage.Source = media.Thumbnail;
                MediaArtImage.Visibility = Visibility.Visible;
                MediaArtFallback.Visibility = Visibility.Collapsed;
            }
            else
            {
                MediaArtImage.Visibility = Visibility.Collapsed;
                MediaArtFallback.Visibility = Visibility.Visible;
            }
            MediaEqBars.Visibility = media.IsPlaying ? Visibility.Visible : Visibility.Hidden;
            SetEqualizerAnimating(media.IsPlaying);
        }
        else if (showMedia && withinTrackSwitchGrace)
        {
            // Keep pill visible with steady size while player transitions to next track
            MediaEqBars.Visibility = Visibility.Hidden;
            SetEqualizerAnimating(false);
        }
        else
        {
            _lastMediaPillText = string.Empty;
            MediaTrackTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            MediaTrackCloneTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            MediaTrackTranslate.X = 0;
            MediaTrackCloneTranslate.X = 0;
            MediaTrackTextClone.Visibility = Visibility.Collapsed;
            MediaTextViewport.Visibility = Visibility.Collapsed;
            MediaArtBadge.Visibility = Visibility.Collapsed;
            MediaEqBars.Visibility = Visibility.Collapsed;
            SetEqualizerAnimating(false);
        }

        if (stats.BatteryPercent.HasValue && _config.TopBarStatusPillMode == StatusPillMode.Merged)
        {
            MergedBatteryGroup.Visibility = Visibility.Visible;
            MergedBatteryText.Text = stats.IsCharging ? $"⚡{stats.BatteryPercent.Value}%" : $"{stats.BatteryPercent.Value}%";
            MergedBatteryText.Foreground = stats.BatteryPercent.Value <= 20 ? BrushRed
                : stats.BatteryPercent.Value <= 45 ? BrushYellow
                : BrushGreen;
        }
        else if (!stats.BatteryPercent.HasValue)
        {
            MergedBatteryGroup.Visibility = Visibility.Collapsed;
        }

        if (stats.BatteryPercent.HasValue && !IsWidgetHidden("Battery") && _config.TopBarStatusPillMode != StatusPillMode.Merged)
        {
            int pct = Math.Clamp(stats.BatteryPercent.Value, 0, 100);
            BatteryFillRect.Width = Math.Max(1.0, 9.0 * pct / 100.0);
            BatteryBoltPath.Visibility = stats.IsCharging ? Visibility.Visible : Visibility.Collapsed;
            BatteryText.Text = $"{pct}%";
            if (BatteryPill.Visibility != Visibility.Visible)
            {
                BatteryPill.Visibility = Visibility.Visible;
                UpdateRightWidgetMargins();
            }
        }
        else if (BatteryPill.Visibility != Visibility.Collapsed)
        {
            BatteryPill.Visibility = Visibility.Collapsed;
            UpdateRightWidgetMargins();
        }

        UpdateWifiWidget(_cachedNetwork);
    }

    private void UpdateWifiWidget(NetworkSnapshot net)
    {
        WifiText.Text = net.Label;

        if (net.IsConnected && !string.IsNullOrWhiteSpace(net.SpeedText))
        {
            NetSpeedStatsText.Text = $"↓ {net.SpeedText}";
            NetSpeedStatsText.Visibility = Visibility.Visible;
        }
        else
        {
            NetSpeedStatsText.Visibility = Visibility.Collapsed;
        }

        if (!net.IsConnected)
        {
            WifiArc1.Stroke = BrushWifiDim;
            WifiArc2.Stroke = BrushWifiDim;
            WifiArc3.Stroke = BrushWifiDim;
            WifiDot.Fill = BrushWifiDim;
            WifiArc1.Opacity = 0.35;
            WifiArc2.Opacity = 0.35;
            WifiArc3.Opacity = 0.35;
            WifiDot.Opacity = 0.35;
            WifiOffSlash.Visibility = Visibility.Visible;
            MergedWifiIcon.Stroke = BrushWifiDim;
            return;
        }

        WifiOffSlash.Visibility = Visibility.Collapsed;
        int sig = net.IsWifi ? Math.Clamp(net.SignalPercent, 0, 100) : 100;
        // 1-2 Low (<=35%): Red, 3-4 Medium (36-69%): Yellow, 5-6 Excellent (>=70%): Green
        SolidColorBrush brush;
        int activeArcs;
        if (sig <= 35)
        {
            brush = BrushRed;
            activeArcs = 1;
        }
        else if (sig <= 69)
        {
            brush = BrushYellow;
            activeArcs = 2;
        }
        else
        {
            brush = BrushGreen;
            activeArcs = 3;
        }

        WifiArc1.Stroke = brush;
        WifiArc2.Stroke = brush;
        WifiArc3.Stroke = brush;
        WifiDot.Fill = brush;
        MergedWifiIcon.Stroke = brush;

        WifiDot.Opacity = 1.0;
        WifiArc1.Opacity = activeArcs >= 1 ? 1.0 : 0.22;
        WifiArc2.Opacity = activeArcs >= 2 ? 1.0 : 0.22;
        WifiArc3.Opacity = activeArcs >= 3 ? 1.0 : 0.22;
    }

    private void ApplyRightWidgetOrder(DockConfig config)
    {
        var normalized = TopBarWidgetOrderHelper.Normalize(config.TopBarRightOrder);
        if (_isDraggingWidget) return;

        while (LeftPanel.Children.Count > 4)
            LeftPanel.Children.RemoveAt(4);
        CenterPanel.Children.Clear();
        RightWidgetsPanel.Children.Clear();

        foreach (var key in normalized)
        {
            if (!_rightWidgetsByKey.TryGetValue(key, out var widget))
                continue;

            var targetEl = (key.Equals("ControlCenter", StringComparison.OrdinalIgnoreCase) &&
                            config.TopBarStatusPillMode == StatusPillMode.Merged)
                ? (FrameworkElement)MergedStatusPill
                : widget;

            (targetEl.Parent as System.Windows.Controls.Panel)?.Children.Remove(targetEl);
            switch (GetWidgetZone(config, key))
            {
                case TopBarWidgetZone.Left:
                    LeftPanel.Children.Add(targetEl);
                    break;
                case TopBarWidgetZone.Center:
                    CenterPanel.Children.Add(targetEl);
                    break;
                default:
                    RightWidgetsPanel.Children.Add(targetEl);
                    break;
            }
        }

        UpdateRightWidgetMargins();
    }

    private static bool IsCompactIconButton(FrameworkElement el)
        => el.Tag is string key && key is "Spotlight" or "Notifications" or "WindowManager" or "Wallpaper" or "SystemTray" or "ControlCenter" or "Profile";

    private void UpdateRightWidgetMargins()
    {
        // Left zone: dynamic widgets start at index 4 (after Logo, Divider, ActiveAppIcon, ActiveAppText)
        for (int i = 4; i < LeftPanel.Children.Count; i++)
        {
            if (LeftPanel.Children[i] is FrameworkElement fe)
                fe.Margin = new Thickness(i == 4 ? 10 : 8, 0, 0, 0);
        }

        // Center zone
        bool anyCenterVisible = false;
        var centerVisible = new List<FrameworkElement>(CenterPanel.Children.Count);
        foreach (UIElement child in CenterPanel.Children)
        {
            if (child is FrameworkElement fe && fe.Visibility == Visibility.Visible)
            {
                centerVisible.Add(fe);
                anyCenterVisible = true;
            }
        }
        for (int i = 0; i < centerVisible.Count; i++)
        {
            var current = centerVisible[i];
            if (i == centerVisible.Count - 1)
            {
                current.Margin = new Thickness(0);
            }
            else
            {
                var next = centerVisible[i + 1];
                double gap = (IsCompactIconButton(current) && IsCompactIconButton(next)) ? 2 : 8;
                current.Margin = new Thickness(0, 0, gap, 0);
            }
        }
        CenterIsland.Visibility = (anyCenterVisible || _config.TopBarStyle == TopBarStyle.Notch)
            ? Visibility.Visible
            : Visibility.Collapsed;

        // Right zone
        var visible = new List<FrameworkElement>(RightWidgetsPanel.Children.Count);
        foreach (UIElement child in RightWidgetsPanel.Children)
        {
            if (child is FrameworkElement fe && fe.Visibility == Visibility.Visible)
                visible.Add(fe);
        }

        for (int i = 0; i < visible.Count; i++)
        {
            var current = visible[i];
            if (i == visible.Count - 1)
            {
                current.Margin = new Thickness(0);
                continue;
            }

            var next = visible[i + 1];
            double gap = (IsCompactIconButton(current) && IsCompactIconButton(next)) ? 2 : 10;
            current.Margin = new Thickness(0, 0, gap, 0);
        }
    }

    private List<string> GetCurrentRightWidgetOrder()
    {
        var order = new List<string>(RightWidgetsPanel.Children.Count + 4);
        foreach (UIElement child in RightWidgetsPanel.Children)
        {
            if (child is FrameworkElement { Tag: string key })
                order.Add(key);
        }
        foreach (var key in TopBarWidgetOrderHelper.Normalize(_config.TopBarRightOrder))
        {
            if (!order.Contains(key, StringComparer.OrdinalIgnoreCase))
                order.Add(key);
        }
        return TopBarWidgetOrderHelper.Normalize(order);
    }

    private void RightWidget_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement widget || widget.Parent != RightWidgetsPanel) return;
        _dragCandidateWidget = widget;
        _dragStartPoint = e.GetPosition(RightWidgetsPanel);
        _isDraggingWidget = false;
        _wasWidgetReordered = false;
        _suppressClickAfterDrag = false;
    }

    private void RightWidget_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not FrameworkElement widget || widget != _dragCandidateWidget) return;
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(RightWidgetsPanel);
        if (!_isDraggingWidget)
        {
            if (Math.Abs(pos.X - _dragStartPoint.X) < 8)
                return;

            _isDraggingWidget = true;
            _suppressClickAfterDrag = true;
            widget.Opacity = 0.65;
            widget.CaptureMouse();
        }

        int currentIdx = RightWidgetsPanel.Children.IndexOf(widget);
        if (currentIdx < 0) return;

        int targetIdx = GetTargetRightWidgetIndex(currentIdx, pos.X);
        if (targetIdx < 0 || targetIdx == currentIdx) return;

        RightWidgetsPanel.Children.RemoveAt(currentIdx);
        RightWidgetsPanel.Children.Insert(targetIdx, widget);
        UpdateRightWidgetMargins();
        _wasWidgetReordered = true;
    }

    private int GetTargetRightWidgetIndex(int currentIdx, double cursorX)
    {
        for (int i = 0; i < currentIdx; i++)
        {
            if (RightWidgetsPanel.Children[i] is not FrameworkElement child ||
                child.Visibility != Visibility.Visible ||
                child.ActualWidth <= 0)
            {
                continue;
            }

            double left = child.TranslatePoint(new System.Windows.Point(0, 0), RightWidgetsPanel).X;
            if (cursorX < left + child.ActualWidth * 0.45)
                return i;
        }

        for (int i = RightWidgetsPanel.Children.Count - 1; i > currentIdx; i--)
        {
            if (RightWidgetsPanel.Children[i] is not FrameworkElement child ||
                child.Visibility != Visibility.Visible ||
                child.ActualWidth <= 0)
            {
                continue;
            }

            double left = child.TranslatePoint(new System.Windows.Point(0, 0), RightWidgetsPanel).X;
            if (cursorX > left + child.ActualWidth * 0.55)
                return i;
        }

        return -1;
    }

    private void RightWidget_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement widget || widget != _dragCandidateWidget) return;

        if (!_isDraggingWidget)
        {
            _dragCandidateWidget = null;
            _wasWidgetReordered = false;
            _suppressClickAfterDrag = false;
            return;
        }

        FinishRightWidgetDrag(widget);
        _suppressClickAfterDrag = false;
        e.Handled = true;
    }

    private void RightWidget_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement widget && widget == _dragCandidateWidget && _isDraggingWidget)
        {
            FinishRightWidgetDrag(widget);
            _suppressClickAfterDrag = false;
        }
    }

    private void FinishRightWidgetDrag(FrameworkElement widget)
    {
        bool notifyOrder = _wasWidgetReordered;
        _dragCandidateWidget = null;
        _isDraggingWidget = false;
        _wasWidgetReordered = false;
        widget.Opacity = 1.0;

        if (widget.IsMouseCaptured)
            widget.ReleaseMouseCapture();

        if (notifyOrder)
        {
            _config.TopBarRightOrder = GetCurrentRightWidgetOrder();
            RightWidgetOrderChanged?.Invoke([.. _config.TopBarRightOrder]);
        }
    }

    private void ResetRightWidgetOrder()
    {
        _config.TopBarRightOrder = [.. TopBarWidgetOrderHelper.DefaultOrder];
        ApplyRightWidgetOrder(_config);
        RightWidgetOrderChanged?.Invoke([.. _config.TopBarRightOrder]);
    }

    private void TopBarLogo_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = MainWindow.BuildStartPowerMenu();
        menu.ShowAtCursor(showBottomCaret: false);
        e.Handled = true;
    }

    private void ActiveApp_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_config.EnableActiveAppClickMenu)
        {
            e.Handled = true;
            return;
        }

        var info = _activeAppInfo;
        var menu = new DockMenuWindow();

        if (string.Equals(info.AppName, "Desktop", StringComparison.OrdinalIgnoreCase) || info.Hwnd == IntPtr.Zero)
        {
            menu.AddItem("Open File Explorer", () => NetworkStatusService.OpenShell("explorer.exe"));
            menu.AddItem("Fast Wallpaper Switcher", () => WallpaperSwitcherRequested?.Invoke(ActiveAppText, Height));
            menu.AddItem("Display Settings", () => NetworkStatusService.OpenSettingsUri("ms-settings:display"));
            menu.AddItem("Personalize", () => NetworkStatusService.OpenSettingsUri("ms-settings:personalization"));
            menu.ShowAtCursor(showBottomCaret: false);
            e.Handled = true;
            return;
        }

        IntPtr targetHwnd = info.Hwnd;
        string exePath = info.ExePath;

        if (!string.IsNullOrWhiteSpace(exePath) && System.IO.File.Exists(exePath))
        {
            menu.AddItem("Open File Location", () =>
                NetworkStatusService.OpenShell("explorer.exe", $"/select,\"{exePath}\""));
        }

        var screens = Screen.AllScreens;
        if (screens.Length > 1)
        {
            int curIdx = WindowTracker.GetScreenIndex(targetHwnd);
            for (int i = 0; i < screens.Length; i++)
            {
                var scr = screens[i];
                string label = scr.Primary ? $"Move to Display {i + 1} (Primary)" : $"Move to Display {i + 1}";
                menu.AddItem(label, () => WindowTracker.MoveWindowToScreen(targetHwnd, scr, focusAfterMove: true), isChecked: i == curIdx);
            }
        }

        menu.AddSubmenu("Snap Window   ›", snapMenu =>
        {
            snapMenu.AddItem("Left", () => WindowTilingService.SnapWindow(targetHwnd, WindowSnapLayout.LeftHalf));
            snapMenu.AddItem("Right", () => WindowTilingService.SnapWindow(targetHwnd, WindowSnapLayout.RightHalf));
            snapMenu.AddItem("Maximize", () => WindowTilingService.SnapWindow(targetHwnd, WindowSnapLayout.Maximize));
            snapMenu.AddItem("Center", () => WindowTilingService.SnapWindow(targetHwnd, WindowSnapLayout.CenterLarge));
        });

        menu.AddSeparator();
        menu.AddItem("Minimize", () => Win32.ShowWindow(targetHwnd, Win32.SW_MINIMIZE));
        menu.AddItem("Close Window", () => Win32.PostMessage(targetHwnd, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero));
        menu.AddItem("Kill Task", () =>
        {
            try
            {
                Win32.GetWindowThreadProcessId(targetHwnd, out uint pid);
                if (pid > 0 && pid != (uint)Environment.ProcessId)
                {
                    using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                    p.Kill(entireProcessTree: true);
                }
            }
            catch { }
        }, isDestructive: true);

        menu.ShowAtCursor(showBottomCaret: false);
        e.Handled = true;
    }

    private void BarContainer_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (!_config.EnableTopBarRightClickMenu)
        {
            e.Handled = true;
            return;
        }

        var menu = new DockMenuWindow();
        menu.AddItem("Show Desktop", NetworkStatusService.ShowDesktop);
        if (_config.ContextMenuShowResetWidgetOrder)
            menu.AddItem("Reset Widget Order", ResetRightWidgetOrder);
        if (_config.ContextMenuShowHideTopBar)
            menu.AddItem("Hide Top Bar", () => HideTopBarRequested?.Invoke());

        if (_config.ContextMenuShowTaskManager)
        {
            menu.AddSeparator();
            menu.AddItem("Task Manager", NetworkStatusService.OpenTaskManager);
        }

        menu.AddSeparator();
        menu.AddItem("Preferences", () => PreferencesRequested?.Invoke());
        if (_config.ContextMenuShowRestart)
        {
            menu.AddItem("Restart OurDock", () => RestartRequested?.Invoke());
            if (!MainWindow.IsRunningAsAdministrator())
                menu.AddItem("Restart as Administrator", () => RestartAsAdminRequested?.Invoke());
        }
        if (_config.ContextMenuShowQuit)
            menu.AddItem("Quit", () => QuitRequested?.Invoke(), isDestructive: true);

        menu.ShowAtCursor(showBottomCaret: false);
        e.Handled = true;
    }

    private void WidgetPill_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_config.EnableTopBarPillRightClickMenu)
            return;

        string widgetKey = sender == MergedStatusPill
            ? "ControlCenter"
            : (sender is FrameworkElement el && el.Tag is string tag ? tag : string.Empty);
        if (string.IsNullOrWhiteSpace(widgetKey))
            return;

        string displayName = widgetKey switch
        {
            "SystemStats" => "CPU & RAM",
            "Media" => "Media Controls",
            "Timer" => "Focus Timer",
            "Wifi" => "Wi-Fi & Network",
            "SystemTray" => "System Tray",
            "ControlCenter" => "Control Center",
            "WindowManager" => "Window Manager",
            "Profile" => "User Profile",
            _ => widgetKey
        };

        var menu = new DockMenuWindow();

        if (string.Equals(widgetKey, "Timer", StringComparison.OrdinalIgnoreCase))
        {
            menu.AddItem(FocusTimerService.IsRunning ? "Pause Timer" : "Start Timer", FocusTimerService.ToggleStartPause);
            menu.AddItem("Reset Timer", FocusTimerService.Reset);
            menu.AddSeparator();
        }
        else if (string.Equals(widgetKey, "Clock", StringComparison.OrdinalIgnoreCase))
        {
            menu.AddItem("Copy Date & Time", () =>
            {
                try
                {
                    System.Windows.Clipboard.SetText(ClockFormatter.Format(DateTime.Now, _config.TopBarClockFormat, _config.CustomClockFormat));
                }
                catch { }
            });
            menu.AddSeparator();
        }

        var currentZone = GetWidgetZone(_config, widgetKey);
        menu.AddSubmenu("Move to Zone   ›", zoneMenu =>
        {
            zoneMenu.AddItem("Left", () => SetWidgetZone(widgetKey, TopBarWidgetZone.Left), isChecked: currentZone == TopBarWidgetZone.Left);
            zoneMenu.AddItem("Center", () => SetWidgetZone(widgetKey, TopBarWidgetZone.Center), isChecked: currentZone == TopBarWidgetZone.Center);
            zoneMenu.AddItem("Right", () => SetWidgetZone(widgetKey, TopBarWidgetZone.Right), isChecked: currentZone == TopBarWidgetZone.Right);
        });

        if (Screen.AllScreens.Length > 1)
        {
            _config.TopBarWidgetDisplayOverrides ??= new Dictionary<string, WidgetDisplayOverride>(StringComparer.OrdinalIgnoreCase);
            var currentScope = _config.TopBarWidgetDisplayOverrides.TryGetValue(widgetKey, out var ov)
                ? ov
                : WidgetDisplayOverride.UseGlobal;
            menu.AddSubmenu("Display Scope   ›", scopeMenu =>
            {
                scopeMenu.AddItem("Use Global", () => SetWidgetDisplayOverride(widgetKey, WidgetDisplayOverride.UseGlobal), isChecked: currentScope == WidgetDisplayOverride.UseGlobal);
                scopeMenu.AddItem("All Displays", () => SetWidgetDisplayOverride(widgetKey, WidgetDisplayOverride.AllDisplays), isChecked: currentScope == WidgetDisplayOverride.AllDisplays);
                scopeMenu.AddItem("Primary Only", () => SetWidgetDisplayOverride(widgetKey, WidgetDisplayOverride.PrimaryOnly), isChecked: currentScope == WidgetDisplayOverride.PrimaryOnly);
            });
        }

        menu.AddItem($"Hide {displayName}", () =>
        {
            _config.TopBarHiddenWidgets ??= [];
            if (!_config.TopBarHiddenWidgets.Any(w => string.Equals(w, widgetKey, StringComparison.OrdinalIgnoreCase)))
                _config.TopBarHiddenWidgets.Add(widgetKey);
            ConfigManager.Save(_config);
            WidgetConfigChanged?.Invoke();
        });

        string settingsCategory = widgetKey switch
        {
            "Media" => "Media",
            "Notifications" => "Notifications",
            "Spotlight" => "Spotlight",
            "Wallpaper" => "Wallpaper",
            "Clock" => "TopBar",
            _ => "TopBarWidgets"
        };

        menu.AddSeparator();
        menu.AddItem("Widget Settings...", () =>
        {
            if (WidgetSettingsRequested is not null)
                WidgetSettingsRequested.Invoke(settingsCategory);
            else
                PreferencesRequested?.Invoke();
        });

        menu.ShowAtCursor(showBottomCaret: false);
    }

    private void SetWidgetZone(string widgetKey, TopBarWidgetZone zone)
    {
        _config.TopBarWidgetZones ??= new Dictionary<string, TopBarWidgetZone>(StringComparer.OrdinalIgnoreCase);
        _config.TopBarWidgetZones[widgetKey] = zone;
        ConfigManager.Save(_config);
        WidgetConfigChanged?.Invoke();
    }

    private void SetWidgetDisplayOverride(string widgetKey, WidgetDisplayOverride scope)
    {
        _config.TopBarWidgetDisplayOverrides ??= new Dictionary<string, WidgetDisplayOverride>(StringComparer.OrdinalIgnoreCase);
        if (scope == WidgetDisplayOverride.UseGlobal)
            _config.TopBarWidgetDisplayOverrides.Remove(widgetKey);
        else
            _config.TopBarWidgetDisplayOverrides[widgetKey] = scope;
        ConfigManager.Save(_config);
        WidgetConfigChanged?.Invoke();
    }

    private string ResolveMediaPillText(MediaNowPlaying media)
    {
        bool popupClosed = _activePopup is not MediaPopupWindow;
        if (_config.ShowMusicLyrics && popupClosed && media.IsPlaying && !string.IsNullOrWhiteSpace(media.Title))
        {
            if (LyricsService.TryGetCached(media.Artist, media.Title, out var lyrics))
            {
                if (lyrics.Found && lyrics.IsSynced)
                {
                    int idx = LyricsService.GetActiveLineIndex(lyrics.SyncedLines, media.Position);
                    if (idx >= 0 && idx < lyrics.SyncedLines.Count)
                    {
                        string line = lyrics.SyncedLines[idx].Text.Trim();
                        if (!string.IsNullOrEmpty(line) && line != "♪")
                            return line;
                    }
                }
            }
            else
            {
                string fetchKey = $"{media.Artist}|{media.Title}";
                if (!string.Equals(fetchKey, _lastMediaLyricsFetchKey, StringComparison.Ordinal))
                {
                    _lastMediaLyricsFetchKey = fetchKey;
                    _ = LyricsService.GetLyricsSharedAsync(media.Artist, media.Title, media.Album, media.Duration);
                }
            }
        }
        return media.DisplayText;
    }

    private static readonly LinearGradientBrush MarqueeEdgeFadeMask = CreateMarqueeFadeMask();

    private static LinearGradientBrush CreateMarqueeFadeMask()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 0)
        };
        b.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
        b.GradientStops.Add(new GradientStop(Colors.White, 0.07));
        b.GradientStops.Add(new GradientStop(Colors.White, 0.93));
        b.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
        b.Freeze();
        return b;
    }

    private void UpdateMediaPillMarquee(string text)
    {
        string stateKey = $"{(int)_config.MusicMarqueeMode}|{text}";
        if (string.Equals(stateKey, _lastMediaPillText, StringComparison.Ordinal))
            return;
        _lastMediaPillText = stateKey;

        MediaTrackTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        MediaTrackCloneTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        MediaTrackTranslate.X = 0;
        MediaTrackCloneTranslate.X = 0;
        System.Windows.Controls.Canvas.SetLeft(MediaTrackText, 0);
        MediaTrackTextClone.Visibility = Visibility.Collapsed;
        MediaTrackText.MaxWidth = double.PositiveInfinity;
        MediaTrackText.TextTrimming = TextTrimming.None;
        MediaTextViewport.OpacityMask = null;

        MediaTrackText.Text = text;
        MediaTrackText.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

        double textW = Math.Ceiling(MediaTrackText.DesiredSize.Width);
        double textH = Math.Max(15, Math.Ceiling(MediaTrackText.DesiredSize.Height));
        const double fixedViewportW = 175.0;

        MediaTextViewport.Width = fixedViewportW;
        MediaTextViewport.Height = textH;
        MediaTextCanvas.Width = fixedViewportW;
        MediaTextCanvas.Height = textH;

        if (textW <= fixedViewportW)
        {
            System.Windows.Controls.Canvas.SetLeft(MediaTrackText, Math.Max(0, (fixedViewportW - textW) / 2.0));
            return;
        }

        if (_config.MusicMarqueeMode == MusicMarqueeMode.StaticEllipsis)
        {
            MediaTrackText.MaxWidth = fixedViewportW;
            MediaTrackText.TextTrimming = TextTrimming.CharacterEllipsis;
            return;
        }

        MediaTextViewport.OpacityMask = MarqueeEdgeFadeMask;

        if (_config.MusicMarqueeMode == MusicMarqueeMode.ContinuousLoop)
        {
            const double gap = 36.0;
            double cycleDist = textW + gap;
            double durSec = Math.Clamp(cycleDist / 36.0, 2.2, 14.0);
            var dur = TimeSpan.FromSeconds(durSec);

            MediaTrackTextClone.Text = text;
            MediaTrackTextClone.Visibility = Visibility.Visible;

            MediaTrackTranslate.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, -cycleDist, dur) { RepeatBehavior = RepeatBehavior.Forever });
            MediaTrackCloneTranslate.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(cycleDist, 0, dur) { RepeatBehavior = RepeatBehavior.Forever });
            return;
        }

        double overflow = textW - fixedViewportW + 8.0;
        double scrollSeconds = Math.Clamp(overflow / 38.0, 1.4, 8.0);

        if (_config.MusicMarqueeMode == MusicMarqueeMode.PingPong)
        {
            const double hold = 0.7;
            var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold + scrollSeconds))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold + scrollSeconds + hold))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold + scrollSeconds + hold + scrollSeconds))));
            MediaTrackTranslate.BeginAnimation(TranslateTransform.XProperty, anim);
            return;
        }

        // Default: Scroll & Pause
        const double pauseStart = 0.65;
        const double pauseEnd = 1.0;
        var scrollPauseAnim = new DoubleAnimationUsingKeyFrames
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        scrollPauseAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(pauseStart))));
        scrollPauseAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(pauseStart + scrollSeconds))));
        scrollPauseAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(pauseStart + scrollSeconds + pauseEnd))));

        MediaTrackTranslate.BeginAnimation(TranslateTransform.XProperty, scrollPauseAnim);
    }

    private void UpdateVolumeBadge()
    {
        var (vol, muted) = AudioService.GetVolumeState();
        UpdateVolumeBadge(vol, muted);
    }

    private void UpdateVolumeBadge(int vol, bool muted)
    {
        bool silent = muted || vol == 0;
        VolMuteSlash.Visibility = silent ? Visibility.Visible : Visibility.Collapsed;
        VolWave1.Visibility = !silent ? Visibility.Visible : Visibility.Collapsed;
        VolWave2.Visibility = (!silent && vol >= 45) ? Visibility.Visible : Visibility.Collapsed;
        MergedVolMuteSlash.Visibility = silent ? Visibility.Visible : Visibility.Collapsed;
        MergedVolWave1.Visibility = !silent ? Visibility.Visible : Visibility.Collapsed;
        MergedVolWave2.Visibility = (!silent && vol >= 45) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowVolumeFeedback(int vol, bool muted, FrameworkElement anchor)
    {
        bool silent = muted || vol <= 0;

        // 1. Inline volume % inside ControlCenterBtn (when visible in Separate mode)
        if (ControlCenterBtn.Visibility == Visibility.Visible)
        {
            VolumeInlineText.Text = silent ? "0%" : $"{vol}%";
            VolumeInlineText.Visibility = Visibility.Visible;
            if (_volumeInlineTimer is null)
            {
                _volumeInlineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1450) };
                _volumeInlineTimer.Tick += (_, _) =>
                {
                    _volumeInlineTimer.Stop();
                    VolumeInlineText.Visibility = Visibility.Collapsed;
                };
            }
            _volumeInlineTimer.Stop();
            _volumeInlineTimer.Start();
        }

        // 2. Floating Mini OSD Pill strictly below the scrolled anchor pill
        _volumeOsdWindow ??= new VolumeOsdWindow();
        _volumeOsdWindow.ShowVolume(vol, silent, anchor, _targetScreen, Height, GetEffectivePopupTheme());
    }

    private void PopupPill_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not FrameworkElement anchor || _isDraggingWidget) return;
        if (_config.TopBarPopupTriggerMode == TopBarPopupTriggerMode.ClickOnly) return;
        if (_suppressedHoverAnchor == anchor) return;
        if (_activePopup is SystemStatsPopupWindow { IsPinned: true }) return;
        if (_activePopup is not null && _activePopupAnchor == anchor) return;

        if (_activePopup is not null)
        {
            _hoverOpenTimer.Stop();
            _pendingHoverAnchor = null;
            OpenPopupForAnchor(anchor);
        }
        else if (_config.TopBarPopupTriggerMode == TopBarPopupTriggerMode.AlwaysHover)
        {
            _pendingHoverAnchor = anchor;
            _hoverOpenTimer.Stop();
            _hoverOpenTimer.Start();
        }
    }

    private void PopupPill_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not FrameworkElement anchor) return;
        if (_pendingHoverAnchor == anchor)
        {
            _hoverOpenTimer.Stop();
            _pendingHoverAnchor = null;
        }
        if (_suppressedHoverAnchor == anchor)
            _suppressedHoverAnchor = null;
    }

    private void CloseActivePopup()
    {
        UninstallOutsideClickHook();
        if (_activePopup is null) return;
        var popup = _activePopup;
        _activePopup = null;
        _activePopupAnchor = null;
        try { popup.Close(); } catch { }
    }

    private void ToggleOrOpenPopup(FrameworkElement anchor)
    {
        _hoverOpenTimer.Stop();
        _pendingHoverAnchor = null;

        if (_activePopup is not null && _activePopupAnchor == anchor)
        {
            _suppressedHoverAnchor = anchor;
            CloseActivePopup();
            return;
        }

        if (_lastClosedAnchor == anchor && (DateTime.UtcNow - _lastClosedUtc).TotalMilliseconds < 350)
        {
            _suppressedHoverAnchor = anchor;
            return;
        }

        OpenPopupForAnchor(anchor);
    }

    private void OpenPopupForAnchor(FrameworkElement anchor)
    {
        if (_activePopup is not null && _activePopupAnchor == anchor)
            return;

        CloseActivePopup();

        Window? popup = null;
        var theme = GetEffectivePopupTheme();

        if (anchor == ClockPill)
        {
            var cp = new ClockPopupWindow(theme);
            cp.ShowBelowAnchor(anchor, _targetScreen, Height);
            popup = cp;
        }
        else if (anchor == TrayBtn)
        {
            var tp = new TrayPopupWindow(theme);
            tp.ShowBelowAnchor(TrayBtn, _targetScreen, Height);
            popup = tp;
        }
        else if (anchor == ControlCenterBtn)
        {
            var cc = new ControlCenterWindow(theme);
            cc.AudioStateChanged += UpdateVolumeBadge;
            cc.ShowBelowAnchor(ControlCenterBtn, _targetScreen, Height);
            popup = cc;
        }
        else if (anchor == MergedStatusPill)
        {
            var qs = new QuickSettingsPopupWindow(theme);
            qs.AudioStateChanged += UpdateVolumeBadge;
            qs.OpenWifiSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
            {
                var np = new NetworkPopupWindow(GetEffectivePopupTheme());
                np.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
                np.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
                np.OpenWifiSubmenu();
                return np;
            });
            qs.OpenBluetoothSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
            {
                var np = new NetworkPopupWindow(GetEffectivePopupTheme());
                np.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
                np.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
                np.OpenBluetoothSubmenu();
                return np;
            });
            qs.OpenSoundSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
            {
                var cc = new ControlCenterWindow(GetEffectivePopupTheme());
                cc.EnableBackButton();
                cc.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
                cc.AudioStateChanged += UpdateVolumeBadge;
                cc.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
                return cc;
            });
            qs.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
            popup = qs;
        }
        else if (anchor == ProfileBtn)
        {
            var up = new UserProfilePopupWindow(theme);
            up.PreferencesRequested += () => PreferencesRequested?.Invoke();
            up.ShowBelowAnchor(ProfileBtn, _targetScreen, Height);
            popup = up;
        }
        else if (anchor == StatsPill)
        {
            var sp = new SystemStatsPopupWindow(theme, _statusService);
            sp.ShowBelowAnchor(StatsPill, _targetScreen, Height);
            popup = sp;
        }
        else if (anchor == BatteryPill)
        {
            var bp = new BatteryPopupWindow(theme);
            bp.ShowBelowAnchor(BatteryPill, _targetScreen, Height);
            popup = bp;
        }
        else if (anchor == WifiPill)
        {
            var np = new NetworkPopupWindow(theme);
            np.ShowBelowAnchor(WifiPill, _targetScreen, Height);
            popup = np;
        }
        else if (anchor == MediaPill)
        {
            var mp = new MediaPopupWindow(theme, _config.MusicWidgetStyle, _config.MusicVisualizerMode, _config.ShowMusicLyrics);
            mp.AudioStateChanged += UpdateVolumeBadge;
            mp.LyricsToggled += enabled =>
            {
                _config.ShowMusicLyrics = enabled;
                ConfigManager.Save(_config);
            };
            mp.ShowBelowAnchor(MediaPill, _targetScreen, Height,
                _config.TopBarStyle is TopBarStyle.Notch or TopBarStyle.CornerWings ? CenterIsland : null);
            popup = mp;
        }
        else if (anchor == TimerPill)
        {
            var tmr = new TimerPopupWindow(theme);
            tmr.ShowBelowAnchor(TimerPill, _targetScreen, Height);
            popup = tmr;
        }
        else if (anchor == NotificationsBtn)
        {
            var np = new NotificationPopupWindow(theme, _config);
            np.NotificationsUpdated += () => UpdateNotificationBadge(NotificationCenterService.CachedCount);
            np.ShowBelowAnchor(NotificationsBtn, _targetScreen, Height);
            popup = np;
        }
        else if (anchor == WindowManagerBtn)
        {
            var wm = new WindowManagerPopupWindow(theme, _config, _lastForegroundHwnd);
            wm.ShowBelowAnchor(WindowManagerBtn, _targetScreen, Height);
            popup = wm;
        }

        if (popup is null) return;

        DockSkinService.ApplyPopupSkin(popup, _config);
        _activePopup = popup;
        _activePopupAnchor = anchor;
        InstallOutsideClickHook(anchor);
        popup.Closed += (_, _) =>
        {
            if (_activePopup == popup)
            {
                UninstallOutsideClickHook();
                _activePopup = null;
                _activePopupAnchor = null;
            }
            _lastClosedAnchor = anchor;
            _lastClosedUtc = DateTime.UtcNow;
        };
    }

    private void InstallOutsideClickHook(FrameworkElement anchor)
    {
        UninstallOutsideClickHook();
        try
        {
            var topLeft = anchor.PointToScreen(new System.Windows.Point(0, 0));
            var botRight = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth, anchor.ActualHeight));
            _activeAnchorScreenRect = new Win32.RECT
            {
                Left = (int)Math.Floor(topLeft.X),
                Top = (int)Math.Floor(topLeft.Y),
                Right = (int)Math.Ceiling(botRight.X),
                Bottom = (int)Math.Ceiling(botRight.Y)
            };

            _mouseHookProc = OutsideMouseHookCallback;
            using var curModule = System.Diagnostics.Process.GetCurrentProcess().MainModule;
            IntPtr modHandle = Win32.GetModuleHandle(curModule?.ModuleName);
            _mouseHookHandle = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _mouseHookProc, modHandle, 0);
        }
        catch
        {
            // Ignore hook installation errors
        }
    }

    private void UninstallOutsideClickHook()
    {
        if (_mouseHookHandle != IntPtr.Zero)
        {
            Win32.UnhookWindowsHookEx(_mouseHookHandle);
            _mouseHookHandle = IntPtr.Zero;
        }
        _mouseHookProc = null;
    }

    private IntPtr OutsideMouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _activePopup is not null)
        {
            int msg = wParam.ToInt32();
            if (msg == Win32.WM_LBUTTONDOWN || msg == Win32.WM_RBUTTONDOWN)
            {
                var info = System.Runtime.InteropServices.Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
                var pt = info.pt;

                bool inAnchor = pt.X >= _activeAnchorScreenRect.Left && pt.X <= _activeAnchorScreenRect.Right &&
                                pt.Y >= _activeAnchorScreenRect.Top && pt.Y <= _activeAnchorScreenRect.Bottom;

                if (!inAnchor)
                {
                    IntPtr popupHwnd = new System.Windows.Interop.WindowInteropHelper(_activePopup).Handle;
                    bool inPopup = false;
                    if (popupHwnd != IntPtr.Zero && Win32.GetWindowRect(popupHwnd, out var popupRect))
                    {
                        inPopup = pt.X >= popupRect.Left && pt.X <= popupRect.Right &&
                                  pt.Y >= popupRect.Top && pt.Y <= popupRect.Bottom;
                    }

                    if (!inPopup && popupHwnd != IntPtr.Zero)
                    {
                        IntPtr hitHwnd = Win32.WindowFromPoint(pt);
                        if (hitHwnd != IntPtr.Zero && Win32.GetAncestor(hitHwnd, Win32.GA_ROOTOWNER) == popupHwnd)
                            inPopup = true;
                    }

                    if (!inPopup && _activePopup is not SystemStatsPopupWindow { IsPinned: true })
                        Dispatcher.BeginInvoke(CloseActivePopup);
                }
            }
        }
        return Win32.CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
    }

    private void Clock_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        if (sender is not FrameworkElement anchor) return;
        ToggleOrOpenPopup(anchor);
    }

    private void SpotlightBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        SpotlightRequested?.Invoke();
    }

    private void WallpaperBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        WallpaperSwitcherRequested?.Invoke(WallpaperBtn, Height);
    }

    public void OpenNotificationsPopup() => OpenPopupForAnchor(NotificationsBtn);

    private void NotificationsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(NotificationsBtn);
    }

    private void WindowManagerBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(WindowManagerBtn);
    }

    private void OnNotificationCountChanged(int count)
    {
        Dispatcher.BeginInvoke(() => UpdateNotificationBadge(count));
    }

    private void UpdateNotificationBadge(int count)
    {
        bool dnd = _config.NotificationDoNotDisturb;
        NotificationsIconText.Text = dnd ? "\uE7ED" : "\uEA8F";
        NotificationsIconText.Opacity = dnd ? 0.60 : 1.0;
        NotificationsBtn.ToolTip = dnd ? "Notifications (Do Not Disturb)" : "Notifications";

        if (count > 0 && !dnd)
        {
            NotificationsBadgeText.Text = count > 99 ? "99+" : count.ToString();
            NotificationsBadge.Visibility = Visibility.Visible;
        }
        else
        {
            NotificationsBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void TrayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(TrayBtn);
    }

    private void ControlCenter_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(ControlCenterBtn);
    }

    private void MergedStatusPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(MergedStatusPill);
    }

    private void LoadProfileBadge()
    {
        var profile = UserProfileService.GetProfile();
        ProfileInitialText.Text = profile.Initial;
        if (profile.Avatar is not null)
        {
            ProfileAvatarImage.Source = profile.Avatar;
            ProfileAvatarImage.Visibility = Visibility.Visible;
            ProfileInitialText.Visibility = Visibility.Collapsed;
        }
    }

    private void ProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(ProfileBtn);
    }

    private void StatsPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(StatsPill);
        e.Handled = true;
    }

    private void BatteryPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(BatteryPill);
        e.Handled = true;
    }

    private void WifiPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(WifiPill);
        e.Handled = true;
    }

    private void MediaTrack_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(MediaPill);
        e.Handled = true;
    }

    private void TimerPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        ToggleOrOpenPopup(TimerPill);
    }

    private void OnFocusTimerStateChanged()
    {
        Dispatcher.BeginInvoke(UpdateTimerPillText);
    }

    private void UpdateTimerPillText()
    {
        TimerPillText.Text = FocusTimerService.FormattedRemaining;
        TimerPillText.Foreground = FocusTimerService.IsRunning
            ? BrushGreen
            : ActiveAppText.Foreground;
    }

    private QuickSettingsPopupWindow CreateAndShowQuickSettings()
    {
        var qs = new QuickSettingsPopupWindow(GetEffectivePopupTheme());
        qs.AudioStateChanged += UpdateVolumeBadge;
        qs.OpenWifiSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
        {
            var np = new NetworkPopupWindow(GetEffectivePopupTheme());
            np.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
            np.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
            np.OpenWifiSubmenu();
            return np;
        });
        qs.OpenBluetoothSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
        {
            var np = new NetworkPopupWindow(GetEffectivePopupTheme());
            np.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
            np.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
            np.OpenBluetoothSubmenu();
            return np;
        });
        qs.OpenSoundSubmenuRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () =>
        {
            var cc = new ControlCenterWindow(GetEffectivePopupTheme());
            cc.EnableBackButton();
            cc.BackToControlCenterRequested += () => OpenSubPopupFromMerged(MergedStatusPill, () => CreateAndShowQuickSettings());
            cc.AudioStateChanged += UpdateVolumeBadge;
            cc.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
            return cc;
        });
        qs.ShowBelowAnchor(MergedStatusPill, _targetScreen, Height);
        return qs;
    }

    private void OpenSubPopupFromMerged(FrameworkElement anchor, Func<Window> createAndShow)
    {
        Dispatcher.BeginInvoke(() =>
        {
            CloseActivePopup();
            var sub = createAndShow();
            DockSkinService.ApplyPopupSkin(sub, _config);
            _activePopup = sub;
            _activePopupAnchor = anchor;
            sub.Closed += (_, _) =>
            {
                if (_activePopup == sub)
                {
                    UninstallOutsideClickHook();
                    _activePopup = null;
                    _activePopupAnchor = null;
                    _lastClosedAnchor = anchor;
                    _lastClosedUtc = DateTime.UtcNow;
                }
            };
            InstallOutsideClickHook(anchor);
        }, DispatcherPriority.Input);
    }

    private void ControlCenter_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _lastInternalVolumeScrollUtc = DateTime.UtcNow;
        int current = AudioService.GetVolumePercent();
        int delta = e.Delta > 0 ? 4 : -4;
        int next = Math.Clamp(current + delta, 0, 100);
        if (next > 0 && AudioService.IsMuted())
            AudioService.SetMuted(false);
        AudioService.SetVolumePercent(next);
        bool muted = AudioService.IsMuted() || next <= 0;
        UpdateVolumeBadge(next, muted);

        if (_activePopup is QuickSettingsPopupWindow qs)
        {
            qs.SyncVolumeFromExternal(next, muted);
            return;
        }
        if (_activePopup is ControlCenterWindow cc)
        {
            cc.SyncVolumeFromExternal(next, muted);
            return;
        }

        var anchor = sender as FrameworkElement ??
                     (_config.TopBarStatusPillMode == StatusPillMode.Merged ? (FrameworkElement)MergedStatusPill : ControlCenterBtn);
        ShowVolumeFeedback(next, muted, anchor);
    }

    private void MediaPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PREV_TRACK);
    }

    private void MediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PLAY_PAUSE);
    }

    private void MediaNext_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_NEXT_TRACK);
    }

    private void SetEqualizerAnimating(bool active)
    {
        if (TopBarDataHub.IsPowerSavingActive())
            active = false;

        if (active == _isEqAnimating) return;
        _isEqAnimating = active;

        if (!active)
        {
            _eqStoryboard?.Stop();
            return;
        }

        if (_eqStoryboard is null)
        {
            _eqStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(_eqStoryboard, 30);

            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            (FrameworkElement Target, double From, double To, int Ms)[] specs =
            [
                (EqBar1, 0.22, 0.68, 420),
                (EqBar2, 0.85, 0.28, 310),
                (EqBar3, 0.35, 1.00, 360),
                (EqBar4, 0.78, 0.25, 450),
                (EqBar5, 0.24, 0.62, 390)
            ];

            foreach (var (target, from, to, ms) in specs)
            {
                var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
                {
                    AutoReverse = true,
                    EasingFunction = ease
                };
                Storyboard.SetTarget(anim, target);
                Storyboard.SetTargetProperty(anim, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
                _eqStoryboard.Children.Add(anim);
            }
        }

        _eqStoryboard.Begin();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _eqStoryboard?.Stop();
        _tickTimer.Stop();
    }
}
