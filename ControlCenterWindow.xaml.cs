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
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class ControlCenterWindow : Window
{
    private bool _isInitializing = true;
    private bool _isClosing;
    private bool _isMuted;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));
    private Brush _btnBgBrush = new SolidColorBrush(Color.FromRgb(0x30, 0x35, 0x45));

    public event Action? AudioStateChanged;
    public event Action? BackToControlCenterRequested;

    public void EnableBackButton()
    {
        BackBtn.Visibility = Visibility.Visible;
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        BackToControlCenterRequested?.Invoke();
    }

    public void SyncVolumeFromExternal(int vol, bool muted)
    {
        bool prev = _isInitializing;
        _isInitializing = true;
        _isMuted = muted;
        VolumeSlider.Value = Math.Clamp(vol, 0, 100);
        VolumeValueText.Text = muted ? "Muted" : $"{vol}%";
        MuteBtn.Content = muted ? "🔇" : "🔊";
        _isInitializing = prev;
    }

    public ControlCenterWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        LoadState();
        _isInitializing = false;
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

        var cardBg = new SolidColorBrush(isLight ? Color.FromRgb(0xE8, 0xEC, 0xF4) : Color.FromRgb(0x23, 0x27, 0x33));
        Brush primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        Brush secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        VolumeCard.Background = cardBg;
        DevicesCard.Background = cardBg;
        MixerCard.Background = cardBg;

        _primaryBrush = primary;
        _secondaryBrush = secondary;
        _btnBgBrush = new SolidColorBrush(isLight ? Color.FromRgb(0xD5, 0xDC, 0xE8) : Color.FromRgb(0x30, 0x35, 0x45));

        foreach (TextBlock t in new[] { TitleText, VolumeLabel, OutputDeviceLabel, InputDeviceLabel, MixerHeaderLabel })
            t.Foreground = primary;

        SoundSettingsBtn.Foreground = primary;
        BackBtn.Foreground = primary;
        MuteBtn.Background = _btnBgBrush;
        MuteBtn.BorderBrush = System.Windows.Media.Brushes.Transparent;
        MuteBtn.Foreground = primary;
    }

    private void LoadState()
    {
        int vol = AudioService.GetVolumePercent();
        _isMuted = AudioService.IsMuted();
        VolumeSlider.Value = vol;
        VolumeValueText.Text = _isMuted ? "Muted" : $"{vol}%";
        MuteBtn.Content = (_isMuted || vol == 0) ? "🔇" : "🔊";

        LoadAudioDevices();
        LoadAppMixer();
    }

    private void LoadAudioDevices()
    {
        var outputs = AudioService.GetAudioEndpoints(isInput: false);
        OutputDeviceCombo.ItemsSource = outputs;
        int outIdx = outputs.FindIndex(d => d.IsDefault);
        if (outIdx >= 0) OutputDeviceCombo.SelectedIndex = outIdx;
        else if (outputs.Count > 0) OutputDeviceCombo.SelectedIndex = 0;

        var inputs = AudioService.GetAudioEndpoints(isInput: true);
        InputDeviceCombo.ItemsSource = inputs;
        int inIdx = inputs.FindIndex(d => d.IsDefault);
        if (inIdx >= 0) InputDeviceCombo.SelectedIndex = inIdx;
        else if (inputs.Count > 0) InputDeviceCombo.SelectedIndex = 0;
    }

    private void LoadAppMixer()
    {
        MixerRowsPanel.Children.Clear();
        var sessions = AudioService.GetAppAudioSessions();
        if (sessions.Count == 0)
        {
            MixerCard.Visibility = Visibility.Collapsed;
            return;
        }

        MixerCard.Visibility = Visibility.Visible;
        foreach (var session in sessions)
        {
            bool appMuted = session.IsMuted;
            int appVol = session.VolumePercent;

            var rowStack = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            var pctText = new TextBlock
            {
                Text = appMuted ? "Muted" : $"{appVol}%",
                FontSize = 11,
                Foreground = _secondaryBrush,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(pctText, Dock.Right);
            header.Children.Add(pctText);

            var titleStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            if (session.Icon is not null)
            {
                titleStack.Children.Add(new Image
                {
                    Source = session.Icon,
                    Width = 14,
                    Height = 14,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            titleStack.Children.Add(new TextBlock
            {
                Text = session.AppName,
                FontSize = 11.5,
                Foreground = _primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 175,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(titleStack);
            rowStack.Children.Add(header);

            var controls = new DockPanel();
            var appMuteBtn = new Button
            {
                Content = (appMuted || appVol == 0) ? "🔇" : "🔊",
                Width = 24,
                Height = 22,
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 8, 0),
                Background = _btnBgBrush,
                BorderBrush = System.Windows.Media.Brushes.Transparent,
                Foreground = _primaryBrush,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            DockPanel.SetDock(appMuteBtn, Dock.Left);
            controls.Children.Add(appMuteBtn);

            var appSlider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = appVol,
                VerticalAlignment = VerticalAlignment.Center
            };
            controls.Children.Add(appSlider);

            appMuteBtn.Click += (_, _) =>
            {
                appMuted = !appMuted;
                AudioService.SetAppSessionMuted(session.ProcessIds, appMuted);
                int cur = (int)Math.Round(appSlider.Value);
                pctText.Text = appMuted ? "Muted" : $"{cur}%";
                appMuteBtn.Content = (appMuted || cur == 0) ? "🔇" : "🔊";
            };

            appSlider.ValueChanged += (_, _) =>
            {
                int v = (int)Math.Round(appSlider.Value);
                if (appMuted && v > 0)
                {
                    appMuted = false;
                    AudioService.SetAppSessionMuted(session.ProcessIds, false);
                }
                AudioService.SetAppSessionVolume(session.ProcessIds, v);
                pctText.Text = appMuted ? "Muted" : $"{v}%";
                appMuteBtn.Content = (appMuted || v == 0) ? "🔇" : "🔊";
            };

            rowStack.Children.Add(controls);
            MixerRowsPanel.Children.Add(rowStack);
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

    private void VolumeSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 4 : -4;
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + step, 0, 100);
        e.Handled = true;
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        int val = (int)Math.Round(VolumeSlider.Value);
        if (_isMuted && val > 0)
        {
            _isMuted = false;
            AudioService.SetMuted(false);
        }
        AudioService.SetVolumePercent(val);
        VolumeValueText.Text = _isMuted ? "Muted" : $"{val}%";
        MuteBtn.Content = (_isMuted || val == 0) ? "🔇" : "🔊";
        AudioStateChanged?.Invoke();
    }

    private void MuteBtn_Click(object sender, RoutedEventArgs e)
    {
        _isMuted = !_isMuted;
        AudioService.SetMuted(_isMuted);
        int val = (int)Math.Round(VolumeSlider.Value);
        VolumeValueText.Text = _isMuted ? "Muted" : $"{val}%";
        MuteBtn.Content = (_isMuted || val == 0) ? "🔇" : "🔊";
        AudioStateChanged?.Invoke();
    }

    private void OutputDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (OutputDeviceCombo.SelectedItem is AudioEndpointInfo ep &&
            AudioService.SetDefaultAudioEndpoint(ep.Id))
        {
            _isInitializing = true;
            int vol = AudioService.GetVolumePercent();
            _isMuted = AudioService.IsMuted();
            VolumeSlider.Value = vol;
            VolumeValueText.Text = _isMuted ? "Muted" : $"{vol}%";
            MuteBtn.Content = (_isMuted || vol == 0) ? "🔇" : "🔊";
            _isInitializing = false;
            AudioStateChanged?.Invoke();
        }
    }

    private void InputDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (InputDeviceCombo.SelectedItem is AudioEndpointInfo ep)
        {
            AudioService.SetDefaultAudioEndpoint(ep.Id);
        }
    }

    private void SoundSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:sound");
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
