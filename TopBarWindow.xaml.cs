using System.Windows;
using System.Windows.Forms;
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
    private IntPtr _hwnd;
    private IntPtr _mainDockHwnd;
    private DockConfig _config = new();
    private Screen _targetScreen = Screen.PrimaryScreen ?? Screen.AllScreens[0];

    public event Action? PreferencesRequested;
    public event Action? RestartRequested;
    public event Action? HideTopBarRequested;
    public event Action? QuitRequested;

    public TopBarWindow()
    {
        InitializeComponent();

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

        byte alpha = (byte)(Math.Clamp(config.DockOpacity, 0.35, 1.0) * 235);
        BarContainer.Background = new SolidColorBrush(Color.FromArgb(alpha, 0x15, 0x18, 0x20));

        var customLogo = IconHelper.LoadCustomImage(config.CustomAppLogoPath);
        if (customLogo is not null)
            TopBarLogo.Source = customLogo;

        PositionOnScreen();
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

        ClockText.Text = DateTime.Now.ToString("ddd, MMM d  HH:mm");

        var (shouldHide, appName, stats) = await Task.Run(() =>
        {
            bool hide = _config.AutoHideMode is AutoHideMode.FullscreenOnly or AutoHideMode.FullscreenOrMaximized &&
                        WindowTracker.ShouldAutoHide(_mainDockHwnd, AutoHideMode.FullscreenOnly, DockPosition.Top, _targetScreen);
            string app = SystemStatusService.GetForegroundAppName(_mainDockHwnd, _hwnd);
            var snapshot = _statusService.Sample();
            return (hide, app, snapshot);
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

        if (stats.BatteryPercent.HasValue)
        {
            string icon = stats.IsCharging ? "⚡" : "🔋";
            BatteryText.Text = $"{icon} {stats.BatteryPercent.Value}%";
            BatteryText.Visibility = Visibility.Visible;
        }
        else
        {
            BatteryText.Visibility = Visibility.Collapsed;
        }
    }

    private void LogoButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new DockMenuWindow();
        menu.AddItem("Preferences", () => PreferencesRequested?.Invoke());
        menu.AddItem("Hide Top Bar", () => HideTopBarRequested?.Invoke());
        menu.AddItem("Restart dock", () => RestartRequested?.Invoke());
        menu.AddSeparator();
        menu.AddItem("Quit", () => QuitRequested?.Invoke(), isDestructive: true);
        menu.ShowAtCursor(showBottomCaret: false);
    }

    private void MediaPrev_Click(object sender, RoutedEventArgs e)
        => SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PREV_TRACK);

    private void MediaPlayPause_Click(object sender, RoutedEventArgs e)
        => SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PLAY_PAUSE);

    private void MediaNext_Click(object sender, RoutedEventArgs e)
        => SystemStatusService.SendMediaKey(Win32.VK_MEDIA_NEXT_TRACK);

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _tickTimer.Stop();
    }
}
