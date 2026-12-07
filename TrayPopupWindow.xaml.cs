using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class TrayPopupWindow : Window
{
    private bool _isClosing;

    public TrayPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        LoadItems();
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

        Brush primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        Brush secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        HeaderText.Foreground = primary;
        EmptyText.Foreground = secondary;

        PeekTrayBtn.Background = new SolidColorBrush(isLight ? Color.FromRgb(0xE3, 0xE7, 0xEF) : Color.FromRgb(0x26, 0x2A, 0x36));
        PeekTrayBtn.BorderBrush = new SolidColorBrush(isLight ? Color.FromRgb(0xCC, 0xD2, 0xDF) : Color.FromRgb(0x3A, 0x40, 0x50));
        PeekTrayBtn.Foreground = primary;
    }

    private void LoadItems()
    {
        ItemsStack.Children.Clear();
        var items = SystemTrayService.GetTrayItemsViaUia();

        if (items.Count == 0)
        {
            EmptyText.Visibility = Visibility.Visible;
            return;
        }

        EmptyText.Visibility = Visibility.Collapsed;
        foreach (var entry in items)
        {
            var label = new TextBlock
            {
                Text = entry.Name,
                Foreground = HeaderText.Foreground,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 1, 0, 1),
                Background = System.Windows.Media.Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = label
            };

            row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
            row.MouseLeave += (_, _) => row.Background = System.Windows.Media.Brushes.Transparent;
            row.MouseLeftButtonUp += (_, _) =>
            {
                CloseSafely();
                if (!SystemTrayService.TryInvoke(entry))
                {
                    TaskbarService.ToggleTrayPeek();
                }
            };

            ItemsStack.Children.Add(row);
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

    private void PeekTray_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        TaskbarService.ToggleTrayPeek();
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
        Close();
    }
}
