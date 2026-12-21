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
    private DateTime? _selectedDay;
    private bool _isClosing;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _mutedBrush = new SolidColorBrush(Color.FromRgb(0x6D, 0x74, 0x85));
    private Brush _hoverCellBrush = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
    private Brush _selectedCellBrush = new SolidColorBrush(Color.FromArgb(0x28, 0x0A, 0x84, 0xFF));

    public ClockPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        _displayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

        ApplyTheme(theme);
        UpdateLiveClock();
        RenderCalendar();
        Loaded += async (_, _) => await LoadNotificationsAsync();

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
        _hoverCellBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
        _selectedCellBrush = new SolidColorBrush(Color.FromArgb(0x2A, AccentService.PrimaryColor.R, AccentService.PrimaryColor.G, AccentService.PrimaryColor.B));
        var secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));
        var cardBg = new SolidColorBrush(isLight ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));

        ClockHeroCard.Background = cardBg;
        CalendarCard.Background = cardBg;
        NotificationsCard.Background = cardBg;
        NotificationsHeaderText.Foreground = _primaryBrush;
        NotificationsEmptyText.Foreground = secondary;
        NotificationsMoreText.Foreground = secondary;
        MiniDateTile.Background = new SolidColorBrush(isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x22, 0x26, 0x33));
        MiniDateTile.BorderBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x22, 0x00, 0x00, 0x00) : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

        BigTimeText.Foreground = _primaryBrush;
        MiniDayText.Foreground = _primaryBrush;
        MonthYearText.Foreground = _primaryBrush;
        FullDateText.Foreground = secondary;

        var btnBg = new SolidColorBrush(isLight ? Color.FromRgb(0xE3, 0xE7, 0xEF) : Color.FromRgb(0x26, 0x2A, 0x36));
        var btnBorder = new SolidColorBrush(isLight ? Color.FromRgb(0xCC, 0xD2, 0xDF) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        foreach (Button b in new[] { PrevMonthBtn, TodayBtn, NextMonthBtn, NotificationsBtn, AlarmsBtn, DateSettingsBtn })
        {
            b.Background = btnBg;
            b.BorderBrush = btnBorder;
            b.Foreground = _primaryBrush;
        }
    }

    private void UpdateLiveClock()
    {
        var now = DateTime.Now;
        BigTimeText.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        SecondsText.Text = now.ToString(":ss", CultureInfo.InvariantCulture);
        FullDateText.Text = now.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture);
        MiniMonthText.Text = now.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant();
        MiniDayText.Text = now.Day.ToString(CultureInfo.InvariantCulture);
    }

    private void RenderCalendar()
    {
        MonthYearText.Text = _displayedMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        DaysGrid.Children.Clear();

        var today = DateTime.Today;
        int firstDow = (int)_displayedMonth.DayOfWeek;
        var gridStart = _displayedMonth.AddDays(-firstDow);
        var sundayBrush = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));

        for (int i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            bool inMonth = day.Month == _displayedMonth.Month;
            bool isToday = day == today;
            bool isSelected = _selectedDay.HasValue && day == _selectedDay.Value && !isToday;
            bool isSunday = day.DayOfWeek == DayOfWeek.Sunday;

            var cell = new Border
            {
                Width = 30,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = isToday
                    ? AccentService.PrimaryBrush
                    : (isSelected ? _selectedCellBrush : System.Windows.Media.Brushes.Transparent),
                BorderBrush = isSelected ? AccentService.PrimaryBrush : System.Windows.Media.Brushes.Transparent,
                BorderThickness = isSelected ? new Thickness(1) : new Thickness(0)
            };

            if (!isToday)
            {
                cell.MouseEnter += (_, _) =>
                {
                    if (!isSelected) cell.Background = _hoverCellBrush;
                };
                cell.MouseLeave += (_, _) =>
                {
                    cell.Background = isSelected ? _selectedCellBrush : System.Windows.Media.Brushes.Transparent;
                };
            }

            cell.MouseLeftButtonUp += (_, _) =>
            {
                _selectedDay = day;
                if (day.Month != _displayedMonth.Month || day.Year != _displayedMonth.Year)
                    _displayedMonth = new DateTime(day.Year, day.Month, 1);
                RenderCalendar();
            };

            Brush fg = isToday
                ? System.Windows.Media.Brushes.White
                : (!inMonth
                    ? _mutedBrush
                    : (isSunday ? sundayBrush : _primaryBrush));

            cell.Child = new TextBlock
            {
                Text = day.Day.ToString(CultureInfo.InvariantCulture),
                FontSize = 11.5,
                FontWeight = (isToday || isSelected) ? FontWeights.Bold : FontWeights.Normal,
                Foreground = fg,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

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
        _selectedDay = null;
        _displayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        RenderCalendar();
    }

    private async Task LoadNotificationsAsync()
    {
        var (allowed, items) = await NotificationCenterService.GetNotificationsAsync();
        if (_isClosing) return;

        NotificationsListPanel.Children.Clear();

        if (!allowed)
        {
            ClearNotificationsBtn.Visibility = Visibility.Collapsed;
            NotificationsMoreText.Visibility = Visibility.Collapsed;
            NotificationsEmptyText.Text = "Notification access required — click Notifications below";
            NotificationsEmptyText.Visibility = Visibility.Visible;
            return;
        }

        if (items.Count == 0)
        {
            ClearNotificationsBtn.Visibility = Visibility.Collapsed;
            NotificationsMoreText.Visibility = Visibility.Collapsed;
            NotificationsEmptyText.Text = "No new notifications";
            NotificationsEmptyText.Visibility = Visibility.Visible;
            return;
        }

        ClearNotificationsBtn.Visibility = Visibility.Visible;
        NotificationsEmptyText.Visibility = Visibility.Collapsed;

        int maxShown = 4;
        foreach (var entry in items.Take(maxShown))
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = _hoverCellBrush,
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var capturedEntry = entry;
            card.MouseLeftButtonUp += (_, _) =>
            {
                CloseSafely();
                NotificationCenterService.OpenNotificationApp(capturedEntry);
            };

            var stack = new StackPanel();
            var topRow = new DockPanel();
            var timeText = new TextBlock
            {
                Text = entry.RelativeTime,
                FontSize = 10,
                Foreground = _mutedBrush
            };
            DockPanel.SetDock(timeText, Dock.Right);
            topRow.Children.Add(timeText);
            topRow.Children.Add(new TextBlock
            {
                Text = entry.AppName,
                FontSize = 10,
                Foreground = _mutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(topRow);

            stack.Children.Add(new TextBlock
            {
                Text = entry.Title,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            });

            if (!string.IsNullOrWhiteSpace(entry.Body))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = entry.Body,
                    FontSize = 10.5,
                    Foreground = _mutedBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 1, 0, 0)
                });
            }

            card.Child = stack;
            NotificationsListPanel.Children.Add(card);
        }

        if (items.Count > maxShown)
        {
            NotificationsMoreText.Text = $"+ {items.Count - maxShown} more";
            NotificationsMoreText.Visibility = Visibility.Visible;
        }
        else
        {
            NotificationsMoreText.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearNotifications_Click(object sender, MouseButtonEventArgs e)
    {
        NotificationCenterService.ClearAll();
        _ = LoadNotificationsAsync();
    }

    private void Notifications_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenNotificationsCenter();
    }

    private void Alarms_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-clock:");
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

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        _clockTimer.Stop();
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        _clockTimer.Stop();
        try { Close(); } catch (InvalidOperationException) { }
    }
}
