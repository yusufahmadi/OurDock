using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Services;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class QuickSettingsPopupWindow : Window
{
    private bool _isClosing;
    private bool _isUpdatingUi;
    private bool _wifiOn = true;
    private bool _btOn;
    private bool _energySaverOn;
    private DateTime _energySaverCooldownUntilUtc = DateTime.MinValue;
    private SolidColorBrush _inactiveTileBrush = new(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    public event Action? AudioStateChanged;
    public event Action? OpenWifiSubmenuRequested;
    public event Action? OpenBluetoothSubmenuRequested;
    public event Action? OpenSoundSubmenuRequested;

    public QuickSettingsPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        SyncAudio();
        SyncBrightness();
        SyncBattery();
        Loaded += async (_, _) => await SyncConnectivityAsync();
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        PopupRoot.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA)
            : Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        PopupRoot.BorderBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(0x28, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        var primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        var secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x52, 0x5A, 0x6B) : Color.FromRgb(0x9A, 0xA2, 0xB2));
        var cardBg = new SolidColorBrush(isLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        _inactiveTileBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x18, 0x00, 0x00, 0x00) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

        HeaderText.Foreground = primary;
        VolumeTitle.Foreground = primary;
        BrightnessTitle.Foreground = primary;
        VolumeValueText.Foreground = secondary;
        BrightnessValueText.Foreground = secondary;
        BatteryPctText.Foreground = primary;
        BatteryShellBorder.BorderBrush = primary;
        BatteryCap.Background = primary;
        MuteIconPath.Fill = primary;
        MuteIconPath.Stroke = primary;
        SoundSubmenuIcon.Stroke = primary;
        SettingsGearIcon.Foreground = secondary;

        VolumeCard.Background = cardBg;
        BrightnessCard.Background = cardBg;
        BatteryCard.Background = cardBg;
        PowerModeBtn.Background = _inactiveTileBrush;
        PowerModeBtn.Foreground = primary;
        AirplaneTile.Background = _inactiveTileBrush;
        EnergySaverTile.Background = _inactiveTileBrush;
        NotificationTile.Background = _inactiveTileBrush;
        QuickPanelTile.Background = _inactiveTileBrush;
    }

    private async Task SyncConnectivityAsync()
    {
        var (wifiOn, btOn) = await NetworkStatusService.GetRadioStatesAsync();
        var net = await Task.Run(NetworkStatusService.GetStatus);
        if (_isClosing) return;

        _wifiOn = wifiOn;
        _btOn = btOn;
        WifiTile.Background = wifiOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        WifiTileLabel.Text = wifiOn && !string.IsNullOrWhiteSpace(net.Label) ? net.Label : "Wi-Fi";
        BtTile.Background = btOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        BtTileLabel.Text = btOn ? "Bluetooth" : "BT Off";
    }

    private void SyncAudio()
    {
        var (vol, muted) = AudioService.GetVolumeState();
        SyncVolumeFromExternal(vol, muted);
    }

    public void SyncVolumeFromExternal(int vol, bool muted)
    {
        _isUpdatingUi = true;
        VolumeSlider.Value = Math.Clamp(vol, 0, 100);
        VolumeValueText.Text = muted ? "Muted" : $"{vol}%";
        _isUpdatingUi = false;
    }

    private void SyncBrightness()
    {
        int? br = BrightnessService.GetBrightnessPercent();
        if (br.HasValue)
        {
            _isUpdatingUi = true;
            BrightnessSlider.Value = br.Value;
            BrightnessValueText.Text = $"{br.Value}%";
            BrightnessCard.Visibility = Visibility.Visible;
            _energySaverOn = br.Value <= 70;
            EnergySaverTile.Background = _energySaverOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
            _isUpdatingUi = false;
        }
        else
        {
            BrightnessCard.Visibility = Visibility.Collapsed;
        }
    }

    private void SyncBattery()
    {
        var bat = PowerService.GetBatteryDetail(forceRefreshPlans: false);
        var activePlan = bat.Plans?.FirstOrDefault(p => p.IsActive);
        if (activePlan is not null && !string.IsNullOrWhiteSpace(activePlan.Name))
            PowerModeBtn.Content = activePlan.Name;

        if (!bat.HasBattery)
        {
            BatteryPctText.Text = "AC Power";
            BatteryFillBar.Width = 13;
            BatteryBoltIcon.Visibility = Visibility.Visible;
            return;
        }

        BatteryPctText.Text = $"{bat.Percent}%";
        BatteryFillBar.Width = Math.Max(1.5, 13.0 * Math.Clamp(bat.Percent, 0, 100) / 100.0);
        BatteryFillBar.Background = new SolidColorBrush(bat.Percent <= 20
            ? Color.FromRgb(0xF8, 0x71, 0x71)
            : bat.Percent <= 45
                ? Color.FromRgb(0xFA, 0xCC, 0x15)
                : Color.FromRgb(0x34, 0xD3, 0x99));
        BatteryBoltIcon.Visibility = bat.IsCharging ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 310;

        var screenPt = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight));
        double anchorCenterX = screenPt.X * dpiX;
        double sbLeft = screen.Bounds.Left * dpiX;
        double sbRight = screen.Bounds.Right * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;

        Left = Math.Clamp(anchorCenterX - w / 2.0, sbLeft + 8, sbRight - w - 8);
        Top = sbTop + topBarHeight + 6;
        Show();
        Activate();
    }

    private void WifiToggle_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        OpenWifiSubmenuRequested?.Invoke();
    }

    private void BtToggle_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        OpenBluetoothSubmenuRequested?.Invoke();
    }

    private void SoundSubmenu_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        OpenSoundSubmenuRequested?.Invoke();
    }

    private void Airplane_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:network-airplanemode");
    }

    private void EnergySaver_Click(object sender, RoutedEventArgs e)
    {
        if (DateTime.UtcNow < _energySaverCooldownUntilUtc)
            return;
        _energySaverCooldownUntilUtc = DateTime.UtcNow.AddSeconds(1.5);

        _energySaverOn = !_energySaverOn;
        int target = _energySaverOn ? 70 : 90;

        if (BrightnessCard.Visibility == Visibility.Visible)
        {
            _isUpdatingUi = true;
            BrightnessSlider.Value = target;
            BrightnessValueText.Text = $"{target}%";
            _isUpdatingUi = false;
        }
        EnergySaverTile.Background = _energySaverOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        BrightnessService.QueueBrightness(target);
    }

    private void NotificationTile_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenNotificationsCenter();
    }

    private void QuickPanelTile_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenQuickSettings();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi) return;
        int val = (int)Math.Round(e.NewValue);
        if (val > 0 && AudioService.IsMuted())
            AudioService.SetMuted(false);
        AudioService.SetVolumePercent(val);
        VolumeValueText.Text = $"{val}%";
        AudioStateChanged?.Invoke();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        bool next = !AudioService.IsMuted();
        AudioService.SetMuted(next);
        SyncAudio();
        AudioStateChanged?.Invoke();
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi) return;
        int val = (int)Math.Round(e.NewValue);
        BrightnessValueText.Text = $"{val}%";
        bool shouldSave = val <= 70;
        if (shouldSave != _energySaverOn)
        {
            _energySaverOn = shouldSave;
            EnergySaverTile.Background = _energySaverOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        }
        BrightnessService.QueueBrightness(val);
    }

    private void BrightnessCard_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 5 : -5;
        BrightnessSlider.Value = Math.Clamp(BrightnessSlider.Value + step, 0, 100);
        e.Handled = true;
    }

    private void VolumeCard_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 4 : -4;
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + step, 0, 100);
        e.Handled = true;
    }

    private void OpenWindowsSettings_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:");
    }

    private void PowerModeBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:powersleep");
    }

    private void Window_Deactivated(object? sender, EventArgs e) => CloseSafely();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            CloseSafely();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        try { Close(); } catch (InvalidOperationException) { }
    }
}
