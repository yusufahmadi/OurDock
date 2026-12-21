using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Services;

namespace OurDock;

public partial class NotificationToastWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private readonly Action? _onClicked;
    private bool _isClosing;

    public NotificationToastWindow(AppNotificationEntry entry, DockConfig config, double topBarHeight, Action? onClicked = null)
    {
        InitializeComponent();
        _onClicked = onClicked;

        if (config.PopupsMatchSkin)
            DockSkinService.ApplyPopupSkin(this, config);

        AppNameText.Text = entry.AppName;
        TitleText.Text = entry.Title;
        if (string.IsNullOrWhiteSpace(entry.Body))
            BodyText.Visibility = Visibility.Collapsed;
        else
            BodyText.Text = entry.Body;

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4500) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            CloseWithFade();
        };

        Loaded += (_, _) =>
        {
            PositionTopRight(topBarHeight);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ToastSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            _autoCloseTimer.Start();
        };
    }

    private void PositionTopRight(double topBarHeight)
    {
        var screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var src = PresentationSource.FromVisual(this);
        double dpiX = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double sbRight = screen.Bounds.Right * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;

        Left = sbRight - ActualWidth - 12;
        Top = sbTop + Math.Max(34, topBarHeight) + 10;
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        => _autoCloseTimer.Stop();

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isClosing)
            _autoCloseTimer.Start();
    }

    private void Toast_Click(object sender, MouseButtonEventArgs e)
    {
        _onClicked?.Invoke();
        CloseWithFade();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseWithFade();
    }

    private void CloseWithFade()
    {
        if (_isClosing) return;
        _isClosing = true;
        _autoCloseTimer.Stop();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) => { try { Close(); } catch { } };
        BeginAnimation(OpacityProperty, fade);
    }
}
