using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;

namespace OurDock;

public partial class TrayPopupWindow : Window
{
    private bool _isClosing;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private Brush _cardBgBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private Brush _cardHoverBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    private Brush _pillBgBrush = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

    public TrayPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        _ = LoadItemsAsync();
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
        _pillBgBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x16, 0x00, 0x00, 0x00) : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

        HeaderText.Foreground = _primaryBrush;
        SubCountText.Foreground = _secondaryBrush;
        EmptyText.Foreground = _secondaryBrush;
        RefreshBtn.Foreground = _primaryBrush;
        TraySettingsText.Foreground = _secondaryBrush;

        PeekTrayBtn.Background = _pillBgBrush;
        PeekTrayBtn.Foreground = _primaryBrush;
    }

    private async Task LoadItemsAsync()
    {
        SubCountText.Text = "Scanning...";
        ItemsGrid.Children.Clear();

        var items = await Task.Run(SystemTrayService.GetActiveTrayApps);
        if (_isClosing) return;

        SubCountText.Text = items.Count == 1 ? "1 app" : $"{items.Count} apps";

        if (items.Count == 0)
        {
            EmptyText.Visibility = Visibility.Visible;
            return;
        }

        EmptyText.Visibility = Visibility.Collapsed;
        foreach (var entry in items)
        {
            ItemsGrid.Children.Add(BuildTrayTile(entry));
        }
    }

    private Border BuildTrayTile(TrayIconEntry entry)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(4, 9, 4, 7),
            Margin = new Thickness(3),
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = string.IsNullOrEmpty(entry.ProcessName)
                ? entry.Name
                : $"{entry.Name}\n{entry.ProcessName}.exe\nClick to open • Right-click to manage"
        };

        var rootGrid = new Grid();

        var stack = new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        FrameworkElement iconEl;
        if (entry.Icon is not null)
        {
            var img = new Image
            {
                Source = entry.Icon,
                Width = 36,
                Height = 36,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            iconEl = img;
        }
        else
        {
            iconEl = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = _pillBgBrush,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = entry.Name.Length > 0 ? entry.Name[..1].ToUpperInvariant() : "•",
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _primaryBrush,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }
        stack.Children.Add(iconEl);

        stack.Children.Add(new TextBlock
        {
            Text = entry.Name,
            Foreground = _primaryBrush,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            MaxWidth = 68,
            Margin = new Thickness(0, 6, 0, 0)
        });

        rootGrid.Children.Add(stack);

        Border? endBadge = null;
        if (entry.ProcessId > 0)
        {
            endBadge = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0xEF, 0x44, 0x44)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -4, 0, 0),
                Visibility = Visibility.Collapsed,
                ToolTip = "End task",
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            endBadge.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                SystemTrayService.TryEndProcess(entry.ProcessId);
                await Task.Delay(300);
                await LoadItemsAsync();
            };
            rootGrid.Children.Add(endBadge);
        }

        card.Background = System.Windows.Media.Brushes.Transparent;
        card.MouseEnter += (_, _) =>
        {
            card.Background = _cardHoverBrush;
            if (endBadge is not null) endBadge.Visibility = Visibility.Visible;
        };
        card.MouseLeave += (_, _) =>
        {
            card.Background = System.Windows.Media.Brushes.Transparent;
            if (endBadge is not null) endBadge.Visibility = Visibility.Collapsed;
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            CloseSafely();
            if (entry.ProcessId == Environment.ProcessId ||
                string.Equals(entry.Name, "OurDock", StringComparison.OrdinalIgnoreCase))
            {
                (System.Windows.Application.Current.MainWindow as MainWindow)?.OpenSettings();
                return;
            }
            if (!SystemTrayService.TryOpenApp(entry))
                TaskbarService.ToggleTrayPeek();
        };

        var ctx = new ContextMenu();
        var openItem = new MenuItem
        {
            Header = (entry.ProcessId == Environment.ProcessId ||
                      string.Equals(entry.Name, "OurDock", StringComparison.OrdinalIgnoreCase))
                ? "Open OurDock Settings"
                : $"Open {entry.Name}"
        };
        openItem.Click += (_, _) =>
        {
            CloseSafely();
            if (entry.ProcessId == Environment.ProcessId ||
                string.Equals(entry.Name, "OurDock", StringComparison.OrdinalIgnoreCase))
            {
                (System.Windows.Application.Current.MainWindow as MainWindow)?.OpenSettings();
                return;
            }
            if (!SystemTrayService.TryOpenApp(entry))
                TaskbarService.ToggleTrayPeek();
        };
        ctx.Items.Add(openItem);

        if (entry.ProcessId > 0)
        {
            var endItem = new MenuItem { Header = $"End task ({entry.ProcessName}.exe)" };
            endItem.Click += async (_, _) =>
            {
                SystemTrayService.TryEndProcess(entry.ProcessId);
                await Task.Delay(300);
                await LoadItemsAsync();
            };
            ctx.Items.Add(endItem);
        }
        card.ContextMenu = ctx;

        card.Child = rootGrid;
        return card;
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
        Activate();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
        => await LoadItemsAsync();

    private void PeekTray_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        TaskbarService.ToggleTrayPeek();
    }

    private void TraySettings_Click(object sender, MouseButtonEventArgs e)
    {
        NetworkStatusService.OpenSettingsUri("ms-settings:taskbar");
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
