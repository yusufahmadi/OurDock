using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class NetworkPopupWindow : Window
{
    private enum SubPage { None, Wifi, Bluetooth }

    private bool _isClosing;
    private SubPage _currentSubPage = SubPage.None;
    private bool _wifiRadioOn = true;
    private bool _btRadioOn = true;
    private bool _radioBusy;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private Brush _cardBgBrush = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    private Brush _cardHoverBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
    private Brush _inactiveTileBrush = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));

    public event Action? BackToControlCenterRequested;

    public NetworkPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        _ = RefreshMainStatusAsync();
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        PopupRoot.Background = isLight
            ? new SolidColorBrush(Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA))
            : new SolidColorBrush(Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        PopupRoot.BorderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        _primaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        _secondaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x52, 0x5A, 0x6B) : Color.FromRgb(0x9A, 0xA2, 0xB2));
        _cardBgBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        _cardHoverBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x1C, 0x00, 0x00, 0x00) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        _inactiveTileBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));

        MainTitleText.Foreground = _primaryBrush;
        WifiLabelText.Foreground = _primaryBrush;
        BtLabelText.Foreground = _primaryBrush;
        QpLabelText.Foreground = _primaryBrush;
        AirLabelText.Foreground = _primaryBrush;
        SubHeaderText.Foreground = _primaryBrush;
        BackBtn.Foreground = _primaryBrush;
        RefreshSubBtn.Foreground = _primaryBrush;
        MoreSettingsText.Foreground = _secondaryBrush;

        QuickPanelPill.Background = _inactiveTileBrush;
        AirplanePill.Background = _inactiveTileBrush;
        QuickPanelIcon.Stroke = _primaryBrush;
        AirplaneIcon.Fill = _primaryBrush;
    }

    private async Task RefreshMainStatusAsync()
    {
        var (wifiOn, btOn) = await NetworkStatusService.GetRadioStatesAsync();
        if (_isClosing) return;
        _wifiRadioOn = wifiOn;
        _btRadioOn = btOn;

        var net = await Task.Run(NetworkStatusService.GetStatus);
        if (_isClosing) return;

        bool wifiActive = _wifiRadioOn && net.IsConnected;
        WifiLabelText.Text = !_wifiRadioOn ? "Wi-Fi (Off)" : (net.IsConnected ? net.Label : "Not connected");
        WifiPill.Background = _wifiRadioOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        var wifiFg = _wifiRadioOn ? System.Windows.Media.Brushes.White : _primaryBrush;
        WifiTileIcon.Stroke = wifiFg;
        if (!wifiActive && _wifiRadioOn)
            WifiLabelText.Text = "Not connected";

        var btDevices = _btRadioOn
            ? await NetworkStatusService.GetPairedBluetoothDevicesAsync()
            : [];
        if (_isClosing) return;

        int connectedBt = btDevices.Count(d => d.IsConnected);
        BtLabelText.Text = !_btRadioOn
            ? "Bluetooth (Off)"
            : (connectedBt > 0 ? $"Connected ({connectedBt})" : "Bluetooth");
        BtPill.Background = _btRadioOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        var btFg = _btRadioOn ? System.Windows.Media.Brushes.White : _primaryBrush;
        BtTileIcon.Stroke = btFg;
    }

    private void UpdateRadioSwitchVisual(bool isOn)
    {
        RadioSwitchBorder.Background = isOn ? AccentService.PrimaryBrush : _inactiveTileBrush;
        RadioSwitchKnob.HorizontalAlignment = isOn ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left;
    }

    private async void RadioSwitch_Click(object sender, MouseButtonEventArgs e)
    {
        if (_radioBusy || _currentSubPage == SubPage.None) return;
        _radioBusy = true;
        try
        {
            if (_currentSubPage == SubPage.Wifi)
            {
                bool target = !_wifiRadioOn;
                await NetworkStatusService.SetRadioStateAsync(Windows.Devices.Radios.RadioKind.WiFi, target);
                await Task.Delay(250);
                await RefreshMainStatusAsync();
                await ShowWifiSubmenuAsync();
            }
            else if (_currentSubPage == SubPage.Bluetooth)
            {
                bool target = !_btRadioOn;
                await NetworkStatusService.SetRadioStateAsync(Windows.Devices.Radios.RadioKind.Bluetooth, target);
                await Task.Delay(250);
                await RefreshMainStatusAsync();
                await ShowBluetoothSubmenuAsync();
            }
        }
        finally
        {
            _radioBusy = false;
        }
    }

    private FrameworkElement CreateWifiSignalIcon(int signalPercent, bool isSecured, bool isConnected)
    {
        var grid = new Grid
        {
            Width = 18,
            Height = 16,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var activeStroke = isConnected ? AccentService.PrimaryBrush : _primaryBrush;
        var dimStroke = new SolidColorBrush(Color.FromArgb(0x45, 0x80, 0x88, 0x98));

        // Outer arc (>= 75%), Mid arc (>= 45%), Inner arc/dot (>= 1%)
        grid.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 1.5,5 A 9.5,9.5 0 0 1 15.5,5"),
            Stroke = signalPercent >= 75 ? activeStroke : dimStroke,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        grid.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 3.8,7.4 A 6.2,6.2 0 0 1 13.2,7.4"),
            Stroke = signalPercent >= 45 ? activeStroke : dimStroke,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        grid.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 6.2,9.8 A 3.0,3.0 0 0 1 10.8,9.8"),
            Stroke = signalPercent >= 15 ? activeStroke : dimStroke,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        grid.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 2.6,
            Height = 2.6,
            Fill = signalPercent > 0 ? activeStroke : dimStroke,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(7.2, 11.2, 0, 0)
        });

        if (isSecured)
        {
            grid.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 13,10.5 L 13,9.2 A 1.5,1.5 0 0 1 16,9.2 L 16,10.5 M 12.2,10.5 L 16.8,10.5 L 16.8,14.2 L 12.2,14.2 Z"),
                Stroke = _secondaryBrush,
                StrokeThickness = 1.05,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = _cardBgBrush
            });
        }

        return grid;
    }

    public void OpenWifiSubmenu() => _ = ShowWifiSubmenuAsync();
    public void OpenBluetoothSubmenu() => _ = ShowBluetoothSubmenuAsync();

    private async Task ShowWifiSubmenuAsync()
    {
        _currentSubPage = SubPage.Wifi;
        MainView.Visibility = Visibility.Collapsed;
        SubView.Visibility = Visibility.Visible;
        SubHeaderText.Text = "Wi-Fi";
        MoreSettingsText.Text = "More Wi-Fi settings";
        UpdateRadioSwitchVisual(_wifiRadioOn);

        SubItemsPanel.Children.Clear();
        if (!_wifiRadioOn)
        {
            SubItemsPanel.Children.Add(new TextBlock
            {
                Text = "Wi-Fi is turned off.",
                FontSize = 11.5,
                Foreground = _secondaryBrush,
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        SubItemsPanel.Children.Add(new TextBlock
        {
            Text = "Scanning networks...",
            FontSize = 11.5,
            Foreground = _secondaryBrush,
            Margin = new Thickness(4, 6, 4, 6)
        });

        var networks = await Task.Run(NetworkStatusService.GetAvailableWifiNetworks);
        var activeDetails = await Task.Run(NetworkStatusService.GetActiveWifiDetails);
        if (_isClosing || _currentSubPage != SubPage.Wifi) return;

        SubItemsPanel.Children.Clear();
        if (networks.Count == 0)
        {
            SubItemsPanel.Children.Add(new TextBlock
            {
                Text = "No Wi-Fi networks found.",
                FontSize = 11.5,
                Foreground = _secondaryBrush,
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        foreach (var net in networks)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Background = _cardBgBrush,
                BorderBrush = net.IsConnected ? AccentService.PrimaryBrush : System.Windows.Media.Brushes.Transparent,
                BorderThickness = net.IsConnected ? new Thickness(1.2, 0, 0, 0) : new Thickness(0)
            };

            card.MouseEnter += (_, _) => card.Background = _cardHoverBrush;
            card.MouseLeave += (_, _) => card.Background = _cardBgBrush;

            var row = new StackPanel();
            var top = new DockPanel();

            var sigIcon = CreateWifiSignalIcon(net.SignalPercent, net.IsSecured, net.IsConnected);
            DockPanel.SetDock(sigIcon, Dock.Left);
            top.Children.Add(sigIcon);

            var sigText = new TextBlock
            {
                Text = $"{net.SignalPercent}%",
                FontSize = 10.5,
                Foreground = _secondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(sigText, Dock.Right);
            top.Children.Add(sigText);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = net.Ssid,
                FontSize = 12.5,
                FontWeight = net.IsConnected ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = _primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (net.IsConnected)
            {
                info.Children.Add(new TextBlock
                {
                    Text = net.IsSecured ? "Connected, secured" : "Connected, open",
                    FontSize = 10.5,
                    Foreground = AccentService.PrimaryBrush,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                if (activeDetails is not null && (!string.IsNullOrEmpty(activeDetails.IpAddress) || activeDetails.LinkSpeedMbps > 0))
                {
                    string meta = !string.IsNullOrEmpty(activeDetails.IpAddress) && activeDetails.LinkSpeedMbps > 0
                        ? $"IP: {activeDetails.IpAddress} • {activeDetails.LinkSpeedMbps} Mbps"
                        : !string.IsNullOrEmpty(activeDetails.IpAddress)
                            ? $"IP: {activeDetails.IpAddress}"
                            : $"{activeDetails.LinkSpeedMbps} Mbps";
                    info.Children.Add(new TextBlock
                    {
                        Text = meta,
                        FontSize = 10,
                        Foreground = _secondaryBrush,
                        Margin = new Thickness(0, 1, 0, 0)
                    });
                }
            }
            top.Children.Add(info);
            row.Children.Add(top);

            // Action button (Disconnect if connected, Connect if saved/clicked)
            var actionBtn = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = new TextBlock
                {
                    Text = net.IsConnected ? "Disconnect" : "Connect",
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Foreground = _primaryBrush
                }
            };
            actionBtn.MouseLeftButtonUp += async (_, args) =>
            {
                args.Handled = true;
                if (net.IsConnected)
                {
                    await Task.Run(NetworkStatusService.DisconnectWifi);
                }
                else
                {
                    bool ok = await Task.Run(() => NetworkStatusService.ConnectWifi(net.Ssid));
                    if (!ok)
                    {
                        NetworkStatusService.OpenSettingsUri("ms-settings:network-wifi");
                        CloseSafely();
                        return;
                    }
                }
                await Task.Delay(350);
                await ShowWifiSubmenuAsync();
                await RefreshMainStatusAsync();
            };

            if (net.IsConnected)
            {
                row.Children.Add(actionBtn);
            }
            else
            {
                card.Cursor = System.Windows.Input.Cursors.Hand;
                card.MouseLeftButtonUp += async (_, _) =>
                {
                    bool ok = await Task.Run(() => NetworkStatusService.ConnectWifi(net.Ssid));
                    if (!ok)
                    {
                        NetworkStatusService.OpenSettingsUri("ms-settings:network-wifi");
                        CloseSafely();
                        return;
                    }
                    await Task.Delay(350);
                    await ShowWifiSubmenuAsync();
                    await RefreshMainStatusAsync();
                };
            }

            card.Child = row;
            SubItemsPanel.Children.Add(card);
        }
    }

    private async Task ShowBluetoothSubmenuAsync()
    {
        _currentSubPage = SubPage.Bluetooth;
        MainView.Visibility = Visibility.Collapsed;
        SubView.Visibility = Visibility.Visible;
        SubHeaderText.Text = "Bluetooth";
        MoreSettingsText.Text = "More Bluetooth settings";
        UpdateRadioSwitchVisual(_btRadioOn);

        SubItemsPanel.Children.Clear();
        if (!_btRadioOn)
        {
            SubItemsPanel.Children.Add(new TextBlock
            {
                Text = "Bluetooth is turned off.",
                FontSize = 11.5,
                Foreground = _secondaryBrush,
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        SubItemsPanel.Children.Add(new TextBlock
        {
            Text = "Loading paired devices...",
            FontSize = 11.5,
            Foreground = _secondaryBrush,
            Margin = new Thickness(4, 6, 4, 6)
        });

        var devices = await NetworkStatusService.GetPairedBluetoothDevicesAsync();
        if (_isClosing || _currentSubPage != SubPage.Bluetooth) return;

        SubItemsPanel.Children.Clear();
        if (devices.Count == 0)
        {
            SubItemsPanel.Children.Add(new TextBlock
            {
                Text = "No paired Bluetooth devices found.",
                FontSize = 11.5,
                Foreground = _secondaryBrush,
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        foreach (var dev in devices)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Background = _cardBgBrush,
                BorderBrush = dev.IsConnected ? AccentService.PrimaryBrush : System.Windows.Media.Brushes.Transparent,
                BorderThickness = dev.IsConnected ? new Thickness(1.2, 0, 0, 0) : new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            card.MouseEnter += (_, _) => card.Background = _cardHoverBrush;
            card.MouseLeave += (_, _) => card.Background = _cardBgBrush;
            card.MouseLeftButtonUp += (_, _) =>
            {
                NetworkStatusService.OpenSettingsUri("ms-settings:bluetooth");
                CloseSafely();
            };

            var dp = new DockPanel();
            var rightStack = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (dev.BatteryPercent.HasValue)
            {
                rightStack.Children.Add(new TextBlock
                {
                    Text = $"{dev.BatteryPercent.Value}%",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _secondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                });
            }
            rightStack.Children.Add(new TextBlock
            {
                Text = dev.IsConnected ? "Connected" : "Paired",
                FontSize = 10.5,
                FontWeight = dev.IsConnected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = dev.IsConnected ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)) : _secondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(rightStack, Dock.Right);
            dp.Children.Add(rightStack);

            dp.Children.Add(new TextBlock
            {
                Text = dev.Name,
                FontSize = 12.5,
                FontWeight = dev.IsConnected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = _primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            card.Child = dp;
            SubItemsPanel.Children.Add(card);
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 316;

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

    private async void WifiExpand_Click(object sender, MouseButtonEventArgs e)
        => await ShowWifiSubmenuAsync();

    private async void BluetoothExpand_Click(object sender, MouseButtonEventArgs e)
        => await ShowBluetoothSubmenuAsync();

    private void QuickPanel_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenQuickSettings();
    }

    private void Airplane_Click(object sender, MouseButtonEventArgs e)
    {
        NetworkStatusService.OpenSettingsUri("ms-settings:network-airplanemode");
        CloseSafely();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (BackToControlCenterRequested is not null)
        {
            CloseSafely();
            BackToControlCenterRequested.Invoke();
            return;
        }
        _currentSubPage = SubPage.None;
        SubView.Visibility = Visibility.Collapsed;
        MainView.Visibility = Visibility.Visible;
        _ = RefreshMainStatusAsync();
    }

    private async void RefreshSub_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSubPage == SubPage.Wifi)
            await ShowWifiSubmenuAsync();
        else if (_currentSubPage == SubPage.Bluetooth)
            await ShowBluetoothSubmenuAsync();
    }

    private void MoreSettings_Click(object sender, MouseButtonEventArgs e)
    {
        string uri = _currentSubPage == SubPage.Bluetooth ? "ms-settings:bluetooth" : "ms-settings:network-wifi";
        NetworkStatusService.OpenSettingsUri(uri);
        CloseSafely();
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
