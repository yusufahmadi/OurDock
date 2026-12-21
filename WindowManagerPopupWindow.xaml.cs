using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class WindowManagerPopupWindow : Window
{
    private readonly DockConfig _config;
    private readonly bool _isLight;
    private readonly IntPtr _previousForegroundHwnd;
    private bool _isClosing;

    public WindowManagerPopupWindow(TopBarTheme theme, DockConfig config, IntPtr previousForegroundHwnd = default)
    {
        InitializeComponent();
        _config = config;
        _isLight = theme == TopBarTheme.Light;
        _previousForegroundHwnd = previousForegroundHwnd;

        if (config.PopupsMatchSkin)
            DockSkinService.ApplyPopupSkin(this, config);

        ApplyTheme();
        Loaded += (_, _) => RenderWindows();
    }

    private void ApplyTheme()
    {
        if (!_config.PopupsMatchSkin)
        {
            PopupRoot.Background = new SolidColorBrush(_isLight
                ? Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA)
                : Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
            PopupRoot.BorderBrush = new SolidColorBrush(_isLight
                ? Color.FromArgb(0x28, 0x00, 0x00, 0x00)
                : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        }

        HeaderTitle.Foreground = new SolidColorBrush(_isLight
            ? Color.FromRgb(0x18, 0x1A, 0x20)
            : Color.FromRgb(0xF4, 0xF6, 0xFA));
        EmptyStateText.Foreground = new SolidColorBrush(_isLight
            ? Color.FromRgb(0x52, 0x5A, 0x6B)
            : Color.FromRgb(0x8C, 0x94, 0xA6));
    }

    private void RenderWindows()
    {
        MonitorsPanel.Children.Clear();
        var windows = WindowTracker.GetRunningWindows();
        var screens = Screen.AllScreens;

        if (windows.Count == 0)
        {
            EmptyStateText.Visibility = Visibility.Visible;
            return;
        }
        EmptyStateText.Visibility = Visibility.Collapsed;

        var groupBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00) : Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));
        var rowBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x12, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        var rowHoverBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        var primary = new SolidColorBrush(_isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        var secondary = new SolidColorBrush(_isLight ? Color.FromRgb(0x52, 0x5A, 0x6B) : Color.FromRgb(0x9A, 0xA2, 0xB2));
        var pillBg = new SolidColorBrush(_isLight ? Color.FromArgb(0x1E, 0x00, 0x00, 0x00) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        groupBg.Freeze(); rowBg.Freeze(); rowHoverBg.Freeze(); primary.Freeze(); secondary.Freeze(); pillBg.Freeze();

        for (int sIdx = 0; sIdx < screens.Length; sIdx++)
        {
            var screen = screens[sIdx];
            var screenWins = windows.Where(w => WindowTracker.GetScreenIndex(w.Handle) == sIdx).ToList();

            var groupBox = new Border
            {
                Background = groupBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 6),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var stack = new StackPanel();
            string headerLabel = screen.Primary
                ? $"Display {sIdx + 1} (Primary) · {screenWins.Count}"
                : $"Display {sIdx + 1} · {screenWins.Count}";
            stack.Children.Add(new TextBlock
            {
                Text = headerLabel,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = secondary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            if (screenWins.Count == 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "No open windows on this display",
                    FontSize = 11,
                    Foreground = secondary,
                    Opacity = 0.7,
                    Margin = new Thickness(2, 0, 0, 4)
                });
            }
            else
            {
                foreach (var win in screenWins)
                {
                    var row = new Border
                    {
                        Background = rowBg,
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(8, 6, 8, 6),
                        Margin = new Thickness(0, 0, 0, 5),
                        Cursor = Cursors.Hand
                    };
                    row.MouseEnter += (_, _) => row.Background = rowHoverBg;
                    row.MouseLeave += (_, _) => row.Background = rowBg;
                    var capturedWin = win;
                    row.MouseLeftButtonUp += (_, _) =>
                    {
                        CloseSafely();
                        WindowTracker.FocusWindow(capturedWin.Handle);
                    };

                    var dock = new DockPanel();
                    var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(actions, Dock.Right);

                    if (screens.Length > 1)
                    {
                        for (int tIdx = 0; tIdx < screens.Length; tIdx++)
                        {
                            if (tIdx == sIdx) continue;
                            var targetScreen = screens[tIdx];
                            var moveBtn = new Button
                            {
                                Content = $"→ M{tIdx + 1}",
                                Background = pillBg,
                                Foreground = primary,
                                BorderThickness = new Thickness(0),
                                Padding = new Thickness(6, 2, 6, 2),
                                Margin = new Thickness(4, 0, 0, 0),
                                FontSize = 10.5,
                                FontWeight = FontWeights.SemiBold,
                                Cursor = Cursors.Hand,
                                ToolTip = $"Move to Display {tIdx + 1}"
                            };
                            moveBtn.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, ev) => ev.Handled = true), true);
                            moveBtn.Click += (_, e) =>
                            {
                                e.Handled = true;
                                CloseSafely();
                                WindowTracker.MoveWindowToScreen(capturedWin.Handle, targetScreen, focusAfterMove: true);
                            };
                            actions.Children.Add(moveBtn);
                        }
                    }

                    var closeBtn = new Button
                    {
                        Content = "×",
                        Width = 20,
                        Height = 20,
                        Background = Brushes.Transparent,
                        Foreground = secondary,
                        BorderThickness = new Thickness(0),
                        Margin = new Thickness(4, 0, 0, 0),
                        FontSize = 12,
                        Cursor = Cursors.Hand,
                        ToolTip = "Close window"
                    };
                    closeBtn.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, ev) => ev.Handled = true), true);
                    closeBtn.Click += (_, e) =>
                    {
                        e.Handled = true;
                        Win32.PostMessage(capturedWin.Handle, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                        RenderWindows();
                    };
                    actions.Children.Add(closeBtn);
                    dock.Children.Add(actions);

                    var info = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var iconSrc = !string.IsNullOrWhiteSpace(win.ExecutablePath)
                        ? IconHelper.GetIconForExecutable(win.ExecutablePath)
                        : null;
                    if (iconSrc is not null)
                    {
                        info.Children.Add(new System.Windows.Controls.Image
                        {
                            Source = iconSrc,
                            Width = 16,
                            Height = 16,
                            Margin = new Thickness(0, 0, 7, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }
                    info.Children.Add(new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(win.Title) ? win.ProcessName : win.Title,
                        FontSize = 11.5,
                        Foreground = primary,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 190,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = win.Title
                    });

                    dock.Children.Add(info);
                    row.Child = dock;
                    stack.Children.Add(row);
                }
            }

            groupBox.Child = stack;
            MonitorsPanel.Children.Add(groupBox);
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 390;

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

    public void ShowCenteredOnActiveScreen()
    {
        var screen = WallpaperService.GetScreenAtCursor();
        var source = PresentationSource.FromVisual(System.Windows.Application.Current.MainWindow);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 390;
        double h = DesiredSize.Height > 0 ? DesiredSize.Height : 320;

        Left = screen.Bounds.Left * dpiX + (screen.Bounds.Width * dpiX - w) / 2.0;
        Top = screen.Bounds.Top * dpiY + (screen.Bounds.Height * dpiY - h) / 2.0;
        Show();
        Activate();
    }

    private void MoveActiveNext_Click(object sender, RoutedEventArgs e)
    {
        IntPtr target = _previousForegroundHwnd;
        if (target == IntPtr.Zero)
            target = WindowTracker.GetRunningWindows().FirstOrDefault()?.Handle ?? IntPtr.Zero;

        if (target != IntPtr.Zero)
        {
            CloseSafely();
            WindowTracker.MoveWindowToNextScreen(target, direction: 1, focusAfterMove: true);
        }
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
