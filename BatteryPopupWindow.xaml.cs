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

public partial class BatteryPopupWindow : Window
{
    private bool _isClosing;
    private bool _isInitializing = true;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private Brush _itemBgBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));

    public BatteryPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        RefreshBattery();
        LoadBrightness();
        _isInitializing = false;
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
        _itemBgBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x12, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

        TitleText.Foreground = _primaryBrush;
        PlansHeaderText.Foreground = _primaryBrush;
        BrightnessLabel.Foreground = _primaryBrush;
        StatusText.Foreground = _secondaryBrush;
        EnergySaverBtn.Foreground = _primaryBrush;
        var cardBg = new SolidColorBrush(isLight
            ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        PlansCard.Background = cardBg;
        BrightnessCard.Background = cardBg;
    }

    private void RefreshBattery()
    {
        var detail = PowerService.GetBatteryDetail();
        BatteryPctText.Text = $"{detail.Percent}%";
        BatteryPctText.Foreground = detail.IsCharging
            ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99))
            : detail.Percent <= 20
                ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71))
                : _primaryBrush;

        if (detail.IsCharging)
        {
            StatusText.Text = detail.Percent >= 100 ? "Fully Charged (Plugged in)" : "Charging (Plugged in)";
        }
        else if (detail.RemainingSeconds > 0)
        {
            var ts = TimeSpan.FromSeconds(detail.RemainingSeconds);
            StatusText.Text = ts.TotalHours >= 1
                ? $"On Battery • {(int)ts.TotalHours}h {ts.Minutes}m left"
                : $"On Battery • {ts.Minutes}m left";
        }
        else
        {
            StatusText.Text = "On Battery";
        }

        PlansPanel.Children.Clear();
        if (detail.Plans.Count == 0)
        {
            PlansPanel.Children.Add(new TextBlock
            {
                Text = "Default Windows Power Plan",
                FontSize = 11.5,
                Foreground = _secondaryBrush
            });
            return;
        }

        for (int i = 0; i < detail.Plans.Count; i++)
        {
            var plan = detail.Plans[i];
            var row = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, i == detail.Plans.Count - 1 ? 0 : 4),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = plan.IsActive ? AccentService.PrimaryBrush : _itemBgBrush
            };

            var dp = new DockPanel();
            var check = new TextBlock
            {
                Text = plan.IsActive ? "✓" : "",
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(check, Dock.Right);
            dp.Children.Add(check);
            dp.Children.Add(new TextBlock
            {
                Text = plan.Name,
                FontSize = 12,
                FontWeight = plan.IsActive ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = plan.IsActive ? System.Windows.Media.Brushes.White : _primaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            row.Child = dp;
            row.MouseLeftButtonUp += (_, _) =>
            {
                PowerService.SetPowerPlan(plan.Guid);
                RefreshBattery();
            };
            PlansPanel.Children.Add(row);
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 288;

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

    private void LoadBrightness()
    {
        var brightness = BrightnessService.GetBrightnessPercent();
        if (brightness.HasValue)
        {
            BrightnessCard.Visibility = Visibility.Visible;
            BrightnessSlider.Value = brightness.Value;
            BrightnessValueText.Text = $"{brightness.Value}%";
        }
        else
        {
            BrightnessCard.Visibility = Visibility.Collapsed;
        }
    }

    private void BrightnessSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 4 : -4;
        BrightnessSlider.Value = Math.Clamp(BrightnessSlider.Value + step, 0, 100);
        e.Handled = true;
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        int val = (int)Math.Round(BrightnessSlider.Value);
        BrightnessValueText.Text = $"{val}%";
        BrightnessService.SetBrightnessPercent(val);
    }

    private void EnergySaver_Click(object sender, RoutedEventArgs e)
    {
        NetworkStatusService.OpenSettingsUri("ms-settings:batterysaver");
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
