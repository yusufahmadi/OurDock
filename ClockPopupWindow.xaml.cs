using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class ClockPopupWindow : Window
{
    private readonly DispatcherTimer _clockTimer;
    private DateTime _displayedMonth;
    private bool _isClosing;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _mutedBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0x74, 0x85));

    public ClockPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        _displayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

        ApplyTheme(theme);
        UpdateLiveClock();
        RenderCalendar();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateLiveClock();
        _clockTimer.Start();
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
        _mutedBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x98, 0xA0, 0xB0) : Color.FromRgb(0x5E, 0x65, 0x76));
        var secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        BigTimeText.Foreground = _primaryBrush;
        MonthYearText.Foreground = _primaryBrush;
        FullDateText.Foreground = secondary;

        var btnBg = new SolidColorBrush(isLight ? Color.FromRgb(0xE3, 0xE7, 0xEF) : Color.FromRgb(0x26, 0x2A, 0x36));
        var btnBorder = new SolidColorBrush(isLight ? Color.FromRgb(0xCC, 0xD2, 0xDF) : Color.FromRgb(0x3A, 0x40, 0x50));
        foreach (Button b in new[] { PrevMonthBtn, TodayBtn, NextMonthBtn, NotificationsBtn, DateSettingsBtn })
        {
            b.Background = btnBg;
            b.BorderBrush = btnBorder;
            b.Foreground = _primaryBrush;
        }
    }

    private void UpdateLiveClock()
    {
        var now = DateTime.Now;
        BigTimeText.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        FullDateText.Text = now.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
    }

    private void RenderCalendar()
    {
        MonthYearText.Text = _displayedMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        DaysGrid.Children.Clear();

        var today = DateTime.Today;
        int firstDow = (int)_displayedMonth.DayOfWeek;
        var gridStart = _displayedMonth.AddDays(-firstDow);

        for (int i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            bool inMonth = day.Month == _displayedMonth.Month;
            bool isToday = day == today;

            var cell = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(1),
                Background = isToday
                    ? new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF))
                    : System.Windows.Media.Brushes.Transparent
            };

            var txt = new TextBlock
            {
                Text = day.Day.ToString(),
                FontSize = 11.5,
                FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isToday
                    ? System.Windows.Media.Brushes.White
                    : (inMonth ? _primaryBrush : _mutedBrush),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            cell.Child = txt;
            DaysGrid.Children.Add(cell);
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var anchorPt = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight));
        double anchorCenterX = anchorPt.X * dpiX;

        double sbLeft = screen.Bounds.Left * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;
        double sbRight = screen.Bounds.Right * dpiX;

        double left = anchorCenterX - (ActualWidth / 2.0);
        if (left + ActualWidth > sbRight - 8) left = sbRight - ActualWidth - 8;
        if (left < sbLeft + 8) left = sbLeft + 8;

        Left = left;
        Top = sbTop + topBarHeight + 6;
        Opacity = 1;

        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
    }

    private void PrevMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = _displayedMonth.AddMonths(-1);
        RenderCalendar();
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = _displayedMonth.AddMonths(1);
        RenderCalendar();
    }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        RenderCalendar();
    }

    private void Notifications_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenNotificationsCenter();
    }

    private void DateSettings_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:dateandtime");
    }

    private void Window_Deactivated(object? sender, EventArgs e) => CloseSafely();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            CloseSafely();
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        _clockTimer.Stop();
        Close();
    }
}
