using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class MediaPopupWindow : Window
{
    private readonly DispatcherTimer _refreshTimer;
    private bool _isClosing;
    private bool _isUpdatingVolume;
    private string _sourceAppId = string.Empty;

    public event Action? AudioStateChanged;

    public MediaPopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        ApplyTheme(theme);
        SyncVolumeUi();

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _refreshTimer.Tick += async (_, _) => await RefreshMediaAsync();
        Loaded += async (_, _) =>
        {
            await RefreshMediaAsync();
            _refreshTimer.Start();
        };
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

        var primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        var secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        TitleText.Foreground = primary;
        ArtistText.Foreground = secondary;
        VolumeValueText.Foreground = secondary;

        PrevBtn.Foreground = primary;
        NextBtn.Foreground = primary;
        OpenAppBtn.Foreground = secondary;

        VolumeBox.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x10, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
    }

    private async Task RefreshMediaAsync()
    {
        var media = await Task.Run(MediaSessionService.GetNowPlayingAsync);
        if (_isClosing) return;

        _sourceAppId = media.SourceAppId;
        OpenAppBtn.Visibility = string.IsNullOrWhiteSpace(_sourceAppId) ? Visibility.Collapsed : Visibility.Visible;

        if (!media.HasSession)
        {
            TitleText.Text = "Not Playing";
            ArtistText.Text = "No active media session";
            AlbumArtImage.Visibility = Visibility.Collapsed;
            FallbackMusicNote.Visibility = Visibility.Visible;
            PlayPausePath.Data = Geometry.Parse("M 2.5,1.5 L 9.5,5.5 L 2.5,9.5 Z");
            return;
        }

        TitleText.Text = string.IsNullOrWhiteSpace(media.Title) ? "Media Playing" : media.Title;
        ArtistText.Text = string.IsNullOrWhiteSpace(media.Artist) ? "Unknown Artist" : media.Artist;

        if (media.Thumbnail is not null)
        {
            AlbumArtImage.Source = media.Thumbnail;
            AlbumArtImage.Visibility = Visibility.Visible;
            FallbackMusicNote.Visibility = Visibility.Collapsed;
        }
        else
        {
            AlbumArtImage.Visibility = Visibility.Collapsed;
            FallbackMusicNote.Visibility = Visibility.Visible;
        }

        PlayPausePath.Data = Geometry.Parse(media.IsPlaying
            ? "M 2,1.5 L 4.2,1.5 L 4.2,9.5 L 2,9.5 Z M 6.8,1.5 L 9,1.5 L 9,9.5 L 6.8,9.5 Z"
            : "M 2.5,1.5 L 9.5,5.5 L 2.5,9.5 Z");
    }

    private void SyncVolumeUi()
    {
        _isUpdatingVolume = true;
        int vol = AudioService.GetVolumePercent();
        VolumeSlider.Value = vol;
        VolumeValueText.Text = AudioService.IsMuted() ? "Muted" : $"{vol}%";
        _isUpdatingVolume = false;
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 276;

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

    private async void Prev_Click(object sender, RoutedEventArgs e)
    {
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PREV_TRACK);
        await Task.Delay(180);
        await RefreshMediaAsync();
    }

    private async void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PLAY_PAUSE);
        await Task.Delay(180);
        await RefreshMediaAsync();
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        SystemStatusService.SendMediaKey(Win32.VK_MEDIA_NEXT_TRACK);
        await Task.Delay(180);
        await RefreshMediaAsync();
    }

    private void OpenApp_Click(object sender, RoutedEventArgs e)
    {
        MediaSessionService.FocusSessionApp(_sourceAppId);
        CloseSafely();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingVolume) return;
        int next = (int)Math.Round(VolumeSlider.Value);
        if (next > 0 && AudioService.IsMuted())
            AudioService.SetMuted(false);
        AudioService.SetVolumePercent(next);
        VolumeValueText.Text = $"{next}%";
        AudioStateChanged?.Invoke();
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
        _refreshTimer.Stop();
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        _refreshTimer.Stop();
        try { Close(); } catch (InvalidOperationException) { }
    }
}
