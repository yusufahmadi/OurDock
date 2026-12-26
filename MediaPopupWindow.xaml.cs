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
    private readonly DispatcherTimer _vizTimer;
    private readonly MusicWidgetStyle _style;
    private readonly MusicVisualizerMode _vizMode;
    private readonly List<ScaleTransform> _bgBarScales = [];
    private readonly List<ScaleTransform> _mirrorBarScales = [];
    private readonly List<(System.Windows.Shapes.Ellipse Dot, double X, double Y, double Vx, double Vy, double Phase)> _particles = [];
    private readonly List<double> _ecgSamples = [];
    private const int EcgPointCount = 48;
    private int _ecgTickStep;
    private double _ringPhase;
    private System.Windows.Media.Animation.Storyboard? _bgEqStoryboard;
    private Color _albumDominantColor = Color.FromRgb(0x0A, 0x84, 0xFF);
    private ImageSource? _lastDominantThumb;
    private float _smoothedPeak;
    private double _vizPhase;
    private bool _isBgEqRunning;
    private bool _isClosing;
    private bool _isUpdatingVolume;
    private bool _isLightTheme;
    private bool _showLyrics;
    private string _sourceAppId = string.Empty;
    private string _lastLyricsTrackKey = string.Empty;
    private LyricsResult? _currentLyrics;
    private int _activeLyricIndex = -1;
    private readonly List<System.Windows.Controls.TextBlock> _lyricLineBlocks = [];
    private CancellationTokenSource? _lyricsCts;
    private MediaNowPlaying? _lastMedia;

    public event Action? AudioStateChanged;
    public event Action<bool>? LyricsToggled;

    public MediaPopupWindow(
        TopBarTheme theme,
        MusicWidgetStyle style = MusicWidgetStyle.Compact,
        MusicVisualizerMode vizMode = MusicVisualizerMode.BeatSyncBars,
        bool showLyrics = false)
    {
        InitializeComponent();
        _style = style;
        _vizMode = vizMode;
        _showLyrics = showLyrics;
        _albumDominantColor = AccentService.PrimaryColor;
        InitBgEqualizerBars();
        ApplyStyle();
        ApplyTheme(theme);
        UpdateLyricsVisibilityUi();
        SyncVolumeUi();

        _vizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        _vizTimer.Tick += VizTimer_Tick;

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _refreshTimer.Tick += async (_, _) => await RefreshMediaAsync();
        Loaded += async (_, _) =>
        {
            await RefreshMediaAsync();
            _refreshTimer.Start();
        };
    }

    private void ApplyStyle()
    {
        bool isMac = _style == MusicWidgetStyle.NotchExpand;
        PopupRoot.Width = isMac ? 360 : 276;
        PopupRoot.CornerRadius = isMac ? new CornerRadius(0, 0, 14, 14) : new CornerRadius(12);
        AmbientGlowBorder.CornerRadius = PopupRoot.CornerRadius;
        PopupRoot.BorderThickness = isMac ? new Thickness(0) : new Thickness(1);
        PopupRoot.Padding = isMac ? new Thickness(32, 20, 32, 20) : new Thickness(14, 12, 14, 12);
        NotchWingPath.Visibility = isMac ? Visibility.Visible : Visibility.Collapsed;
        NotchWingBorder.Visibility = isMac ? Visibility.Visible : Visibility.Collapsed;

        CompactArtBorder.Width = isMac ? 58 : 44;
        CompactArtBorder.Height = isMac ? 58 : 44;
        CompactArtBorder.CornerRadius = isMac ? new CornerRadius(12) : new CornerRadius(9);
        CompactArtBorder.Margin = isMac ? new Thickness(0, 0, 14, 0) : new Thickness(0, 0, 10, 0);

        ProgressPanel.Visibility = isMac ? Visibility.Visible : Visibility.Collapsed;
        TitleText.FontSize = isMac ? 14 : 13;
        ArtistText.FontSize = isMac ? 11.5 : 11.5;
    }

    private void UpdateNotchWingGeometry(double? explicitWidth = null)
    {
        if (_style != MusicWidgetStyle.NotchExpand) return;
        double w = explicitWidth ?? PopupRoot.Width;
        double h = PopupRoot.ActualHeight > 40 ? PopupRoot.ActualHeight : 230;
        if (double.IsNaN(w) || w <= 40 || h <= 40) return;

        const double strip = 4.0;
        const double r = 11.0;
        const double inset = 0.5;
        double maxW = w - inset;
        double maxH = h - inset;

        var fillFig = new PathFigure
        {
            StartPoint = new System.Windows.Point(0, 0),
            IsClosed = true,
            IsFilled = true
        };
        fillFig.Segments.Add(new LineSegment(new System.Windows.Point(w, 0), true));
        fillFig.Segments.Add(new LineSegment(new System.Windows.Point(w, strip), true));
        fillFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(w - r, strip),
            new System.Windows.Point(w - r, strip + r), true));
        fillFig.Segments.Add(new LineSegment(new System.Windows.Point(w - r, maxH - r), true));
        fillFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(w - r, maxH),
            new System.Windows.Point(w - r * 2, maxH), true));
        fillFig.Segments.Add(new LineSegment(new System.Windows.Point(r * 2, maxH), true));
        fillFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(r, maxH),
            new System.Windows.Point(r, maxH - r), true));
        fillFig.Segments.Add(new LineSegment(new System.Windows.Point(r, strip + r), true));
        fillFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(r, strip),
            new System.Windows.Point(0, strip), true));

        var fillGeo = new PathGeometry();
        fillGeo.Figures.Add(fillFig);
        fillGeo.Freeze();
        NotchWingPath.Data = fillGeo;

        // Open stroke path (starts at left ear, traces bottom, ends at right ear — zero top corner lines)
        var strokeFig = new PathFigure
        {
            StartPoint = new System.Windows.Point(0, strip),
            IsClosed = false,
            IsFilled = false
        };
        strokeFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(inset + r, strip),
            new System.Windows.Point(inset + r, strip + r), true));
        strokeFig.Segments.Add(new LineSegment(new System.Windows.Point(inset + r, maxH - r), true));
        strokeFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(inset + r, maxH),
            new System.Windows.Point(inset + r * 2, maxH), true));
        strokeFig.Segments.Add(new LineSegment(new System.Windows.Point(maxW - r * 2, maxH), true));
        strokeFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(maxW - r, maxH),
            new System.Windows.Point(maxW - r, maxH - r), true));
        strokeFig.Segments.Add(new LineSegment(new System.Windows.Point(maxW - r, strip + r), true));
        strokeFig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(maxW - r, strip),
            new System.Windows.Point(w, strip), true));

        var strokeGeo = new PathGeometry();
        strokeGeo.Figures.Add(strokeFig);
        // Add subtle top horizontal hairline without vertical side-corner ticks
        var topLineFig = new PathFigure
        {
            StartPoint = new System.Windows.Point(0, inset),
            IsClosed = false,
            IsFilled = false
        };
        topLineFig.Segments.Add(new LineSegment(new System.Windows.Point(w, inset), true));
        strokeGeo.Figures.Add(topLineFig);
        strokeGeo.Freeze();
        NotchWingBorder.Data = strokeGeo;
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        _isLightTheme = isLight;
        bool isMac = _style == MusicWidgetStyle.NotchExpand;
        var bgBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA))
            : new SolidColorBrush(isMac ? Color.FromArgb(0xF2, 0x0A, 0x0C, 0x10) : Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        var borderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        if (isMac)
        {
            PopupRoot.Background = System.Windows.Media.Brushes.Transparent;
            PopupRoot.BorderBrush = System.Windows.Media.Brushes.Transparent;
            NotchWingPath.Fill = bgBrush;
            NotchWingBorder.Stroke = borderBrush;
        }
        else
        {
            PopupRoot.Background = bgBrush;
            PopupRoot.BorderBrush = borderBrush;
        }

        var primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        var secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        TitleText.Foreground = primary;
        ArtistText.Foreground = secondary;
        VolumeValueText.Foreground = secondary;
        ElapsedText.Foreground = secondary;
        DurationText.Foreground = secondary;
        ProgressTrack.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x22, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

        PrevBtn.Foreground = primary;
        NextBtn.Foreground = primary;
        OpenAppBtn.Foreground = secondary;
        LyricsBtn.Foreground = _showLyrics ? AccentService.PrimaryBrush : secondary;
        LyricsStatusText.Foreground = secondary;

        var boxBg = new SolidColorBrush(isLight
            ? Color.FromArgb(0x10, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        VolumeBox.Background = boxBg;
        LyricsBox.Background = boxBg;
    }

    private async Task RefreshMediaAsync()
    {
        var media = await Task.Run(MediaSessionService.GetNowPlayingAsync);
        if (_isClosing) return;

        _lastMedia = media;
        _sourceAppId = media.SourceAppId;
        OpenAppBtn.Visibility = string.IsNullOrWhiteSpace(_sourceAppId) ? Visibility.Collapsed : Visibility.Visible;

        if (!media.HasSession)
        {
            TitleText.Text = "Not Playing";
            ArtistText.Text = "No active media session";
            AlbumArtImage.Visibility = Visibility.Collapsed;
            FallbackMusicNote.Visibility = Visibility.Visible;
            ProgressFill.Width = 0;
            ElapsedText.Text = "0:00";
            DurationText.Text = "0:00";
            PlayPausePath.Data = Geometry.Parse("M 2.5,1.5 L 9.5,5.5 L 2.5,9.5 Z");
            SetBgEqualizerAnimating(false);
            if (_showLyrics)
            {
                _lastLyricsTrackKey = string.Empty;
                _currentLyrics = null;
                _lyricLineBlocks.Clear();
                LyricsLinesPanel.Children.Clear();
                LyricsStatusText.Text = "No active media";
            }
            return;
        }

        TitleText.Text = string.IsNullOrWhiteSpace(media.Title) ? "Media Playing" : media.Title;
        ArtistText.Text = string.IsNullOrWhiteSpace(media.Artist) ? "Unknown Artist" : media.Artist;

        if (media.Thumbnail is not null)
        {
            AlbumArtImage.Source = media.Thumbnail;
            AlbumArtImage.Visibility = Visibility.Visible;
            FallbackMusicNote.Visibility = Visibility.Collapsed;
            if (_vizMode == MusicVisualizerMode.AlbumArtGlow && !ReferenceEquals(_lastDominantThumb, media.Thumbnail))
            {
                _lastDominantThumb = media.Thumbnail;
                _albumDominantColor = ExtractDominantColor(media.Thumbnail) ?? AccentService.PrimaryColor;
                UpdateVisualizerColor(_albumDominantColor);
            }
        }
        else
        {
            AlbumArtImage.Visibility = Visibility.Collapsed;
            FallbackMusicNote.Visibility = Visibility.Visible;
            _lastDominantThumb = null;
            _albumDominantColor = AccentService.PrimaryColor;
            UpdateVisualizerColor(_albumDominantColor);
        }

        if (_style == MusicWidgetStyle.NotchExpand)
        {
            double trackW = ProgressTrack.ActualWidth > 0 ? ProgressTrack.ActualWidth : 306;
            double ratio = media.Duration.TotalSeconds > 0
                ? Math.Clamp(media.Position.TotalSeconds / media.Duration.TotalSeconds, 0, 1)
                : 0;
            ProgressFill.Width = trackW * ratio;
            ElapsedText.Text = FormatTime(media.Position);
            DurationText.Text = FormatTime(media.Duration);
        }

        PlayPausePath.Data = Geometry.Parse(media.IsPlaying
            ? "M 2,1.5 L 4.2,1.5 L 4.2,9.5 L 2,9.5 Z M 6.8,1.5 L 9,1.5 L 9,9.5 L 6.8,9.5 Z"
            : "M 2.5,1.5 L 9.5,5.5 L 2.5,9.5 Z");
        SetBgEqualizerAnimating(media.IsPlaying);

        if (_showLyrics)
        {
            string trackKey = $"{media.Artist}|{media.Title}";
            if (!string.Equals(trackKey, _lastLyricsTrackKey, StringComparison.Ordinal))
                _ = LoadLyricsForTrackAsync(media);
            else
                UpdateActiveLyricLine(media.Position);
        }
    }

    private void InitBgEqualizerBars()
    {
        BgEqBars.Children.Clear();
        _bgBarScales.Clear();
        _bgEqStoryboard = new System.Windows.Media.Animation.Storyboard
        {
            RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
        };
        System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(_bgEqStoryboard, 30);

        double[] phases = [320, 480, 390, 610, 420, 540, 350, 570, 440, 370, 520, 460, 340, 590];
        double[] mins = [0.12, 0.18, 0.10, 0.22, 0.14, 0.20, 0.12, 0.24, 0.15, 0.10, 0.20, 0.16, 0.12, 0.18];
        double[] maxs = [0.55, 0.85, 0.65, 1.00, 0.72, 0.90, 0.60, 0.95, 0.78, 0.58, 0.88, 0.70, 0.62, 0.82];

        for (int i = 0; i < phases.Length; i++)
        {
            var scale = new ScaleTransform(1.0, mins[i]);
            _bgBarScales.Add(scale);

            var bar = new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                Background = AccentService.PrimaryBrush,
                Margin = new Thickness(2.5, 0, 2.5, 0),
                RenderTransformOrigin = new System.Windows.Point(0.5, 1.0),
                RenderTransform = scale
            };
            BgEqBars.Children.Add(bar);

            var anim = new System.Windows.Media.Animation.DoubleAnimation(mins[i], maxs[i], TimeSpan.FromMilliseconds(phases[i]))
            {
                AutoReverse = true,
                EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }
            };
            System.Windows.Media.Animation.Storyboard.SetTarget(anim, bar);
            System.Windows.Media.Animation.Storyboard.SetTargetProperty(anim, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
            _bgEqStoryboard.Children.Add(anim);
        }

        UpdateVisualizerColor(_vizMode == MusicVisualizerMode.AlbumArtGlow ? _albumDominantColor : AccentService.PrimaryColor);
        InitMirrorBars();
        InitParticles();
    }

    private void InitMirrorBars()
    {
        MirrorWaveGrid.Children.Clear();
        _mirrorBarScales.Clear();
        for (int i = 0; i < 24; i++)
        {
            var scale = new ScaleTransform(1.0, 0.12);
            _mirrorBarScales.Add(scale);
            MirrorWaveGrid.Children.Add(new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(2),
                Background = AccentService.PrimaryBrush,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform = scale
            });
        }
    }

    private void InitParticles()
    {
        ParticlesCanvas.Children.Clear();
        _particles.Clear();
        var rng = new Random(42);
        for (int i = 0; i < 16; i++)
        {
            double size = 3 + rng.NextDouble() * 5;
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = size,
                Height = size,
                Fill = AccentService.PrimaryBrush,
                Opacity = 0.45
            };
            double x = rng.NextDouble() * 300;
            double y = rng.NextDouble() * 190;
            double vx = (rng.NextDouble() - 0.5) * 0.9;
            double vy = -(0.35 + rng.NextDouble() * 0.9);
            System.Windows.Controls.Canvas.SetLeft(dot, x);
            System.Windows.Controls.Canvas.SetTop(dot, y);
            ParticlesCanvas.Children.Add(dot);
            _particles.Add((dot, x, y, vx, vy, rng.NextDouble() * Math.PI * 2));
        }
    }

    private void UpdateVisualizerColor(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        foreach (System.Windows.Controls.Border bar in BgEqBars.Children)
            bar.Background = brush;
        AmbientGlowInner.Color = Color.FromArgb(0xEE, color.R, color.G, color.B);
        AmbientGlowMid.Color = Color.FromArgb(0x70, color.R, color.G, color.B);
        var ecgStroke = new SolidColorBrush(Color.FromArgb(0xF2, color.R, color.G, color.B));
        ecgStroke.Freeze();
        var ecgGlow = new SolidColorBrush(Color.FromArgb(0x78, color.R, color.G, color.B));
        ecgGlow.Freeze();
        EcgLine.Stroke = ecgStroke;
        EcgGlowLine.Stroke = ecgGlow;
        SiriWave1.Stroke = ecgStroke;
        SiriWave2.Stroke = new SolidColorBrush(Color.FromArgb(0x99, color.R, color.G, color.B));
        Ring1.Stroke = ecgStroke;
        Ring2.Stroke = ecgGlow;
        Ring3.Stroke = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B));
        Aurora1Color.Color = Color.FromArgb(0xCC, color.R, color.G, color.B);
        Aurora2Color.Color = Color.FromArgb(0xAA, _albumDominantColor.R, _albumDominantColor.G, _albumDominantColor.B);
        foreach (System.Windows.Controls.Border mb in MirrorWaveGrid.Children)
            mb.Background = brush;
        foreach (var pt in _particles)
            pt.Dot.Fill = brush;
    }

    private static Color? ExtractDominantColor(ImageSource source)
    {
        try
        {
            if (source is not System.Windows.Media.Imaging.BitmapSource bmp)
                return null;

            var scaled = new System.Windows.Media.Imaging.TransformedBitmap(
                bmp, new ScaleTransform(8.0 / Math.Max(1, bmp.PixelWidth), 8.0 / Math.Max(1, bmp.PixelHeight)));
            var formatted = new System.Windows.Media.Imaging.FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int stride = formatted.PixelWidth * 4;
            var pixels = new byte[stride * formatted.PixelHeight];
            formatted.CopyPixels(pixels, stride, 0);

            long rSum = 0, gSum = 0, bSum = 0, count = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
                if (a < 128) continue;
                int brightness = (r + g + b) / 3;
                if (brightness < 25 || brightness > 235) continue;
                rSum += r; gSum += g; bSum += b; count++;
            }

            if (count == 0) return null;
            return Color.FromRgb((byte)(rSum / count), (byte)(gSum / count), (byte)(bSum / count));
        }
        catch
        {
            return null;
        }
    }

    private void VizTimer_Tick(object? sender, EventArgs e)
    {
        float raw = AudioService.GetMasterPeakLevel();
        _smoothedPeak = raw > _smoothedPeak ? raw : (_smoothedPeak * 0.72f + raw * 0.28f);
        float p = Math.Clamp(_smoothedPeak * 1.8f, 0f, 1f);
        _vizPhase += 0.35;

        if (_vizMode == MusicVisualizerMode.BeatSyncBars)
        {
            for (int i = 0; i < _bgBarScales.Count; i++)
            {
                double wave = 0.45 + 0.55 * Math.Sin(_vizPhase + i * 0.78);
                _bgBarScales[i].ScaleY = Math.Clamp(0.12 + p * wave * 0.88, 0.12, 1.0);
            }
        }
        else if (_vizMode is MusicVisualizerMode.AmbientGlow or MusicVisualizerMode.AlbumArtGlow)
        {
            AmbientGlowBorder.Opacity = 0.30 + p * 0.68;
            AmbientGlowScale.ScaleX = 0.72 + p * 0.48;
            AmbientGlowScale.ScaleY = 0.65 + p * 0.70;

            if (_vizMode == MusicVisualizerMode.AlbumArtGlow)
            {
                for (int i = 0; i < _bgBarScales.Count; i++)
                {
                    double wave = 0.45 + 0.55 * Math.Sin(_vizPhase * 0.8 + i * 0.65);
                    _bgBarScales[i].ScaleY = Math.Clamp(0.10 + p * wave * 0.78, 0.10, 0.95);
                }
            }
        }
        else if (_vizMode == MusicVisualizerMode.HeartbeatEcg)
        {
            AmbientGlowBorder.Opacity = 0.42 + p * 0.58;
            AmbientGlowScale.ScaleX = 0.78 + p * 0.52;
            AmbientGlowScale.ScaleY = 0.75 + p * 0.75;

            if (_ecgSamples.Count == 0)
            {
                for (int i = 0; i < EcgPointCount; i++)
                    _ecgSamples.Add(0);
            }

            // Shape a crisp ECG QRS-like spike when a beat crosses threshold, else subtle flat baseline
            _ecgTickStep++;
            double sample = 0;
            if (p > 0.14)
            {
                int phase = _ecgTickStep % 5;
                sample = phase switch
                {
                    0 => -0.18 * p,   // Q dip
                    1 => 1.00 * p,    // R peak
                    2 => -0.45 * p,   // S dip
                    3 => 0.22 * p,    // T wave
                    _ => 0.0
                };
            }
            else
            {
                sample = Math.Sin(_vizPhase * 1.4) * 0.03;
            }

            _ecgSamples.RemoveAt(0);
            _ecgSamples.Add(sample);

            double w = EcgContainer.ActualWidth > 0 ? EcgContainer.ActualWidth : 260;
            double h = EcgContainer.ActualHeight > 0 ? EcgContainer.ActualHeight : 146;
            double midY = h * 0.56;
            double amp = h * 0.52;
            double stepX = w / Math.Max(1, EcgPointCount - 1);

            var pts = new PointCollection(EcgPointCount);
            for (int i = 0; i < _ecgSamples.Count; i++)
            {
                double x = i * stepX;
                double y = midY - (_ecgSamples[i] * amp);
                pts.Add(new System.Windows.Point(x, y));
            }
            EcgLine.Points = pts;
            EcgGlowLine.Points = pts;
        }
        else if (_vizMode == MusicVisualizerMode.SiriWave)
        {
            double w = SiriWaveContainer.ActualWidth > 0 ? SiriWaveContainer.ActualWidth : 300;
            double h = SiriWaveContainer.ActualHeight > 0 ? SiriWaveContainer.ActualHeight : 104;
            double midY = h * 0.52;
            const int count = 42;
            double stepX = w / (count - 1);

            var pts1 = new PointCollection(count);
            var pts2 = new PointCollection(count);
            var pts3 = new PointCollection(count);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / (count - 1);
                double env = Math.Sin(t * Math.PI); // taper smoothly at edges
                double x = i * stepX;
                pts1.Add(new System.Windows.Point(x, midY - Math.Sin(_vizPhase * 1.15 + t * 8.0) * env * h * (0.14 + p * 0.34)));
                pts2.Add(new System.Windows.Point(x, midY - Math.Sin(_vizPhase * 0.85 + t * 6.0 + 1.4) * env * h * (0.10 + p * 0.26)));
                pts3.Add(new System.Windows.Point(x, midY - Math.Sin(_vizPhase * 1.45 + t * 10.5 + 2.6) * env * h * (0.06 + p * 0.18)));
            }
            SiriWave1.Points = pts1;
            SiriWave2.Points = pts2;
            SiriWave3.Points = pts3;
        }
        else if (_vizMode == MusicVisualizerMode.MirrorWaveform)
        {
            for (int i = 0; i < _mirrorBarScales.Count; i++)
            {
                double t = (double)i / Math.Max(1, _mirrorBarScales.Count - 1);
                double env = 0.45 + 0.55 * Math.Sin(t * Math.PI);
                double wave = 0.35 + 0.65 * Math.Abs(Math.Sin(_vizPhase * 1.2 + i * 0.62));
                _mirrorBarScales[i].ScaleY = Math.Clamp(0.08 + p * env * wave * 0.92, 0.08, 1.0);
            }
        }
        else if (_vizMode == MusicVisualizerMode.PulsingRings)
        {
            AmbientGlowBorder.Opacity = 0.36 + p * 0.56;
            AmbientGlowScale.ScaleX = 0.80 + p * 0.45;
            AmbientGlowScale.ScaleY = 0.78 + p * 0.55;

            _ringPhase = (_ringPhase + 0.045 + p * 0.07) % 1.0;
            UpdateRing(Ring1, Ring1Scale, _ringPhase, p);
            UpdateRing(Ring2, Ring2Scale, (_ringPhase + 0.33) % 1.0, p);
            UpdateRing(Ring3, Ring3Scale, (_ringPhase + 0.66) % 1.0, p);
        }
        else if (_vizMode == MusicVisualizerMode.AuroraFlow)
        {
            double s1 = 0.85 + p * 0.55;
            double s2 = 0.80 + p * 0.50;
            Aurora1Scale.ScaleX = s1;
            Aurora1Scale.ScaleY = s1;
            Aurora2Scale.ScaleX = s2;
            Aurora2Scale.ScaleY = s2;
            Aurora1Shift.X = Math.Sin(_vizPhase * 0.25) * 42;
            Aurora1Shift.Y = Math.Cos(_vizPhase * 0.20) * 18;
            Aurora2Shift.X = Math.Cos(_vizPhase * 0.22) * 42;
            Aurora2Shift.Y = Math.Sin(_vizPhase * 0.18) * 18;
            AuroraBlob1.Opacity = 0.35 + p * 0.48;
            AuroraBlob2.Opacity = 0.30 + p * 0.45;
        }
        else if (_vizMode == MusicVisualizerMode.FloatingParticles)
        {
            double w = ParticlesCanvas.ActualWidth > 0 ? ParticlesCanvas.ActualWidth : 310;
            double h = ParticlesCanvas.ActualHeight > 0 ? ParticlesCanvas.ActualHeight : 200;
            double speed = 1.0 + p * 3.8;
            for (int i = 0; i < _particles.Count; i++)
            {
                var pt = _particles[i];
                double nx = pt.X + pt.Vx * speed + Math.Sin(_vizPhase * 0.5 + pt.Phase) * 0.4;
                double ny = pt.Y + pt.Vy * speed;
                if (ny < -8) { ny = h + 6; nx = (nx + w) % w; }
                if (nx < -8) nx = w + 6;
                if (nx > w + 8) nx = -6;
                _particles[i] = (pt.Dot, nx, ny, pt.Vx, pt.Vy, pt.Phase);
                System.Windows.Controls.Canvas.SetLeft(pt.Dot, nx);
                System.Windows.Controls.Canvas.SetTop(pt.Dot, ny);
                pt.Dot.Opacity = Math.Clamp(0.20 + p * 0.72, 0.20, 0.92);
            }
        }
    }

    private static void UpdateRing(System.Windows.Shapes.Ellipse ring, ScaleTransform scale, double t, float peak)
    {
        double s = 0.18 + t * (0.78 + peak * 0.45);
        scale.ScaleX = s;
        scale.ScaleY = s;
        ring.Opacity = Math.Clamp((1.0 - t) * (0.35 + peak * 0.65), 0, 1);
    }

    private void SetBgEqualizerAnimating(bool active)
    {
        if (active == _isBgEqRunning) return;
        _isBgEqRunning = active;

        // Reset all visualizer layers first
        _bgEqStoryboard?.Stop();
        _vizTimer.Stop();
        BgEqBars.Visibility = Visibility.Collapsed;
        EcgContainer.Visibility = Visibility.Collapsed;
        SiriWaveContainer.Visibility = Visibility.Collapsed;
        MirrorWaveGrid.Visibility = Visibility.Collapsed;
        RingsContainer.Visibility = Visibility.Collapsed;
        AuroraContainer.Visibility = Visibility.Collapsed;
        ParticlesCanvas.Visibility = Visibility.Collapsed;
        AmbientGlowBorder.Opacity = 0;

        if (!active || _vizMode == MusicVisualizerMode.Off)
            return;

        switch (_vizMode)
        {
            case MusicVisualizerMode.AnimatedBars:
                BgEqBars.Visibility = Visibility.Visible;
                _bgEqStoryboard?.Begin();
                break;
            case MusicVisualizerMode.BeatSyncBars:
                BgEqBars.Visibility = Visibility.Visible;
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.AmbientGlow:
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.AlbumArtGlow:
                BgEqBars.Visibility = Visibility.Visible;
                UpdateVisualizerColor(_albumDominantColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.HeartbeatEcg:
                EcgContainer.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.SiriWave:
                SiriWaveContainer.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.MirrorWaveform:
                MirrorWaveGrid.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.PulsingRings:
                RingsContainer.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.AuroraFlow:
                AuroraContainer.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
            case MusicVisualizerMode.FloatingParticles:
                ParticlesCanvas.Visibility = Visibility.Visible;
                UpdateVisualizerColor(AccentService.PrimaryColor);
                _vizTimer.Start();
                break;
        }
    }

    private static string FormatTime(TimeSpan ts)
        => ts.TotalHours >= 1
            ? ts.ToString(@"h\:mm\:ss")
            : ts.ToString(@"m\:ss");

    private void SyncVolumeUi()
    {
        _isUpdatingVolume = true;
        int vol = AudioService.GetVolumePercent();
        VolumeSlider.Value = vol;
        VolumeValueText.Text = AudioService.IsMuted() ? "Muted" : $"{vol}%";
        _isUpdatingVolume = false;
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight, FrameworkElement? notchContainer = null)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        bool isMac = _style == MusicWidgetStyle.NotchExpand;
        FrameworkElement alignTarget = (isMac && notchContainer is { ActualWidth: > 100 })
            ? notchContainer
            : anchor;

        if (isMac)
        {
            double targetW = notchContainer is { ActualWidth: > 100 }
                ? Math.Clamp(notchContainer.ActualWidth + 34, 340, 560)
                : 360;
            PopupRoot.Width = targetW;
            SizeToContent = SizeToContent.Height;
            Width = targetW;
        }

        Measure(new System.Windows.Size(isMac ? PopupRoot.Width : double.PositiveInfinity, double.PositiveInfinity));
        double w = isMac ? Width : (DesiredSize.Width > 0 ? DesiredSize.Width : PopupRoot.Width);

        var screenPt = alignTarget.PointToScreen(new System.Windows.Point(alignTarget.ActualWidth / 2.0, alignTarget.ActualHeight));
        double anchorCenterX = screenPt.X * dpiX;
        double sbLeft = screen.Bounds.Left * dpiX;
        double sbRight = screen.Bounds.Right * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;

        Left = Math.Clamp(anchorCenterX - w / 2.0, sbLeft + 8, sbRight - w - 8);
        Top = isMac
            ? sbTop
            : sbTop + topBarHeight + 6;
        UpdateNotchWingGeometry(isMac ? Width : null);
        Show();
        Activate();
        Dispatcher.BeginInvoke(() => UpdateNotchWingGeometry(isMac ? Width : null), DispatcherPriority.Loaded);

        if (_style == MusicWidgetStyle.NotchExpand)
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.05, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            OuterGrid.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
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

    private void LyricsBtn_Click(object sender, RoutedEventArgs e)
    {
        _showLyrics = !_showLyrics;
        UpdateLyricsVisibilityUi();
        LyricsToggled?.Invoke(_showLyrics);

        if (_showLyrics && _lastMedia is { HasSession: true })
        {
            string trackKey = $"{_lastMedia.Artist}|{_lastMedia.Title}";
            if (!string.Equals(trackKey, _lastLyricsTrackKey, StringComparison.Ordinal))
                _ = LoadLyricsForTrackAsync(_lastMedia);
            else
                UpdateActiveLyricLine(_lastMedia.Position);
        }

        if (_style == MusicWidgetStyle.NotchExpand)
            Dispatcher.BeginInvoke(() => UpdateNotchWingGeometry(Width), DispatcherPriority.Loaded);
    }

    private void UpdateLyricsVisibilityUi()
    {
        LyricsBox.Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed;
        LyricsBtn.Foreground = _showLyrics
            ? AccentService.PrimaryBrush
            : new SolidColorBrush(_isLightTheme ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));
    }

    private async Task LoadLyricsForTrackAsync(MediaNowPlaying media)
    {
        string trackKey = $"{media.Artist}|{media.Title}";
        _lastLyricsTrackKey = trackKey;
        _currentLyrics = null;
        _activeLyricIndex = -1;
        _lyricLineBlocks.Clear();
        LyricsLinesPanel.Children.Clear();
        LyricsStatusText.Text = "Searching lyrics...";

        DisposeLyricsCts();
        _lyricsCts = new CancellationTokenSource();
        var ct = _lyricsCts.Token;

        try
        {
            var result = await LyricsService.GetLyricsAsync(media.Artist, media.Title, media.Album, media.Duration, ct);
            if (_isClosing || ct.IsCancellationRequested) return;
            if (!string.Equals(trackKey, _lastLyricsTrackKey, StringComparison.Ordinal)) return;

            _currentLyrics = result;
            RenderLyricsLines(result);
            if (result.IsSynced)
                UpdateActiveLyricLine(_lastMedia?.Position ?? media.Position);
        }
        catch (OperationCanceledException)
        {
            // Superseded by track change or window close
        }
    }

    private void RenderLyricsLines(LyricsResult result)
    {
        _lyricLineBlocks.Clear();
        LyricsLinesPanel.Children.Clear();
        _activeLyricIndex = -1;

        if (!result.Found)
        {
            LyricsStatusText.Text = "No lyrics found";
            return;
        }

        LyricsStatusText.Text = result.IsSynced ? "Synced Lyrics" : "Lyrics";
        var normalBrush = new SolidColorBrush(_isLightTheme
            ? Color.FromArgb(0xB8, 0x26, 0x29, 0x33)
            : Color.FromArgb(0xB0, 0xE2, 0xE6, 0xF0));
        var mutedBrush = new SolidColorBrush(_isLightTheme
            ? Color.FromArgb(0x88, 0x4A, 0x51, 0x62)
            : Color.FromArgb(0x78, 0x9A, 0xA2, 0xB2));

        if (result.IsSynced)
        {
            LyricsScrollViewer.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            UpdateActiveLyricLine(_lastMedia?.Position ?? TimeSpan.Zero, forceRender: true);
            return;
        }

        LyricsScrollViewer.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto;
        foreach (string line in result.PlainLines)
        {
            var tb = new System.Windows.Controls.TextBlock
            {
                Text = line,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                Margin = new Thickness(0, 2.5, 4, 2.5),
                Foreground = normalBrush
            };
            _lyricLineBlocks.Add(tb);
            LyricsLinesPanel.Children.Add(tb);
        }

        LyricsScrollViewer.ScrollToTop();
        if (_style == MusicWidgetStyle.NotchExpand)
            Dispatcher.BeginInvoke(() => UpdateNotchWingGeometry(Width), DispatcherPriority.Loaded);
    }

    private void UpdateActiveLyricLine(TimeSpan position, bool forceRender = false)
    {
        if (_currentLyrics is not { Found: true, IsSynced: true }) return;
        int idx = LyricsService.GetActiveLineIndex(_currentLyrics.SyncedLines, position);
        if (!forceRender && idx == _activeLyricIndex) return;

        _activeLyricIndex = idx;
        var lines = _currentLyrics.SyncedLines;
        int total = lines.Count;
        const int windowSize = 5;
        int start = total <= windowSize
            ? 0
            : Math.Clamp((idx < 0 ? 0 : idx) - 2, 0, total - windowSize);
        int end = Math.Min(total, start + windowSize);

        var activeBrush = new SolidColorBrush(_isLightTheme ? Color.FromRgb(0x14, 0x16, 0x1C) : Colors.White);
        var mutedBrush = new SolidColorBrush(_isLightTheme
            ? Color.FromArgb(0x88, 0x4A, 0x51, 0x62)
            : Color.FromArgb(0x78, 0x9A, 0xA2, 0xB2));

        _lyricLineBlocks.Clear();
        LyricsLinesPanel.Children.Clear();
        for (int i = start; i < end; i++)
        {
            bool isActive = i == idx;
            var tb = new System.Windows.Controls.TextBlock
            {
                Text = lines[i].Text,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = isActive ? 12.2 : 11.2,
                Margin = new Thickness(0, 2, 0, 2),
                Foreground = isActive ? activeBrush : mutedBrush
            };
            _lyricLineBlocks.Add(tb);
            LyricsLinesPanel.Children.Add(tb);
        }

        if (_style == MusicWidgetStyle.NotchExpand)
            Dispatcher.BeginInvoke(() => UpdateNotchWingGeometry(Width), DispatcherPriority.Loaded);
    }

    private void VolumeSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 4 : -4;
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + step, 0, 100);
        e.Handled = true;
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

    private void DisposeLyricsCts()
    {
        var cts = _lyricsCts;
        _lyricsCts = null;
        if (cts is null) return;
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
        try { cts.Dispose(); } catch { }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        DisposeLyricsCts();
        SetBgEqualizerAnimating(false);
        _refreshTimer.Stop();
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        DisposeLyricsCts();
        SetBgEqualizerAnimating(false);
        _refreshTimer.Stop();
        try { Close(); } catch (InvalidOperationException) { }
    }
}
