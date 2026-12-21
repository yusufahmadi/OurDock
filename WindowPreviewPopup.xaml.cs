using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace OurDock;

public partial class WindowPreviewPopup : Window
{
    private readonly List<IntPtr> _thumbnails = [];
    private readonly List<(Border Slot, IntPtr TargetHwnd)> _slots = [];
    private IntPtr _hwnd;

    public event Action<IntPtr>? WindowSelected;
    public event Action<IntPtr>? WindowClosed;

    public WindowPreviewPopup()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, exStyle | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
    }

    public void ShowPreviews(
        IReadOnlyList<RunningWindowInfo> windows,
        FrameworkElement anchorElement,
        DockPosition dockPosition)
    {
        UnregisterAllThumbnails();
        CardsPanel.Children.Clear();
        _slots.Clear();

        if (windows.Count == 0)
        {
            HidePreview();
            return;
        }

        // Limit preview cards to 5 so it doesn't overflow the screen
        foreach (var win in windows.Take(5))
        {
            var card = BuildPreviewCard(win);
            CardsPanel.Children.Add(card);
        }

        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        PositionNearAnchor(anchorElement, dockPosition);
        Opacity = 1;

        RegisterAllThumbnails();
    }

    public void HidePreview()
    {
        UnregisterAllThumbnails();
        if (IsVisible)
            Hide();
    }

    private Border BuildPreviewCard(RunningWindowInfo win)
    {
        var titleBlock = new TextBlock
        {
            Text = win.Title,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF5)),
            FontSize = 11.5,
            FontWeight = win.IsForeground ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 165
        };

        var closeBtn = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = "✕",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0xB6, 0xC4)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        closeBtn.MouseEnter += (_, _) => closeBtn.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0xE0, 0x48, 0x48));
        closeBtn.MouseLeave += (_, _) => closeBtn.Background = System.Windows.Media.Brushes.Transparent;
        closeBtn.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Win32.PostMessage(win.Handle, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            WindowClosed?.Invoke(win.Handle);
            HidePreview();
        };

        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 0, 2, 6) };
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        header.Children.Add(titleBlock);

        var thumbSlot = new Border
        {
            Width = 196,
            Height = 112,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
        };
        _slots.Add((thumbSlot, win.Handle));

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(thumbSlot);

        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            int curScreenIdx = WindowTracker.GetScreenIndex(win.Handle);
            var moveRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, 0, 0)
            };

            for (int i = 0; i < screens.Length; i++)
            {
                int idx = i;
                var targetScreen = screens[i];
                bool isCurrent = i == curScreenIdx;
                var mBtn = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = isCurrent ? $"Currently on Display {i + 1}" : $"Move to Display {i + 1}",
                    Background = isCurrent
                        ? AccentService.PrimaryBrush
                        : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                    Child = new TextBlock
                    {
                        Text = $"M{i + 1}",
                        FontSize = 10,
                        FontWeight = isCurrent ? FontWeights.Bold : FontWeights.SemiBold,
                        Foreground = System.Windows.Media.Brushes.White
                    }
                };
                if (!isCurrent)
                {
                    mBtn.MouseEnter += (_, _) => mBtn.Background = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));
                    mBtn.MouseLeave += (_, _) => mBtn.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
                }
                mBtn.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    WindowTracker.MoveWindowToScreen(win.Handle, targetScreen, focusAfterMove: true);
                    HidePreview();
                };
                moveRow.Children.Add(mBtn);
            }

            stack.Children.Add(moveRow);
        }

        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(7),
            Margin = new Thickness(3, 0, 3, 0),
            Background = win.IsForeground
                ? new SolidColorBrush(OurDock.Services.AccentService.GlowWithAlpha(0x28))
                : new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            BorderBrush = win.IsForeground
                ? new SolidColorBrush(OurDock.Services.AccentService.GlowWithAlpha(0x70))
                : System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = stack
        };

        card.MouseEnter += (_, _) =>
        {
            card.Background = new SolidColorBrush(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF));
        };
        card.MouseLeave += (_, _) =>
        {
            card.Background = win.IsForeground
                ? new SolidColorBrush(OurDock.Services.AccentService.GlowWithAlpha(0x28))
                : new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            WindowSelected?.Invoke(win.Handle);
            HidePreview();
        };

        return card;
    }

    private void PositionNearAnchor(FrameworkElement anchor, DockPosition position)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var screenPt = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight / 2.0));
        double anchorCenterX = screenPt.X * dpiX;
        double anchorCenterY = screenPt.Y * dpiY;

        var anchorTopLeft = anchor.PointToScreen(new System.Windows.Point(0, 0));
        double anchorLeft = anchorTopLeft.X * dpiX;
        double anchorTop = anchorTopLeft.Y * dpiY;
        double anchorRight = anchorLeft + anchor.ActualWidth;
        double anchorBottom = anchorTop + anchor.ActualHeight;

        double w = ActualWidth;
        double h = ActualHeight;
        double left, top;

        switch (position)
        {
            case DockPosition.Top:
                left = anchorCenterX - w / 2.0;
                top = anchorBottom + 14;
                break;
            case DockPosition.Left:
                left = anchorRight + 14;
                top = anchorCenterY - h / 2.0;
                break;
            case DockPosition.Right:
                left = anchorLeft - w - 14;
                top = anchorCenterY - h / 2.0;
                break;
            case DockPosition.Bottom:
            default:
                left = anchorCenterX - w / 2.0;
                top = anchorTop - h - 14;
                break;
        }

        var screen = System.Windows.Forms.Screen.FromPoint(
            new System.Drawing.Point((int)Math.Round(screenPt.X), (int)Math.Round(screenPt.Y)));
        var rawWa = screen.WorkingArea;
        var wa = new Rect(
            rawWa.Left * dpiX,
            rawWa.Top * dpiY,
            rawWa.Width * dpiX,
            rawWa.Height * dpiY);
        if (left + w > wa.Right - 8) left = wa.Right - w - 8;
        if (left < wa.Left + 8) left = wa.Left + 8;
        if (top + h > wa.Bottom - 8) top = wa.Bottom - h - 8;
        if (top < wa.Top + 8) top = wa.Top + 8;

        Left = left;
        Top = top;
    }

    private void RegisterAllThumbnails()
    {
        if (_hwnd == IntPtr.Zero)
            _hwnd = new WindowInteropHelper(this).Handle;

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null) return;
        var toDevice = source.CompositionTarget.TransformToDevice;

        foreach (var (slot, targetHwnd) in _slots)
        {
            if (targetHwnd == IntPtr.Zero) continue;
            if (Win32.DwmRegisterThumbnail(_hwnd, targetHwnd, out var thumb) != 0) continue;

            _thumbnails.Add(thumb);

            var topLeft = slot.TransformToAncestor(this).Transform(new System.Windows.Point(0, 0));
            var bottomRight = slot.TransformToAncestor(this).Transform(new System.Windows.Point(slot.ActualWidth, slot.ActualHeight));

            var devTopLeft = toDevice.Transform(topLeft);
            var devBottomRight = toDevice.Transform(bottomRight);

            int slotLeft = (int)Math.Round(devTopLeft.X);
            int slotTop = (int)Math.Round(devTopLeft.Y);
            int slotWidth = Math.Max(1, (int)Math.Round(devBottomRight.X - devTopLeft.X));
            int slotHeight = Math.Max(1, (int)Math.Round(devBottomRight.Y - devTopLeft.Y));

            // Preserve window aspect ratio inside the slot
            int destLeft = slotLeft;
            int destTop = slotTop;
            int destRight = slotLeft + slotWidth;
            int destBottom = slotTop + slotHeight;

            if (Win32.DwmQueryThumbnailSourceSize(thumb, out var srcSize) == 0 && srcSize.cx > 0 && srcSize.cy > 0)
            {
                double scale = Math.Min((double)slotWidth / srcSize.cx, (double)slotHeight / srcSize.cy);
                int fittedW = Math.Max(1, (int)Math.Round(srcSize.cx * scale));
                int fittedH = Math.Max(1, (int)Math.Round(srcSize.cy * scale));
                destLeft = slotLeft + (slotWidth - fittedW) / 2;
                destTop = slotTop + (slotHeight - fittedH) / 2;
                destRight = destLeft + fittedW;
                destBottom = destTop + fittedH;
            }

            var props = new Win32.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = Win32.DWM_TNP_RECTDESTINATION | Win32.DWM_TNP_OPACITY | Win32.DWM_TNP_VISIBLE | Win32.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = new Win32.RECT { Left = destLeft, Top = destTop, Right = destRight, Bottom = destBottom },
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = false
            };

            Win32.DwmUpdateThumbnailProperties(thumb, ref props);
        }
    }

    private void UnregisterAllThumbnails()
    {
        foreach (var thumb in _thumbnails)
        {
            Win32.DwmUnregisterThumbnail(thumb);
        }
        _thumbnails.Clear();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        UnregisterAllThumbnails();
    }
}
