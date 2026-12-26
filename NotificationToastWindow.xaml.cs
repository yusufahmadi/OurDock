using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;

namespace OurDock;

public partial class NotificationToastWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private readonly DispatcherTimer? _alarmFallbackBeepTimer;
    private readonly DispatcherTimer? _alarmTopmostTimer;
    private readonly Action? _onClicked;
    private readonly AppNotificationEntry _entry;
    private readonly uint _notificationId;
    private SoundPlayer? _alarmPlayer;
    private bool _isClosing;

    public bool IsAlarm { get; }

    public NotificationToastWindow(AppNotificationEntry entry, DockConfig config, double topBarHeight, Action? onClicked = null)
    {
        InitializeComponent();
        _entry = entry;
        _onClicked = onClicked;
        _notificationId = entry.Id;
        IsAlarm = entry.IsAlarm;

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

        if (IsAlarm)
        {
            AlarmHeaderText.Visibility = Visibility.Visible;
            AlarmActionsPanel.Visibility = Visibility.Visible;
            _alarmFallbackBeepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            _alarmFallbackBeepTimer.Tick += (_, _) =>
            {
                try { SystemSounds.Exclamation.Play(); } catch { }
            };
            _alarmTopmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _alarmTopmostTimer.Tick += (_, _) => EnsureOnTop();
        }

        NotificationCenterService.NotificationRemoved += OnExternalNotificationRemoved;
        Closed += (_, _) =>
        {
            NotificationCenterService.NotificationRemoved -= OnExternalNotificationRemoved;
            StopAlarmAudioAndTimers();
        };

        Loaded += (_, _) =>
        {
            PositionTopRight(topBarHeight);
            EnsureOnTop();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ToastSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));

            if (IsAlarm)
            {
                StartAlarmSound();
                _alarmTopmostTimer?.Start();
            }
            else
            {
                _autoCloseTimer.Start();
            }
        };
    }

    private void EnsureOnTop()
    {
        if (_isClosing) return;
        try
        {
            Topmost = true;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                const uint SWP_NOSIZE = 0x0001;
                const uint SWP_NOMOVE = 0x0002;
                Win32.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
            }
        }
        catch { }
    }

    private void StartAlarmSound()
    {
        try
        {
            string wavPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Media",
                "Alarm01.wav");
            if (File.Exists(wavPath))
            {
                _alarmPlayer = new SoundPlayer(wavPath);
                _alarmPlayer.PlayLooping();
                return;
            }
        }
        catch
        {
            // Fallback to system sound timer
        }

        try { SystemSounds.Exclamation.Play(); } catch { }
        _alarmFallbackBeepTimer?.Start();
    }

    private void StopAlarmAudioAndTimers()
    {
        _autoCloseTimer.Stop();
        _alarmTopmostTimer?.Stop();
        _alarmFallbackBeepTimer?.Stop();
        try
        {
            _alarmPlayer?.Stop();
            _alarmPlayer?.Dispose();
        }
        catch { }
        _alarmPlayer = null;
    }

    private void OnExternalNotificationRemoved(uint id)
    {
        if (id != _notificationId || _isClosing) return;
        Dispatcher.BeginInvoke(CloseWithFade);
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
        if (!_isClosing && !IsAlarm)
            _autoCloseTimer.Start();
    }

    private void Toast_Click(object sender, MouseButtonEventArgs e)
    {
        if (AlarmActionsPanel.Visibility == Visibility.Visible && AlarmActionsPanel.IsMouseOver)
            return;

        if (IsAlarm)
            NotificationCenterService.RemoveNotification(_notificationId);
        _onClicked?.Invoke();
        CloseWithFade();
    }

    private void SnoozeAlarm_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        int minutes = 10;
        if (SnoozeMinutesCombo.SelectedItem is System.Windows.Controls.ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out int parsed))
        {
            minutes = parsed;
        }

        NotificationCenterService.RemoveNotification(_notificationId);
        NotificationCenterService.ScheduleAlarmSnooze(_entry, minutes);
        CloseWithFade();
    }

    private void DismissAlarm_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        NotificationCenterService.RemoveNotification(_notificationId);
        CloseWithFade();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (IsAlarm)
            NotificationCenterService.RemoveNotification(_notificationId);
        CloseWithFade();
    }

    private void CloseWithFade()
    {
        if (_isClosing) return;
        _isClosing = true;
        StopAlarmAudioAndTimers();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) => { try { Close(); } catch { } };
        BeginAnimation(OpacityProperty, fade);
    }
}
