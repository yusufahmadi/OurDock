using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Services;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class NotificationPopupWindow : Window
{
    private readonly DockConfig _config;
    private readonly bool _isLight;
    private bool _isClosing;
    private List<AppNotificationEntry> _visibleItems = [];
    private Dictionary<uint, string> _shotPaths = [];
    private int _renderedLimit = 12;

    public event Action? NotificationsUpdated;

    public NotificationPopupWindow(TopBarTheme theme, DockConfig config)
    {
        InitializeComponent();
        _config = config;
        _isLight = theme == TopBarTheme.Light;
        ApplyTheme();
        UpdateDndVisual();

        Loaded += async (_, _) =>
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            PopupRoot.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.65, 1.0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
            await RefreshAsync();
        };
    }

    private void ApplyTheme()
    {
        PopupRoot.Background = new SolidColorBrush(_isLight
            ? Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA)
            : Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        PopupRoot.BorderBrush = new SolidColorBrush(_isLight
            ? Color.FromArgb(0x28, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        HeaderTitle.Foreground = new SolidColorBrush(_isLight
            ? Color.FromRgb(0x18, 0x1A, 0x20)
            : Color.FromRgb(0xF4, 0xF6, 0xFA));
        EmptyStateText.Foreground = new SolidColorBrush(_isLight
            ? Color.FromRgb(0x52, 0x5A, 0x6B)
            : Color.FromRgb(0x8C, 0x94, 0xA6));
    }

    private void UpdateDndVisual()
    {
        DndBtn.Background = _config.NotificationDoNotDisturb
            ? AccentService.PrimaryBrush
            : new SolidColorBrush(_isLight ? Color.FromArgb(0x18, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
        DndBtn.Content = _config.NotificationDoNotDisturb ? "DND: On" : "DND";
    }

    private async Task RefreshAsync()
    {
        var (allowed, items) = await NotificationCenterService.GetNotificationsAsync();
        if (_isClosing) return;

        NotificationsPanel.Children.Clear();
        if (!allowed)
        {
            EmptyStateText.Text = "Notification access is disabled in Windows Settings.\nClick Win+N to view Windows notifications.";
            EmptyStateText.TextAlignment = TextAlignment.Center;
            EmptyStateText.Visibility = Visibility.Visible;
            ClearAllBtn.Visibility = Visibility.Collapsed;
            return;
        }

        var mutedSet = new HashSet<string>(_config.MutedNotificationApps ?? [], StringComparer.OrdinalIgnoreCase);
        var visibleItems = items.Where(i => !mutedSet.Contains(i.AppName)).ToList();

        if (visibleItems.Count == 0)
        {
            EmptyStateText.Text = mutedSet.Count > 0
                ? $"No active notifications ({mutedSet.Count} muted app{(mutedSet.Count > 1 ? "s" : "")})"
                : "No notifications";
            EmptyStateText.Visibility = Visibility.Visible;
            ClearAllBtn.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStateText.Visibility = Visibility.Collapsed;
        ClearAllBtn.Visibility = Visibility.Visible;

        // Single directory scan off the UI thread
        var shotPaths = await Task.Run(() => NotificationCenterService.FindMatchingScreenshots(visibleItems));
        if (_isClosing) return;

        _visibleItems = visibleItems;
        _shotPaths = shotPaths;
        _renderedLimit = 12;
        RenderNotificationPage();
    }

    private void RenderNotificationPage()
    {
        NotificationsPanel.Children.Clear();

        var cardBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        var cardHoverBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x1E, 0x00, 0x00, 0x00) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        var primary = new SolidColorBrush(_isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        var secondary = new SolidColorBrush(_isLight ? Color.FromRgb(0x52, 0x5A, 0x6B) : Color.FromRgb(0x9A, 0xA2, 0xB2));
        var previewBtnBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
        cardBg.Freeze();
        cardHoverBg.Freeze();
        primary.Freeze();
        secondary.Freeze();
        previewBtnBg.Freeze();

        int countToRender = Math.Min(_visibleItems.Count, _renderedLimit);
        for (int i = 0; i < countToRender; i++)
        {
            var entry = _visibleItems[i];
            var card = new Border
            {
                Background = cardBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                ToolTip = $"Open {entry.AppName}"
            };
            card.MouseEnter += (_, _) => card.Background = cardHoverBg;
            card.MouseLeave += (_, _) => card.Background = cardBg;
            var capturedEntry = entry;
            card.MouseLeftButtonUp += (_, _) =>
            {
                CloseSafely();
                NotificationCenterService.OpenNotificationApp(capturedEntry);
            };

            var stack = new StackPanel();
            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };

            var dismissBtn = new Button
            {
                Content = "×",
                Width = 18,
                Height = 18,
                FontSize = 12,
                Background = Brushes.Transparent,
                Foreground = secondary,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Dismiss"
            };
            DockPanel.SetDock(dismissBtn, Dock.Right);
            uint capturedId = entry.Id;
            dismissBtn.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, ev) => ev.Handled = true), true);
            dismissBtn.Click += async (_, e) =>
            {
                e.Handled = true;
                NotificationCenterService.RemoveNotification(capturedId);
                await RefreshAsync();
                NotificationsUpdated?.Invoke();
            };
            topRow.Children.Add(dismissBtn);

            var muteBtn = new Button
            {
                Content = new TextBlock
                {
                    Text = "\uE7ED",
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                    FontSize = 10.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center
                },
                Width = 18,
                Height = 18,
                Background = Brushes.Transparent,
                Foreground = secondary,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 3, 0),
                ToolTip = $"Mute notifications from {entry.AppName}"
            };
            DockPanel.SetDock(muteBtn, Dock.Right);
            string capturedApp = entry.AppName;
            muteBtn.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, ev) => ev.Handled = true), true);
            muteBtn.Click += async (_, e) =>
            {
                e.Handled = true;
                _config.MutedNotificationApps ??= [];
                if (!_config.MutedNotificationApps.Any(a => string.Equals(a, capturedApp, StringComparison.OrdinalIgnoreCase)))
                    _config.MutedNotificationApps.Add(capturedApp);
                ConfigManager.Save(_config);
                await RefreshAsync();
                NotificationsUpdated?.Invoke();
            };
            topRow.Children.Add(muteBtn);

            var timeText = new TextBlock
            {
                Text = entry.RelativeTime,
                FontSize = 10,
                Foreground = secondary,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(timeText, Dock.Right);
            topRow.Children.Add(timeText);

            topRow.Children.Add(new TextBlock
            {
                Text = entry.AppName,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = AccentService.PrimaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            stack.Children.Add(topRow);
            stack.Children.Add(new TextBlock
            {
                Text = entry.Title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = primary,
                TextWrapping = TextWrapping.Wrap
            });

            if (!string.IsNullOrWhiteSpace(entry.Body))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = entry.Body,
                    FontSize = 11.2,
                    Foreground = secondary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            // Expandable screenshot preview for Snipping Tool (collapsed by default)
            if (_shotPaths.TryGetValue(entry.Id, out string? shotPath) && !string.IsNullOrWhiteSpace(shotPath))
            {
                    var previewBox = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        ClipToBounds = true,
                        Margin = new Thickness(0, 6, 0, 0),
                        MaxHeight = 148,
                        Visibility = Visibility.Collapsed
                    };
                    var previewImg = new System.Windows.Controls.Image
                    {
                        Stretch = Stretch.UniformToFill
                    };
                    RenderOptions.SetBitmapScalingMode(previewImg, BitmapScalingMode.HighQuality);
                    previewBox.Child = previewImg;

                    var toggleBtn = new Button
                    {
                        Content = "Preview ▼",
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                        Margin = new Thickness(0, 6, 0, 0),
                        Padding = new Thickness(8, 3, 8, 3),
                        FontSize = 10.5,
                        Foreground = primary,
                        Background = previewBtnBg,
                        BorderThickness = new Thickness(0),
                        Cursor = Cursors.Hand
                    };
                    toggleBtn.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, ev) => ev.Handled = true), true);
                    bool expanded = false;
                    toggleBtn.Click += (_, e) =>
                    {
                        e.Handled = true;
                        expanded = !expanded;
                        if (expanded)
                        {
                            if (previewImg.Source is null)
                                previewImg.Source = WallpaperService.LoadThumbnail(shotPath, 380);
                            previewBox.Visibility = Visibility.Visible;
                            toggleBtn.Content = "Preview ▲";
                        }
                        else
                        {
                            previewBox.Visibility = Visibility.Collapsed;
                            toggleBtn.Content = "Preview ▼";
                        }
                    };

                    stack.Children.Add(toggleBtn);
                    stack.Children.Add(previewBox);
            }

            card.Child = stack;
            NotificationsPanel.Children.Add(card);
        }

        if (_visibleItems.Count > countToRender)
        {
            int remaining = _visibleItems.Count - countToRender;
            var moreBtn = new Button
            {
                Content = $"Show {Math.Min(15, remaining)} more ({remaining} remaining)",
                Style = (Style)FindResource("SmallActionBtn"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 2),
                Padding = new Thickness(14, 5, 14, 5)
            };
            moreBtn.Click += (_, _) =>
            {
                _renderedLimit += 15;
                RenderNotificationPage();
            };
            NotificationsPanel.Children.Add(moreBtn);
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 346;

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

    private void DndBtn_Click(object sender, RoutedEventArgs e)
    {
        _config.NotificationDoNotDisturb = !_config.NotificationDoNotDisturb;
        ConfigManager.Save(_config);
        UpdateDndVisual();
        NotificationsUpdated?.Invoke();
    }

    private async void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        _visibleItems.Clear();
        NotificationsPanel.Children.Clear();
        EmptyStateText.Text = "No notifications";
        EmptyStateText.Visibility = Visibility.Visible;
        ClearAllBtn.Visibility = Visibility.Collapsed;

        await NotificationCenterService.ClearAllAsync();
        await RefreshAsync();
        NotificationsUpdated?.Invoke();
    }

    private void OpenWinN_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenNotificationsCenter();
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
        try { Close(); } catch (InvalidOperationException) { }
    }
}
