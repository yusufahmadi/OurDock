using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class TimerPopupWindow : Window
{
    private bool _isClosing;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));

    public TimerPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        UpdateUi();
        FocusTimerService.StateChanged += OnTimerStateChanged;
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
        var cardBg = new SolidColorBrush(isLight ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        var btnBg = new SolidColorBrush(isLight ? Color.FromArgb(0x16, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));

        HeaderText.Foreground = _primaryBrush;
        CountdownText.Foreground = _primaryBrush;
        StatusBadgeText.Foreground = _secondaryBrush;
        DisplayCard.Background = cardBg;

        foreach (Button b in new[] { MinusBtn, PlusBtn, Preset25Btn, Preset15Btn, Preset5Btn, Preset1Btn, ResetBtn })
        {
            b.Background = btnBg;
            b.Foreground = _primaryBrush;
            b.BorderThickness = new Thickness(0);
        }
    }

    private void OnTimerStateChanged()
    {
        if (!_isClosing)
            Dispatcher.BeginInvoke(UpdateUi);
    }

    private void UpdateUi()
    {
        CountdownText.Text = FocusTimerService.FormattedRemaining;
        ModeLabelText.Text = FocusTimerService.Label.ToUpperInvariant();
        StartPauseBtn.Content = FocusTimerService.IsRunning ? "Pause" : "Start";

        if (FocusTimerService.IsRunning)
        {
            StatusBadgeText.Text = "Running";
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        }
        else if (FocusTimerService.Remaining == TimeSpan.Zero)
        {
            StatusBadgeText.Text = "Done!";
            StatusBadgeText.Foreground = AccentService.PrimaryBrush;
        }
        else if (FocusTimerService.Remaining < FocusTimerService.Duration)
        {
            StatusBadgeText.Text = "Paused";
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        }
        else
        {
            StatusBadgeText.Text = "Ready";
            StatusBadgeText.Foreground = _secondaryBrush;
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

    private void Minus1_Click(object sender, RoutedEventArgs e) => FocusTimerService.AdjustMinutes(-1);
    private void Plus1_Click(object sender, RoutedEventArgs e) => FocusTimerService.AdjustMinutes(1);
    private void Preset25_Click(object sender, RoutedEventArgs e) => FocusTimerService.SetPreset(25, "Focus");
    private void Preset15_Click(object sender, RoutedEventArgs e) => FocusTimerService.SetPreset(15, "Focus");
    private void Preset5_Click(object sender, RoutedEventArgs e) => FocusTimerService.SetPreset(5, "Break");
    private void Preset1_Click(object sender, RoutedEventArgs e) => FocusTimerService.SetPreset(1, "Quick");
    private void StartPause_Click(object sender, RoutedEventArgs e) => FocusTimerService.ToggleStartPause();
    private void Reset_Click(object sender, RoutedEventArgs e) => FocusTimerService.Reset();

    private void Window_Deactivated(object? sender, EventArgs e) => CloseSafely();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
            CloseSafely();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        FocusTimerService.StateChanged -= OnTimerStateChanged;
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        FocusTimerService.StateChanged -= OnTimerStateChanged;
        try { Close(); } catch (InvalidOperationException) { }
    }
}
