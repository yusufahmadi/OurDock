using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OurDock.Native;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class DockMenuWindow : Window
{
    private bool _isClosing;

    public DockMenuWindow()
    {
        InitializeComponent();
    }

    public void AddItem(string text, Action onClick, bool isDestructive = false)
    {
        var label = new TextBlock
        {
            Text = text,
            Foreground = isDestructive
                ? new SolidColorBrush(Color.FromRgb(0xFF, 0x7B, 0x7B))
                : new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF5)),
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(11, 7, 11, 7),
            Margin = new Thickness(0, 1, 0, 1),
            Cursor = Cursors.Hand,
            Child = label
        };

        row.MouseEnter += (_, _) =>
            row.Background = new SolidColorBrush(Color.FromArgb(0x2D, 0xFF, 0xFF, 0xFF));
        row.MouseLeave += (_, _) =>
            row.Background = System.Windows.Media.Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) =>
        {
            CloseSafely();
            onClick();
        };

        ItemsPanel.Children.Add(row);
    }

    public void AddSeparator()
    {
        ItemsPanel.Children.Add(new Border
        {
            Height = 1,
            Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(6, 4, 6, 4)
        });
    }

    public void ShowAtCursor()
    {
        // Show invisibly first so SizeToContent computes exact ActualWidth/ActualHeight
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        if (Win32.GetCursorPos(out var pt))
        {
            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

            double cursorX = pt.X * dpiX;
            double cursorY = pt.Y * dpiY;

            double w = ActualWidth;
            double h = ActualHeight;

            var workArea = SystemParameters.WorkArea;
            double left = cursorX;
            double top = cursorY - h - 8;

            if (top < workArea.Top + 6)
                top = cursorY + 8;
            if (top + h > workArea.Bottom - 6)
                top = workArea.Bottom - h - 6;
            if (left + w > workArea.Right - 6)
                left = workArea.Right - w - 6;
            if (left < workArea.Left + 6)
                left = workArea.Left + 6;

            Left = left;
            Top = top;
        }

        Opacity = 1;
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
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
