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
    private DockMenuWindow? _activeSubmenu;
    private DockMenuWindow? _parentMenu;
    private Border? _activeSubmenuRow;

    public DockMenuWindow()
    {
        InitializeComponent();
    }

    public void AddSubmenu(string text, Action<DockMenuWindow> populate)
    {
        var normalBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF5));
        var label = new TextBlock
        {
            Text = text,
            Foreground = normalBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(10, 4.5, 12, 4.5),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            Child = label
        };

        void OpenSubmenu()
        {
            if (_isClosing) return;
            if (_activeSubmenu is not null && _activeSubmenuRow == row)
                return;

            CloseSubmenu();
            var sub = new DockMenuWindow
            {
                ShowActivated = false,
                _parentMenu = this
            };
            populate(sub);
            _activeSubmenu = sub;
            _activeSubmenuRow = row;
            sub.ShowBesideRow(row, this);
        }

        row.MouseEnter += (_, _) =>
        {
            row.Background = OurDock.Services.AccentService.PrimaryBrush;
            label.Foreground = System.Windows.Media.Brushes.White;
            OpenSubmenu();
        };
        row.MouseLeave += (_, _) =>
        {
            if (_activeSubmenu is { IsMouseOver: true })
                return;
            row.Background = System.Windows.Media.Brushes.Transparent;
            label.Foreground = normalBrush;
        };
        row.MouseLeftButtonUp += (_, ev) =>
        {
            ev.Handled = true;
            OpenSubmenu();
        };

        ItemsPanel.Children.Add(row);
    }

    private void CloseSubmenu()
    {
        if (_activeSubmenu is not null)
        {
            var sub = _activeSubmenu;
            _activeSubmenu = null;
            _activeSubmenuRow = null;
            sub.CloseSafely();
        }
    }

    private void ShowBesideRow(FrameworkElement row, DockMenuWindow parent)
    {
        BottomCaret.Visibility = Visibility.Collapsed;
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var source = PresentationSource.FromVisual(parent);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var rowScreenPt = row.PointToScreen(new System.Windows.Point(0, 0));
        double rowTop = rowScreenPt.Y * dpiY;
        double w = ActualWidth;
        double h = ActualHeight;

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)rowScreenPt.X, (int)rowScreenPt.Y));
        var rawWa = screen.WorkingArea;
        var workArea = new Rect(rawWa.Left * dpiX, rawWa.Top * dpiY, rawWa.Width * dpiX, rawWa.Height * dpiY);

        double left = parent.Left + parent.ActualWidth - 4;
        if (left + w > workArea.Right - 6)
            left = parent.Left - w + 4;
        left = Math.Clamp(left, workArea.Left + 6, Math.Max(workArea.Left + 6, workArea.Right - w - 6));

        double top = Math.Clamp(rowTop - 4, workArea.Top + 6, Math.Max(workArea.Top + 6, workArea.Bottom - h - 6));

        Left = left;
        Top = top;
        Opacity = 1;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int ex = Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLong(hwnd, Win32.GWL_EXSTYLE, ex | Win32.WS_EX_NOACTIVATE);
        }
    }

    public void AddItem(string text, Action onClick, bool isDestructive = false, bool? isChecked = null)
    {
        var normalBrush = isDestructive
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x7B, 0x7B))
            : new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF5));

        var prefix = isChecked switch
        {
            true => "✓  ",
            false => "     ",
            null => string.Empty
        };

        var label = new TextBlock
        {
            Text = prefix + text,
            Foreground = normalBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(10, 4.5, 12, 4.5),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            Child = label
        };

        row.MouseEnter += (_, _) =>
        {
            CloseSubmenu();
            row.Background = isDestructive
                ? new SolidColorBrush(Color.FromRgb(0xD9, 0x38, 0x38))
                : OurDock.Services.AccentService.PrimaryBrush;
            label.Foreground = System.Windows.Media.Brushes.White;
        };
        row.MouseLeave += (_, _) =>
        {
            row.Background = System.Windows.Media.Brushes.Transparent;
            label.Foreground = normalBrush;
        };
        row.MouseLeftButtonUp += (_, _) =>
        {
            CloseSafely();
            _parentMenu?.CloseSafely();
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
            Margin = new Thickness(6, 3, 6, 3)
        });
    }

    public void ShowAtCursor(bool showBottomCaret = true)
    {
        BottomCaret.Visibility = showBottomCaret ? Visibility.Visible : Visibility.Collapsed;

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

            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
            var rawWa = screen.WorkingArea;
            var workArea = new Rect(
                rawWa.Left * dpiX,
                rawWa.Top * dpiY,
                rawWa.Width * dpiX,
                rawWa.Height * dpiY);
            double left = cursorX - 28;
            double top = cursorY - h - 6;

            if (top < workArea.Top + 6)
            {
                top = cursorY + 8;
                BottomCaret.Visibility = Visibility.Collapsed;
            }
            if (top + h > workArea.Bottom - 6)
                top = workArea.Bottom - h - 6;
            if (left + w > workArea.Right - 6)
                left = workArea.Right - w - 6;
            if (left < workArea.Left + 6)
                left = workArea.Left + 6;

            if (BottomCaret.Visibility == Visibility.Visible)
            {
                double caretLeft = Math.Clamp(cursorX - left - 7, 14, Math.Max(14, w - 28));
                BottomCaret.Margin = new Thickness(caretLeft, -1, 0, 0);
            }

            Left = left;
            Top = top;
        }

        Opacity = 1;
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_activeSubmenu is { IsVisible: true } sub && (sub.IsMouseOver || sub.IsActive))
            return;
        CloseSafely();
    }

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
        CloseSubmenu();
        try { Close(); } catch (InvalidOperationException) { }
    }
}
