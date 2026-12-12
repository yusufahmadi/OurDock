using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Color = System.Windows.Media.Color;

namespace OurDock;

public partial class VolumeOsdWindow : Window
{
    private readonly DispatcherTimer _hideTimer;
    private bool _exStyleApplied;
    private bool _isFadingOut;

    public VolumeOsdWindow()
    {
        InitializeComponent();

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
        _hideTimer.Tick += (_, _) => FadeOut();

        SourceInitialized += (_, _) => ApplyClickThroughExStyle();
    }

    private void ApplyClickThroughExStyle()
    {
        if (_exStyleApplied) return;
        _exStyleApplied = true;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int exStyle = Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE);
        exStyle |= Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT;
        Win32.SetWindowLong(hwnd, Win32.GWL_EXSTYLE, exStyle);
    }

    public void ShowVolume(int volumePercent, bool isMuted, FrameworkElement anchor, Screen screen, double topBarHeight, TopBarTheme theme)
    {
        int vol = Math.Clamp(volumePercent, 0, 100);
        bool silent = isMuted || vol <= 0;

        ApplyTheme(theme);

        OsdMuteSlash.Visibility = silent ? Visibility.Visible : Visibility.Collapsed;
        OsdWave1.Visibility = (!silent && vol > 0) ? Visibility.Visible : Visibility.Collapsed;
        OsdWave2.Visibility = (!silent && vol >= 45) ? Visibility.Visible : Visibility.Collapsed;

        PercentText.Text = silent ? "0%" : $"{vol}%";
        FillBar.Background = silent
            ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71))
            : AccentService.PrimaryBrush;

        double trackWidth = TrackBorder.ActualWidth > 0 ? TrackBorder.ActualWidth : 92.0;
        double targetFill = trackWidth * (silent ? 0 : vol) / 100.0;
        FillBar.BeginAnimation(WidthProperty, new DoubleAnimation(targetFill, TimeSpan.FromMilliseconds(90))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });

        PositionBelowAnchor(anchor, screen, topBarHeight);

        if (!IsVisible)
            Show();

        if (_isFadingOut || Opacity < 0.99)
        {
            _isFadingOut = false;
            BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void FadeOut()
    {
        _hideTimer.Stop();
        if (!IsVisible || _isFadingOut) return;
        _isFadingOut = true;

        var anim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        anim.Completed += (_, _) =>
        {
            if (_isFadingOut)
            {
                _isFadingOut = false;
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, anim);
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        RootBorder.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0xEC, 0xF5, 0xF7, 0xFB)
            : Color.FromArgb(0xE8, 0x16, 0x1B, 0x24));
        RootBorder.BorderBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(0x28, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        TrackBorder.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x22, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

        var fg = new SolidColorBrush(isLight
            ? Color.FromRgb(0x18, 0x1D, 0x26)
            : Color.FromRgb(0xE8, 0xEC, 0xF4));
        SpeakerBody.Fill = fg;
        OsdWave1.Stroke = fg;
        OsdWave2.Stroke = fg;
        PercentText.Foreground = fg;
    }

    private void PositionBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        try
        {
            var source = PresentationSource.FromVisual(anchor);
            double scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            var ptPx = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight));
            double centerDipX = ptPx.X / scaleX;
            double topDipY = (screen.Bounds.Top / scaleY) + topBarHeight + 4;

            double minLeft = (screen.WorkingArea.Left / scaleX) + 6;
            double maxLeft = (screen.WorkingArea.Right / scaleX) - Width - 6;

            Left = Math.Clamp(centerDipX - (Width / 2.0), minLeft, Math.Max(minLeft, maxLeft));
            Top = topDipY;
        }
        catch
        {
            // Fallback silently if anchor isn't connected
        }
    }
}
