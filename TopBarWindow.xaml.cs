using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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

    public event Action? PreferencesRequested;
    public event Action? RestartRequested;
    public event Action? HideTopBarRequested;
    public event Action? SpotlightRequested;
    public event Action? QuitRequested;
    public event Action<List<string>>? RightWidgetOrderChanged;

    public TopBarWindow()
    {
        InitializeComponent();

        _rightWidgetsByKey = new Dictionary<string, FrameworkElement>(StringComparer.OrdinalIgnoreCase)
        {
            ["Media"] = MediaPill,
            ["SystemStats"] = SystemStatsText,
            ["Battery"] = BatteryText,
            ["Spotlight"] = SpotlightBtn,
            ["SystemTray"] = TrayBtn,
            ["ControlCenter"] = ControlCenterBtn,
            ["Clock"] = RightClockText,
            ["Profile"] = ProfileBtn
        };

        foreach (var widget in _rightWidgetsByKey.Values)
        {
            widget.PreviewMouseLeftButtonDown += RightWidget_PreviewMouseLeftButtonDown;
            widget.PreviewMouseMove += RightWidget_PreviewMouseMove;
            widget.PreviewMouseLeftButtonUp += RightWidget_PreviewMouseLeftButtonUp;
            widget.LostMouseCapture += RightWidget_LostMouseCapture;
        }

        LoadProfileBadge();

        _tickTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _tickTimer.Tick += async (_, _) => await RefreshAsync();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, exStyle | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);

        PositionOnScreen();
        await RefreshAsync();
        _tickTimer.Start();
    }

    public void UpdateConfig(DockConfig config, IntPtr mainDockHwnd, Screen targetScreen)
    {
        _config = config;
        _mainDockHwnd = mainDockHwnd;
        _targetScreen = targetScreen;

        ApplyTheme(config);
        ApplyClockLayout(config);
        ApplyRightWidgetVisibility(config);
        ApplyRightWidgetOrder(config);

        var customLogo = IconHelper.LoadCustomImage(config.CustomAppLogoPath);
        if (customLogo is not null)
            TopBarLogo.Source = customLogo;

        PositionOnScreen();
        UpdateClockText();
    }

    private void ApplyClockLayout(DockConfig config)
    {
        LeftClockText.Visibility = config.TopBarClockPosition == TopBarClockPosition.Left
            ? Visibility.Visible
            : Visibility.Collapsed;
        CenterClockText.Visibility = config.TopBarClockPosition == TopBarClockPosition.Center
            ? Visibility.Visible
            : Visibility.Collapsed;
        RightClockText.Visibility = (config.TopBarClockPosition == TopBarClockPosition.Right && !IsWidgetHidden("Clock"))
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private bool IsWidgetHidden(string key)
        => _config.TopBarHiddenWidgets?.Any(w => string.Equals(w, key, StringComparison.OrdinalIgnoreCase)) == true;

    private void ApplyRightWidgetVisibility(DockConfig config)
    {
        MediaPill.Visibility = IsWidgetHidden("Media") ? Visibility.Collapsed : Visibility.Visible;
        SystemStatsText.Visibility = IsWidgetHidden("SystemStats") ? Visibility.Collapsed : Visibility.Visible;
        SpotlightBtn.Visibility = IsWidgetHidden("Spotlight") ? Visibility.Collapsed : Visibility.Visible;
        TrayBtn.Visibility = (config.SystemTrayMode == SystemTrayMode.Disabled || IsWidgetHidden("SystemTray"))
            ? Visibility.Collapsed
            : Visibility.Visible;
        ControlCenterBtn.Visibility = IsWidgetHidden("ControlCenter") ? Visibility.Collapsed : Visibility.Visible;
        ProfileBtn.Visibility = IsWidgetHidden("Profile") ? Visibility.Collapsed : Visibility.Visible;
        if (IsWidgetHidden("Battery"))
            BatteryText.Visibility = Visibility.Collapsed;
    }

    private TopBarTheme GetEffectivePopupTheme()
    {
        if (_config.TopBarTheme != TopBarTheme.MatchDockSkin)
            return _config.TopBarTheme;

        return _config.DockSkin == DockSkin.LightFrosted
            ? TopBarTheme.Light
            : TopBarTheme.Dark;
    }

    private void UpdateClockText()
    {
        string formatted = ClockFormatter.Format(DateTime.Now, _config.TopBarClockFormat, _config.CustomClockFormat);
        LeftClockText.Text = formatted;
        CenterClockText.Text = formatted;
        RightClockText.Text = formatted;
    }

    private void ApplyTheme(DockConfig config)
    {
        SolidColorBrush primary;
        SolidColorBrush secondary;

        switch (config.TopBarTheme)
        {
            case TopBarTheme.Light:
                BarContainer.Background = new SolidColorBrush(Color.FromArgb(0xF0, 0xF2, 0xF4, 0xF8));
                BarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0x00, 0x00, 0x00));
                MediaPill.Background = new SolidColorBrush(Color.FromArgb(0x14, 0x00, 0x00, 0x00));
                primary = new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20));
                secondary = new SolidColorBrush(Color.FromRgb(0x4A, 0x51, 0x62));
                break;

            case TopBarTheme.Dark:
                BarContainer.Background = new SolidColorBrush(Color.FromArgb(0xFA, 0x11, 0x13, 0x18));
                BarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                MediaPill.Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
                primary = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
                secondary = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xCE));
                break;

            case TopBarTheme.MatchDockSkin:
                var palette = DockSkinService.GetPalette(config.DockSkin);
                bool isLightSkin = config.DockSkin == DockSkin.LightFrosted;
                byte skinAlpha = (byte)(Math.Clamp(config.DockOpacity, 0.25, 1.0) * (isLightSkin ? 240 : 215));
                BarContainer.Background = new SolidColorBrush(Color.FromArgb(
                    skinAlpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B));
                BarContainer.BorderBrush = new SolidColorBrush(palette.PillBorderColor);
                MediaPill.Background = new SolidColorBrush(palette.TileBackgroundColor);
                primary = isLightSkin
                    ? new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20))
                    : new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
                secondary = isLightSkin
                    ? new SolidColorBrush(Color.FromRgb(0x4A, 0x51, 0x62))
                    : new SolidColorBrush(palette.RunningDotColor);
                break;

            case TopBarTheme.Transparent:
            default:
                byte alpha = (byte)(Math.Clamp(config.DockOpacity, 0.25, 1.0) * 190);
                BarContainer.Background = new SolidColorBrush(Color.FromArgb(alpha, 0x15, 0x18, 0x20));
                BarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
                MediaPill.Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
                primary = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
                secondary = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xCE));
                break;
        }

        ActiveAppText.Foreground = primary;
        LeftClockText.Foreground = primary;
        CenterClockText.Foreground = primary;
        RightClockText.Foreground = primary;
        SystemStatsText.Foreground = secondary;
        BatteryText.Foreground = secondary;
        MediaTrackText.Foreground = secondary;
        MediaPrevBtn.Foreground = primary;
        MediaPlayBtn.Foreground = primary;
        MediaNextBtn.Foreground = primary;
        SpotlightBtn.Foreground = primary;
        TrayBtn.Foreground = primary;
        ControlCenterBtn.Foreground = primary;
    }

    private void PositionOnScreen()
    {
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var b = _targetScreen.Bounds;
        var wa = _targetScreen.WorkingArea;
        Left = b.Left * dpiX;
        Top = b.Top * dpiY;
        Width = b.Width * dpiX;

        // If Windows locks a top taskbar reservation (e.g. Top taskbar), stretch TopBar seamlessly (+2px to cover DWM border)
        int lockedTopPx = wa.Top - b.Top;
        if (_config.HideWindowsTaskbar && lockedTopPx > 0 && lockedTopPx <= 64)
        {
            Height = Math.Max(28, (lockedTopPx * dpiY) + 2);
        }
        else
        {
            Height = 29;
        }
    }

    private async Task RefreshAsync()
    {
        if (!_config.ShowTopBar)
        {
            if (IsVisible) Hide();
            return;
        }

        UpdateClockText();
        UpdateVolumeBadge();

        var (shouldHide, appName, stats, media) = await Task.Run(async () =>
        {
            bool hide = _config.AutoHideMode is AutoHideMode.FullscreenOnly or AutoHideMode.FullscreenOrMaximized &&
                        WindowTracker.ShouldAutoHide(_mainDockHwnd, AutoHideMode.FullscreenOnly, DockPosition.Top, _targetScreen);
            string app = SystemStatusService.GetForegroundAppName(_mainDockHwnd, _hwnd);
            var snapshot = _statusService.Sample();
            var nowPlaying = await MediaSessionService.GetNowPlayingAsync();
            return (hide, app, snapshot, nowPlaying);
        });

        if (shouldHide)
        {
            if (Visibility == Visibility.Visible)
                Visibility = Visibility.Hidden;
            return;
        }

        if (Visibility != Visibility.Visible)
        {
            Visibility = Visibility.Visible;
            PositionOnScreen();
        }

        ActiveAppText.Text = appName;
        SystemStatsText.Text = $"CPU {stats.CpuPercent}%  •  RAM {stats.RamPercent}%";

        _lastMediaAppId = media.SourceAppId;
        MediaPlayBtn.Content = media.HasSession ? (media.IsPlaying ? "⏸" : "▶") : "⏯";
        if (!string.IsNullOrWhiteSpace(media.DisplayText))
        {
            MediaTrackText.Text = media.DisplayText;
            MediaTrackText.ToolTip = $"{media.DisplayText} (Click to open player)";
            MediaTrackText.Visibility = Visibility.Visible;
        }
        else
        {
            MediaTrackText.Visibility = Visibility.Collapsed;
        }

        if (stats.BatteryPercent.HasValue && !IsWidgetHidden("Battery"))
        {
            string icon = stats.IsCharging ? "⚡" : "🔋";
            BatteryText.Text = $"{icon} {stats.BatteryPercent.Value}%";
            if (BatteryText.Visibility != Visibility.Visible)
            {
                BatteryText.Visibility = Visibility.Visible;
                UpdateRightWidgetMargins();
            }
        }
        else if (BatteryText.Visibility != Visibility.Collapsed)
        {
            BatteryText.Visibility = Visibility.Collapsed;
            UpdateRightWidgetMargins();
        }
    }

    private void ApplyRightWidgetOrder(DockConfig config)
    {
        var normalized = TopBarWidgetOrderHelper.Normalize(config.TopBarRightOrder);
        if (_isDraggingWidget) return;

        bool alreadyMatches = RightWidgetsPanel.Children.Count == normalized.Count;
        if (alreadyMatches)
        {
            for (int i = 0; i < normalized.Count; i++)
            {
                if (RightWidgetsPanel.Children[i] is not FrameworkElement el ||
                    !string.Equals(el.Tag?.ToString(), normalized[i], StringComparison.OrdinalIgnoreCase))
                {
                    alreadyMatches = false;
                    break;
                }
            }
        }

        if (!alreadyMatches)
        {
            RightWidgetsPanel.Children.Clear();
            foreach (var key in normalized)
            {
                if (_rightWidgetsByKey.TryGetValue(key, out var widget))
                    RightWidgetsPanel.Children.Add(widget);
            }
        }

        UpdateRightWidgetMargins();
    }

    private static bool IsCompactIconButton(FrameworkElement el)
        => el.Tag is string key && key is "Spotlight" or "SystemTray" or "ControlCenter" or "Profile";

    private void UpdateRightWidgetMargins()
    {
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
        var order = new List<string>(RightWidgetsPanel.Children.Count);
        foreach (UIElement child in RightWidgetsPanel.Children)
        {
            if (child is FrameworkElement { Tag: string key })
                order.Add(key);
        }
        return TopBarWidgetOrderHelper.Normalize(order);
    }

    private void RightWidget_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement widget) return;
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

    private void LogoButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Preferences", () => PreferencesRequested?.Invoke());
        menu.AddItem("Hide Top Bar", () => HideTopBarRequested?.Invoke());
        menu.AddItem("Restart dock", () => RestartRequested?.Invoke());
        menu.AddSeparator();
        menu.AddItem("Lock Screen", PowerService.LockScreen);
        menu.AddItem("Sleep", PowerService.Sleep);
        menu.AddItem("Restart...", PowerService.RestartWindows);
        menu.AddItem("Shut Down...", PowerService.ShutDownWindows, isDestructive: true);
        menu.AddSeparator();
        menu.AddItem("Quit", () => QuitRequested?.Invoke(), isDestructive: true);
        menu.ShowAtCursor(showBottomCaret: false);
    }

    private void BarContainer_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Task Manager", NetworkStatusService.OpenTaskManager);
        menu.AddItem("Show Desktop", NetworkStatusService.ShowDesktop);
        menu.AddItem("Reset Widget Order", ResetRightWidgetOrder);
        menu.AddSeparator();
        menu.AddItem("Preferences", () => PreferencesRequested?.Invoke());
        menu.AddItem("Hide Top Bar", () => HideTopBarRequested?.Invoke());
        menu.AddItem("Restart dock", () => RestartRequested?.Invoke());
        menu.AddItem("Quit", () => QuitRequested?.Invoke(), isDestructive: true);
        menu.ShowAtCursor(showBottomCaret: false);
        e.Handled = true;
    }

    private void UpdateVolumeBadge()
    {
        bool muted = AudioService.IsMuted();
        int vol = AudioService.GetVolumePercent();
        ControlCenterBtn.Content = (muted || vol == 0) ? "🔇" : (vol < 45 ? "🔉" : "🔊");
        ControlCenterBtn.ToolTip = muted
            ? "Volume: Muted (Scroll to adjust, Click for Control Center)"
            : $"Volume: {vol}% (Scroll to adjust, Click for Control Center)";
    }

    private void Clock_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        if (sender is not FrameworkElement anchor) return;
        var popup = new ClockPopupWindow(GetEffectivePopupTheme());
        popup.ShowBelowAnchor(anchor, _targetScreen, Height);
    }

    private void SpotlightBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        SpotlightRequested?.Invoke();
    }

    private void TrayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        if (_config.SystemTrayMode == SystemTrayMode.NativePopup)
        {
            var popup = new TrayPopupWindow(GetEffectivePopupTheme());
            popup.ShowBelowAnchor(TrayBtn, _targetScreen, Height);
        }
        else if (_config.SystemTrayMode == SystemTrayMode.QuickPeek)
        {
            TaskbarService.ToggleTrayPeek();
        }
    }

    private void ControlCenter_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        var popup = new ControlCenterWindow(GetEffectivePopupTheme());
        popup.AudioStateChanged += UpdateVolumeBadge;
        popup.ShowBelowAnchor(ControlCenterBtn, _targetScreen, Height);
    }

    private void LoadProfileBadge()
    {
        var profile = UserProfileService.GetProfile();
        ProfileInitialText.Text = profile.Initial;
        ProfileBtn.ToolTip = $"{profile.DisplayName} ({profile.MachineName}) — Profile & Power";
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
        var popup = new UserProfilePopupWindow(GetEffectivePopupTheme());
        popup.PreferencesRequested += () => PreferencesRequested?.Invoke();
        popup.ShowBelowAnchor(ProfileBtn, _targetScreen, Height);
    }

    private void MediaTrack_Click(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClickAfterDrag) return;
        MediaSessionService.FocusSessionApp(_lastMediaAppId);
        e.Handled = true;
    }

    private void ControlCenter_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        int current = AudioService.GetVolumePercent();
        int delta = e.Delta > 0 ? 4 : -4;
        int next = Math.Clamp(current + delta, 0, 100);
        if (next > 0 && AudioService.IsMuted())
            AudioService.SetMuted(false);
        AudioService.SetVolumePercent(next);
        UpdateVolumeBadge();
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

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _tickTimer.Stop();
    }
}
