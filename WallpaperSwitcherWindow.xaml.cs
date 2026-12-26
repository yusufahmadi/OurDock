using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using OurDock.Models;
using OurDock.Services;
using Application = System.Windows.Application;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Path = System.IO.Path;

namespace OurDock;

public partial class WallpaperSwitcherWindow : Window
{
    private readonly DockConfig _config;
    private readonly Action? _onWallpaperApplied;
    private readonly List<MonitorWallpaperInfo> _monitors;
    private readonly MonitorWallpaperInfo? _cursorMonitor;
    private readonly Screen _activeScreen;
    private readonly Dictionary<string, ImageSource> _loadedThumbs = new(StringComparer.OrdinalIgnoreCase);

    private List<string> _allWallpapers = [];
    private List<string> _filteredWallpapers = [];
    private string? _targetMonitorId;
    private bool _favoritesOnly;
    private int _selectedIndex;
    private bool _isClosing;
    private bool _suppressDeactivate;
    private FrameworkElement? _anchorElement;
    private double _anchorTopBarHeight;
    private FrameworkElement? _centerPrevLayer;
    private Grid? _centerPreviewLayer;
    private ScaleTransform? _centerPreviewScale;
    private SkewTransform? _centerPreviewSkew;
    private TranslateTransform? _centerPreviewTranslate;
    private Canvas? _centerEffectCanvas;
    private double _centerPreviewW;
    private double _centerPreviewH;
    private double _cardScale = 1.55;

    public WallpaperSwitcherWindow(DockConfig config, Action? onWallpaperApplied = null)
    {
        InitializeComponent();
        _config = config;
        _onWallpaperApplied = onWallpaperApplied;
        _activeScreen = WallpaperService.GetScreenAtCursor();
        _monitors = WallpaperService.GetMonitors();
        _cursorMonitor = WallpaperService.GetMonitorAtCursor(_monitors);
        _targetMonitorId = _config.WallpaperTargetMode == WallpaperTargetMode.AllDisplays
            ? null
            : _cursorMonitor?.MonitorId;

        ReloadCollection();
        Loaded += (_, _) =>
        {
            PositionForCurrentStyle();
            RenderCurrentStyle();
            _ = PreloadVisibleThumbnailsAsync();
            Activate();
            Focus();
        };
    }

    public void ShowSwitcher(FrameworkElement? anchor = null, double topBarHeight = 0)
    {
        _anchorElement = anchor;
        _anchorTopBarHeight = topBarHeight;
        PositionForCurrentStyle();
        RenderCurrentStyle();
        Show();
        Activate();
        Focus();
    }

    private void ReloadCollection()
    {
        _allWallpapers = WallpaperService.GetCollection(_config, 100);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_favoritesOnly)
        {
            var favSet = new HashSet<string>(_config.FavoriteWallpapers, StringComparer.OrdinalIgnoreCase);
            _filteredWallpapers = _allWallpapers.Where(w => favSet.Contains(w)).ToList();
        }
        else
        {
            _filteredWallpapers = [.. _allWallpapers];
        }

        string? activeWp = GetActiveWallpaperForTarget();
        if (!string.IsNullOrWhiteSpace(activeWp))
        {
            int idx = _filteredWallpapers.FindIndex(w => string.Equals(w, activeWp, StringComparison.OrdinalIgnoreCase));
            _selectedIndex = idx >= 0 ? idx : 0;
        }
        else
        {
            _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _filteredWallpapers.Count - 1));
        }
    }

    private string? GetActiveWallpaperForTarget()
    {
        if (_targetMonitorId is not null)
            return _monitors.FirstOrDefault(m => string.Equals(m.MonitorId, _targetMonitorId, StringComparison.OrdinalIgnoreCase))?.WallpaperPath;
        return _cursorMonitor?.WallpaperPath ?? _monitors.FirstOrDefault()?.WallpaperPath;
    }

    private void PositionForCurrentStyle()
    {
        var source = PresentationSource.FromVisual(this)
                     ?? (_anchorElement is not null ? PresentationSource.FromVisual(_anchorElement) : null);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double sbLeft = _activeScreen.Bounds.Left * dpiX;
        double sbTop = _activeScreen.Bounds.Top * dpiY;
        double sbW = _activeScreen.Bounds.Width * dpiX;
        double sbH = _activeScreen.Bounds.Height * dpiY;

        CarouselRoot.Visibility = Visibility.Visible;
        SizeToContent = SizeToContent.Manual;
        Width = sbW;
        Height = sbH;
        Left = sbLeft;
        Top = sbTop;
        _cardScale = Math.Clamp(sbH / 640.0, 1.15, 1.85);
        FilmstripStage.Height = Math.Round(292 * _cardScale);
    }

    private void RenderCurrentStyle()
    {
        BuildMonitorPills(CarouselMonitorPills);

        bool favActive = _favoritesOnly;
        var favBg = favActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        CarouselFavFilterBtn.Background = favBg;

        string styleLabel = _config.WallpaperSwitcherStyle.ToString();
        string transLabel = _config.WallpaperTransitionEffect.ToString();
        CarouselStyleBtn.Content = $"Style: {styleLabel} (S)";
        CarouselTransitionBtn.Content = $"Transition: {transLabel} (T)";

        RenderCarousel();
    }

    private void BuildMonitorPills(System.Windows.Controls.Panel host)
    {
        host.Children.Clear();

        void AddPill(string label, string? monitorId)
        {
            bool selected = string.Equals(_targetMonitorId, monitorId, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Content = label,
                Style = (Style)FindResource("PillBtnStyle"),
                Margin = new Thickness(0, 0, 6, 0),
                Background = selected
                    ? AccentService.PrimaryBrush
                    : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderBrush = selected
                    ? Brushes.Transparent
                    : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF))
            };
            btn.Click += (_, _) =>
            {
                _targetMonitorId = monitorId;
                _config.WallpaperTargetMode = monitorId is null
                    ? WallpaperTargetMode.AllDisplays
                    : WallpaperTargetMode.CursorMonitor;
                ConfigManager.Save(_config);
                RenderCurrentStyle();
            };
            host.Children.Add(btn);
        }

        if (_cursorMonitor is not null)
        {
            string shortName = _cursorMonitor.DisplayName.Replace(" (Primary)", string.Empty);
            AddPill($"● Cursor ({shortName})", _cursorMonitor.MonitorId);
        }

        AddPill("All Displays", null);

        foreach (var mon in _monitors)
        {
            if (_cursorMonitor is not null && string.Equals(mon.MonitorId, _cursorMonitor.MonitorId, StringComparison.OrdinalIgnoreCase))
                continue;
            AddPill(mon.DisplayName.Replace(" (Primary)", "*"), mon.MonitorId);
        }
    }

    private void RenderCarousel()
    {
        FilmstripPanel.Children.Clear();
        if (_filteredWallpapers.Count == 0)
        {
            CarouselEmptyState.Visibility = Visibility.Visible;
            return;
        }

        CarouselEmptyState.Visibility = Visibility.Collapsed;
        _selectedIndex = Math.Clamp(_selectedIndex, 0, _filteredWallpapers.Count - 1);

        var style = _config.WallpaperSwitcherStyle;
        string? activeWp = GetActiveWallpaperForTarget();

        int total = _filteredWallpapers.Count;
        for (int offset = -3; offset <= 3; offset++)
        {
            if (total == 1 && offset != 0)
            {
                double spacerW = Math.Abs(offset) switch { 1 => 112, 2 => 88, _ => 72 };
                FilmstripPanel.Children.Add(new Border { Width = spacerW, Height = 250 });
                continue;
            }

            int idx = ((_selectedIndex + offset) % total + total) % total;

            string wpPath = _filteredWallpapers[idx];
            bool isCenter = offset == 0;
            bool isActive = string.Equals(wpPath, activeWp, StringComparison.OrdinalIgnoreCase);

            FilmstripPanel.Children.Add(style switch
            {
                WallpaperSwitcherStyle.Slant => CreateSlantedCard(wpPath, idx, offset, isCenter, isActive),
                WallpaperSwitcherStyle.Deck => CreateStyledCard(wpPath, idx, offset, isCenter, isActive, 16, offset * 5.0, Math.Abs(offset) * 14, -42, addShadow: true),
                WallpaperSwitcherStyle.Hexagon => CreateHexagonCard(wpPath, idx, offset, isCenter, isActive),
                WallpaperSwitcherStyle.Liquid => CreateLiquidCard(wpPath, idx, offset, isCenter, isActive),
                WallpaperSwitcherStyle.Orbit => CreateStyledCard(wpPath, idx, offset, isCenter, isActive, 18, offset * 4.5, offset * offset * 14, -10, addShadow: isCenter),
                WallpaperSwitcherStyle.Strip => CreateStripCard(wpPath, idx, offset, isCenter, isActive),
                _ => CreateCoverflowCard(wpPath, idx, offset, isCenter, isActive)
            });
        }
    }

    private readonly Dictionary<string, string> _imageDetailsCache = new(StringComparer.OrdinalIgnoreCase);

    private string GetImageDetailsText(string path)
    {
        if (_imageDetailsCache.TryGetValue(path, out string? cached))
            return cached;

        string resText = string.Empty;
        string sizeText = string.Empty;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists)
            {
                double mb = fi.Length / (1024.0 * 1024.0);
                sizeText = mb >= 1.0 ? $"{mb:F1} MB" : $"{Math.Max(1, fi.Length / 1024.0):F0} KB";

                using var fs = File.OpenRead(path);
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    fs,
                    System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                    System.Windows.Media.Imaging.BitmapCacheOption.None);
                if (decoder.Frames.Count > 0)
                {
                    var frame = decoder.Frames[0];
                    resText = $"{frame.PixelWidth} × {frame.PixelHeight}";
                }
            }
        }
        catch
        {
            // Ignore unreadable metadata
        }

        string combined = !string.IsNullOrEmpty(resText) && !string.IsNullOrEmpty(sizeText)
            ? $"{resText}  ·  {sizeText}"
            : (!string.IsNullOrEmpty(resText) ? resText : sizeText);
        _imageDetailsCache[path] = combined;
        return combined;
    }

    private UIElement CreateSlantedCard(string path, int index, int offset, bool isCenter, bool isActive)
    {
        double h = Math.Round(248 * _cardScale);
        double slant = Math.Round(46 * _cardScale);
        double w = Math.Round((isCenter ? 460 : Math.Abs(offset) switch { 1 => 168, 2 => 142, _ => 118 }) * _cardScale);
        double overlap = Math.Round(-40 * _cardScale);

        // Parallelogram geometry: top shifted right by `slant`, bottom starts at 0
        var geo = new PathGeometry();
        var fig = new PathFigure { StartPoint = new System.Windows.Point(slant, 0), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, 0), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - slant, h), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(0, h), true));
        geo.Figures.Add(fig);
        geo.Freeze();

        var card = new Grid
        {
            Width = w,
            Height = h,
            Margin = new Thickness(offset == -3 ? 0 : overlap, 0, 0, 0),
            Cursor = Cursors.Hand,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.72, 2 => 0.50, _ => 0.34 },
            Clip = geo
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)) });

        if (isCenter)
            AttachCenterPreviewHost(card, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            card.Children.Add(img);
        }

        if (!isCenter)
            card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x45, 0x00, 0x00, 0x00)) });

        var strokePath = new System.Windows.Shapes.Path
        {
            Data = geo,
            Stroke = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = isCenter ? 2.4 : 1.0,
            IsHitTestVisible = false
        };
        card.Children.Add(strokePath);

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter)
                ApplyWallpaper(path);
            else
            {
                _selectedIndex = index;
                RenderCurrentStyle();
                _ = PreloadVisibleThumbnailsAsync();
            }
        };

        return card;
    }

    private UIElement CreateHexagonCard(string path, int index, int offset, bool isCenter, bool isActive)
    {
        double w = Math.Round((isCenter ? 420 : Math.Abs(offset) switch { 1 => 210, 2 => 184, _ => 158 }) * _cardScale);
        double h = Math.Round((isCenter ? 248 : Math.Abs(offset) switch { 1 => 176, 2 => 156, _ => 136 }) * _cardScale);
        double inset = Math.Round(w * 0.22);
        double overlap = Math.Round((isCenter ? -34 : -38) * _cardScale);
        double yShift = isCenter ? 0 : Math.Round((Math.Abs(offset) % 2 == 1 ? -34 : 30) * _cardScale);

        var geo = new PathGeometry();
        var fig = new PathFigure { StartPoint = new System.Windows.Point(inset, 0), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - inset, 0), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, h * 0.5), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - inset, h), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(inset, h), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(0, h * 0.5), true));
        geo.Figures.Add(fig);
        geo.Freeze();

        var card = new Grid
        {
            Width = w,
            Height = h,
            Margin = new Thickness(offset == -3 ? 0 : overlap, 0, 0, 0),
            Cursor = Cursors.Hand,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.84, 2 => 0.62, _ => 0.42 },
            RenderTransform = Math.Abs(yShift) > 0.01 ? new TranslateTransform(0, yShift) : null,
            Clip = geo
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)) });

        if (isCenter)
            AttachCenterPreviewHost(card, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            card.Children.Add(img);
        }

        if (!isCenter)
            card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x38, 0x00, 0x00, 0x00)) });

        var strokePath = new System.Windows.Shapes.Path
        {
            Data = geo,
            Stroke = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = isCenter ? 2.4 : 1.1,
            IsHitTestVisible = false
        };
        card.Children.Add(strokePath);

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter) ApplyWallpaper(path);
            else { _selectedIndex = index; RenderCurrentStyle(); _ = PreloadVisibleThumbnailsAsync(); }
        };

        return card;
    }

    private UIElement CreateLiquidCard(string path, int index, int offset, bool isCenter, bool isActive)
    {
        double w = Math.Round((isCenter ? 460 : Math.Abs(offset) switch { 1 => 182, 2 => 148, _ => 122 }) * _cardScale);
        double h = Math.Round((isCenter ? 248 : Math.Abs(offset) switch { 1 => 218, 2 => 190, _ => 164 }) * _cardScale);
        double wave = Math.Round(24 * _cardScale);
        double overlapMargin = Math.Round((-2 * wave + 6) * _cardScale);

        // Interlocking S-Curve wave slice PathGeometry
        var geo = new PathGeometry();
        var fig = new PathFigure { StartPoint = new System.Windows.Point(wave, 0), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - wave, 0), true));
        fig.Segments.Add(new BezierSegment(
            new System.Windows.Point(w - 2 * wave, h * 0.33),
            new System.Windows.Point(w, h * 0.67),
            new System.Windows.Point(w - wave, h),
            true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(wave, h), true));
        fig.Segments.Add(new BezierSegment(
            new System.Windows.Point(2 * wave, h * 0.67),
            new System.Windows.Point(0, h * 0.33),
            new System.Windows.Point(wave, 0),
            true));
        geo.Figures.Add(fig);
        geo.Freeze();

        var card = new Grid
        {
            Width = w,
            Height = h,
            Margin = new Thickness(offset == -3 ? 0 : overlapMargin, 0, 0, 0),
            Cursor = Cursors.Hand,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.84, 2 => 0.62, _ => 0.42 },
            Clip = geo
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)) });

        if (isCenter)
            AttachCenterPreviewHost(card, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            card.Children.Add(img);
        }

        if (!isCenter)
            card.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x36, 0x00, 0x00, 0x00)) });

        // Glossy glass sheen along top-left edge
        var sheen = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(0.75, 0.75),
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(isCenter ? (byte)0x30 : (byte)0x20, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), 0.28),
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.50)
                ]
            }
        };
        card.Children.Add(sheen);

        var strokePath = new System.Windows.Shapes.Path
        {
            Data = geo,
            Stroke = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = isCenter ? 2.4 : 1.1,
            IsHitTestVisible = false
        };
        card.Children.Add(strokePath);

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter) ApplyWallpaper(path);
            else { _selectedIndex = index; RenderCurrentStyle(); _ = PreloadVisibleThumbnailsAsync(); }
        };
        return card;
    }

    private UIElement CreateStyledCard(
        string path, int index, int offset, bool isCenter, bool isActive,
        double cornerRadius, double angleDeg, double yShift, double overlapMargin, bool addShadow = false)
    {
        double w = Math.Round((isCenter ? 430 : Math.Abs(offset) switch { 1 => 156, 2 => 122, _ => 96 }) * _cardScale);
        double h = Math.Round((isCenter ? 242 : Math.Abs(offset) switch { 1 => 208, 2 => 178, _ => 150 }) * _cardScale);
        overlapMargin = Math.Round(overlapMargin * _cardScale);
        yShift = Math.Round(yShift * _cardScale);

        var tg = new TransformGroup();
        if (Math.Abs(angleDeg) > 0.01)
            tg.Children.Add(new RotateTransform(angleDeg));
        if (Math.Abs(yShift) > 0.01)
            tg.Children.Add(new TranslateTransform(0, yShift));

        var card = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(cornerRadius),
            Margin = new Thickness(offset == -3 ? 0 : overlapMargin, 0, 0, 0),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = tg,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.82, 2 => 0.60, _ => 0.40 },
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)),
            BorderBrush = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(isCenter ? 2.2 : 1.0),
            Effect = addShadow
                ? new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = isCenter ? 24 : 14,
                    ShadowDepth = isCenter ? 6 : 3,
                    Opacity = isCenter ? 0.55 : 0.35
                }
                : null
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        var host = new Grid
        {
            ClipToBounds = true,
            Clip = CreateRoundedRectGeometry(Math.Max(1, w - (isCenter ? 4.4 : 2.0)), Math.Max(1, h - (isCenter ? 4.4 : 2.0)), new CornerRadius(cornerRadius), isCenter ? 2.2 : 1.0)
        };
        if (isCenter)
            AttachCenterPreviewHost(host, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            host.Children.Add(img);
        }
        card.Child = host;

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter) ApplyWallpaper(path);
            else { _selectedIndex = index; RenderCurrentStyle(); _ = PreloadVisibleThumbnailsAsync(); }
        };
        return card;
    }

    private void AttachCenterPreviewHost(Grid parent, string path, int decodeWidth, double w, double h)
    {
        _centerPrevLayer = null;
        int prevIdx = _filteredWallpapers.Count > 1
            ? (_selectedIndex - 1 + _filteredWallpapers.Count) % _filteredWallpapers.Count
            : -1;
        if (prevIdx >= 0)
        {
            var prevImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(_filteredWallpapers[prevIdx], 320)
            };
            RenderOptions.SetBitmapScalingMode(prevImg, BitmapScalingMode.HighQuality);
            parent.Children.Add(prevImg);
            _centerPrevLayer = prevImg;
        }

        _centerPreviewScale = new ScaleTransform(1, 1);
        _centerPreviewSkew = new SkewTransform(0, 0);
        _centerPreviewTranslate = new TranslateTransform(0, 0);
        var tg = new TransformGroup();
        tg.Children.Add(_centerPreviewScale);
        tg.Children.Add(_centerPreviewSkew);
        tg.Children.Add(_centerPreviewTranslate);

        _centerPreviewLayer = new Grid
        {
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = tg
        };
        var img = new System.Windows.Controls.Image
        {
            Stretch = Stretch.UniformToFill,
            Source = GetThumbOrLoadAsync(path, decodeWidth)
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        _centerPreviewLayer.Children.Add(img);
        parent.Children.Add(_centerPreviewLayer);

        _centerEffectCanvas = new Canvas { IsHitTestVisible = false };
        parent.Children.Add(_centerEffectCanvas);
        _centerPreviewW = w;
        _centerPreviewH = h;

        bool isSlant = _config.WallpaperSwitcherStyle == WallpaperSwitcherStyle.Slant;
        bool isHex = _config.WallpaperSwitcherStyle == WallpaperSwitcherStyle.Hexagon;
        bool isLiquid = _config.WallpaperSwitcherStyle == WallpaperSwitcherStyle.Liquid;
        double hexPad = Math.Round(w * 0.22) + 8;
        double wavePad = Math.Round(34 * _cardScale);
        double leftPad = isHex ? hexPad : (isSlant ? Math.Round(56 * _cardScale) : (isLiquid ? wavePad : 12));
        double rightPad = isHex ? hexPad : (isLiquid ? wavePad : 12);
        bool isFav = _config.FavoriteWallpapers.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        string? activeWp = GetActiveWallpaperForTarget();
        bool isActive = string.Equals(path, activeWp, StringComparison.OrdinalIgnoreCase);

        if (isActive)
        {
            var activePill = new Border
            {
                Background = AccentService.PrimaryBrush,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 3, 9, 3),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(leftPad, 12, 0, 0),
                IsHitTestVisible = false
            };
            activePill.Child = new TextBlock
            {
                Text = "ACTIVE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            parent.Children.Add(activePill);
        }

        var favBtn = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x10, 0x12, 0x18)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 12, rightPad, 0),
            Cursor = Cursors.Hand,
            ToolTip = "Toggle Favorite (V)"
        };
        favBtn.Child = new TextBlock
        {
            Text = isFav ? "★" : "☆",
            FontSize = 15,
            Foreground = isFav
                ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
                : new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA)),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, -1, 0, 0)
        };
        favBtn.MouseLeftButtonUp += (_, ev) =>
        {
            ev.Handled = true;
            ToggleFavoritePath(path);
            RenderCurrentStyle();
        };
        parent.Children.Add(favBtn);

        // Bottom overlay inside the center image: name + resolution/size on left, index/total on right
        double bottomLeftPad = isHex ? hexPad : (isSlant ? 16 : (isLiquid ? wavePad : 14));
        double bottomRightPad = isHex ? hexPad : (isSlant ? Math.Round(56 * _cardScale) : (isLiquid ? wavePad : 14));

        var bottomScrim = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Padding = new Thickness(bottomLeftPad, 24, bottomRightPad, 12),
            Background = new LinearGradientBrush(
                Color.FromArgb(0x00, 0x0A, 0x0C, 0x12),
                Color.FromArgb(0xDF, 0x0A, 0x0C, 0x12),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(0, 1))
        };

        var bottomDock = new DockPanel { LastChildFill = true };

        var indexPill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x98, 0x14, 0x18, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 3, 9, 3),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(10, 0, 0, 0)
        };
        DockPanel.SetDock(indexPill, Dock.Right);
        indexPill.Child = new TextBlock
        {
            Text = $"{_selectedIndex + 1} / {_filteredWallpapers.Count}",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        };
        bottomDock.Children.Add(indexPill);

        var leftInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        leftInfo.Children.Add(new TextBlock
        {
            Text = Path.GetFileName(path),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        string details = GetImageDetailsText(path);
        if (!string.IsNullOrEmpty(details))
        {
            leftInfo.Children.Add(new TextBlock
            {
                Text = details,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(0xD8, 0xD4, 0xDA, 0xE6)),
                Margin = new Thickness(0, 1, 0, 0)
            });
        }
        bottomDock.Children.Add(leftInfo);

        bottomScrim.Child = bottomDock;
        parent.Children.Add(bottomScrim);
    }

    private void PlayCenterTransitionPreview()
    {
        if (_centerPreviewLayer is null || _centerPreviewScale is null ||
            _centerPreviewSkew is null || _centerPreviewTranslate is null ||
            _centerEffectCanvas is null)
            return;

        WallpaperTransitionAnimator.Run(
            _centerPreviewLayer,
            _centerPreviewScale,
            _centerPreviewSkew,
            _centerPreviewTranslate,
            _centerEffectCanvas,
            _centerPreviewW,
            _centerPreviewH,
            _config.WallpaperTransitionEffect,
            _centerPrevLayer);
    }

    private UIElement CreateStripCard(string path, int index, int offset, bool isCenter, bool isActive)
    {
        double w = Math.Round((isCenter ? 400 : 145) * _cardScale);
        double h = Math.Round(226 * _cardScale);
        var card = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(offset == -3 ? 0 : 4, 0, 0, 0),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.72, 2 => 0.50, _ => 0.34 },
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)),
            BorderBrush = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(isCenter ? 2.0 : 1.0)
        };
        var host = new Grid
        {
            ClipToBounds = true,
            Clip = CreateRoundedRectGeometry(Math.Max(1, w - (isCenter ? 4.0 : 2.0)), Math.Max(1, h - (isCenter ? 4.0 : 2.0)), new CornerRadius(6), isCenter ? 2.0 : 1.0)
        };
        if (isCenter)
            AttachCenterPreviewHost(host, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            host.Children.Add(img);
        }
        card.Child = host;

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter) ApplyWallpaper(path);
            else { _selectedIndex = index; RenderCurrentStyle(); _ = PreloadVisibleThumbnailsAsync(); }
        };
        return card;
    }

    private UIElement CreateCoverflowCard(string path, int index, int offset, bool isCenter, bool isActive)
    {
        double w = Math.Round((isCenter ? 440 : Math.Abs(offset) switch { 1 => 176, 2 => 136, _ => 104 }) * _cardScale);
        double h = Math.Round((isCenter ? 248 : Math.Abs(offset) switch { 1 => 212, 2 => 182, _ => 152 }) * _cardScale);
        double overlap = Math.Round((isCenter ? -16 : -22) * _cardScale);

        // Simulated 3D Coverflow perspective tilt on side cards
        var tg = new TransformGroup();
        if (!isCenter)
        {
            double skewY = offset < 0 ? -9.0 : 9.0;
            tg.Children.Add(new SkewTransform(0, skewY));
            tg.Children.Add(new ScaleTransform(0.92, 1.0));
        }

        var card = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(offset == -3 ? 0 : overlap, 0, 0, 0),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = tg,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.84, 2 => 0.62, _ => 0.42 },
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)),
            BorderBrush = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(isCenter ? 2.2 : 1.0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = isCenter ? 24 : 12,
                ShadowDepth = isCenter ? 6 : 3,
                Opacity = isCenter ? 0.55 : 0.35
            }
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        var host = new Grid
        {
            ClipToBounds = true,
            Clip = CreateRoundedRectGeometry(Math.Max(1, w - (isCenter ? 4.4 : 2.0)), Math.Max(1, h - (isCenter ? 4.4 : 2.0)), new CornerRadius(12), isCenter ? 2.2 : 1.0)
        };
        if (isCenter)
            AttachCenterPreviewHost(host, path, 1080, w, h);
        else
        {
            var img = new System.Windows.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                Source = GetThumbOrLoadAsync(path, 480)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            host.Children.Add(img);
        }
        card.Child = host;

        card.MouseLeftButtonUp += (_, _) =>
        {
            if (isCenter)
                ApplyWallpaper(path);
            else
            {
                _selectedIndex = index;
                RenderCurrentStyle();
                _ = PreloadVisibleThumbnailsAsync();
            }
        };

        return card;
    }

    private static PathGeometry CreateRoundedRectGeometry(double w, double h, CornerRadius cr, double inset = 0)
    {
        double tl = Math.Min(Math.Max(0, cr.TopLeft - inset), Math.Min(w, h) * 0.5);
        double tr = Math.Min(Math.Max(0, cr.TopRight - inset), Math.Min(w, h) * 0.5);
        double br = Math.Min(Math.Max(0, cr.BottomRight - inset), Math.Min(w, h) * 0.5);
        double bl = Math.Min(Math.Max(0, cr.BottomLeft - inset), Math.Min(w, h) * 0.5);

        var fig = new PathFigure { StartPoint = new System.Windows.Point(tl, 0), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - tr, 0), true));
        if (tr > 0)
            fig.Segments.Add(new ArcSegment(new System.Windows.Point(w, tr), new System.Windows.Size(tr, tr), 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, h - br), true));
        if (br > 0)
            fig.Segments.Add(new ArcSegment(new System.Windows.Point(w - br, h), new System.Windows.Size(br, br), 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(bl, h), true));
        if (bl > 0)
            fig.Segments.Add(new ArcSegment(new System.Windows.Point(0, h - bl), new System.Windows.Size(bl, bl), 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(0, tl), true));
        if (tl > 0)
            fig.Segments.Add(new ArcSegment(new System.Windows.Point(tl, 0), new System.Windows.Size(tl, tl), 0, false, SweepDirection.Clockwise, true));

        var geo = new PathGeometry([fig]);
        geo.Freeze();
        return geo;
    }

    private ImageSource? GetThumbOrLoadAsync(string path, int decodeWidth)
    {
        string key = $"{path}|{decodeWidth}";
        if (_loadedThumbs.TryGetValue(key, out var mem))
            return mem;

        _ = Task.Run(async () =>
        {
            var bmp = await WallpaperService.LoadThumbnailAsync(path, decodeWidth);
            if (bmp is null || _isClosing) return;
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_isClosing) return;
                _loadedThumbs[key] = bmp;
                RenderCurrentStyle();
            });
        });
        return null;
    }

    private async Task PreloadVisibleThumbnailsAsync()
    {
        int total = _filteredWallpapers.Count;
        if (total == 0) return;
        bool anyNew = false;

        for (int offset = -4; offset <= 4; offset++)
        {
            int i = ((_selectedIndex + offset) % total + total) % total;
            string p = _filteredWallpapers[i];
            int w = offset == 0 ? 1080 : 480;
            string key = $"{p}|{w}";
            if (_loadedThumbs.ContainsKey(key)) continue;
            var bmp = await WallpaperService.LoadThumbnailAsync(p, w);
            if (bmp is not null)
            {
                _loadedThumbs[key] = bmp;
                anyNew = true;
            }
        }

        if (anyNew && !_isClosing)
            _ = Dispatcher.BeginInvoke(RenderCurrentStyle);
    }

    private void ApplyWallpaper(string path)
    {
        CloseSafely();
        WallpaperTransitionWindow.PlayAndApply(_config, _targetMonitorId, path, _monitors, _onWallpaperApplied);
    }

    private void ToggleFavoritePath(string path)
    {
        if (_config.FavoriteWallpapers.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
            _config.FavoriteWallpapers.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        else
            _config.FavoriteWallpapers.Insert(0, path);

        ConfigManager.Save(_config);
        if (_favoritesOnly)
            ApplyFilter();
    }

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (_filteredWallpapers.Count == 0) return;
        ToggleFavoritePath(_filteredWallpapers[Math.Clamp(_selectedIndex, 0, _filteredWallpapers.Count - 1)]);
        RenderCurrentStyle();
    }

    private void FavFilter_Click(object sender, RoutedEventArgs e)
    {
        _favoritesOnly = !_favoritesOnly;
        ApplyFilter();
        RenderCurrentStyle();
        _ = PreloadVisibleThumbnailsAsync();
    }

    private void CycleStyle_Click(object sender, RoutedEventArgs e)
    {
        var ordered = Enum.GetValues<WallpaperSwitcherStyle>()
            .OrderBy(s => s.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        int idx = Array.IndexOf(ordered, _config.WallpaperSwitcherStyle);
        _config.WallpaperSwitcherStyle = ordered[(idx + 1) % ordered.Length];
        ConfigManager.Save(_config);
        PositionForCurrentStyle();
        RenderCurrentStyle();
        _ = PreloadVisibleThumbnailsAsync();
    }

    private void CycleTransition_Click(object sender, RoutedEventArgs e)
    {
        var ordered = Enum.GetValues<WallpaperTransitionEffect>()
            .OrderBy(t => t.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        int idx = Array.IndexOf(ordered, _config.WallpaperTransitionEffect);
        _config.WallpaperTransitionEffect = ordered[(idx + 1) % ordered.Length];
        ConfigManager.Save(_config);
        RenderCurrentStyle();
        PlayCenterTransitionPreview();
    }

    private void PreviewTransition_Click(object sender, RoutedEventArgs e)
        => PlayCenterTransitionPreview();

    private void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        _suppressDeactivate = true;
        try
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Select Wallpaper Collection Folder",
                SelectedPath = Directory.Exists(_config.WallpaperFolderPath) ? _config.WallpaperFolderPath : string.Empty,
                UseDescriptionForTitle = true
            };
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && Directory.Exists(dlg.SelectedPath))
            {
                _config.WallpaperFolderPath = dlg.SelectedPath;
                ConfigManager.Save(_config);
                _loadedThumbs.Clear();
                ReloadCollection();
                RenderCurrentStyle();
                _ = PreloadVisibleThumbnailsAsync();
            }
        }
        finally
        {
            _suppressDeactivate = false;
            Activate();
            Focus();
        }
    }

    private void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        _suppressDeactivate = true;
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Wallpaper Image",
                Filter = "Image Files (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp"
            };
            if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
                ApplyWallpaper(dlg.FileName);
        }
        finally
        {
            _suppressDeactivate = false;
            if (!_isClosing) { Activate(); Focus(); }
        }
    }

    private void RandomWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (_filteredWallpapers.Count == 0) return;
        int nextIdx = _filteredWallpapers.Count == 1
            ? 0
            : Enumerable.Range(0, _filteredWallpapers.Count)
                .Where(i => i != _selectedIndex)
                .OrderBy(_ => Random.Shared.Next())
                .First();
        _selectedIndex = nextIdx;
        ApplyWallpaper(_filteredWallpapers[nextIdx]);
    }

    private void MoveSelection(int delta)
    {
        if (_filteredWallpapers.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _filteredWallpapers.Count) % _filteredWallpapers.Count;
        RenderCurrentStyle();
        _ = PreloadVisibleThumbnailsAsync();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left:
            case Key.A:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.D:
                MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Enter:
                if (_filteredWallpapers.Count > 0)
                    ApplyWallpaper(_filteredWallpapers[Math.Clamp(_selectedIndex, 0, _filteredWallpapers.Count - 1)]);
                e.Handled = true;
                break;
            case Key.S:
                CycleStyle_Click(sender, e);
                e.Handled = true;
                break;
            case Key.T:
                CycleTransition_Click(sender, e);
                e.Handled = true;
                break;
            case Key.P:
                PlayCenterTransitionPreview();
                e.Handled = true;
                break;
            case Key.V:
                ToggleFavorite_Click(sender, e);
                e.Handled = true;
                break;
            case Key.Q:
                FavFilter_Click(sender, e);
                e.Handled = true;
                break;
            case Key.F:
                PickFolder_Click(sender, e);
                e.Handled = true;
                break;
            case Key.R:
                RandomWallpaper_Click(sender, e);
                e.Handled = true;
                break;
            case Key.Escape:
                CloseSafely();
                e.Handled = true;
                break;
        }
    }

    private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        MoveSelection(e.Delta < 0 ? 1 : -1);
        e.Handled = true;
    }

    private void Backdrop_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == RootGrid || e.OriginalSource == CarouselRoot || e.OriginalSource == FilmstripStage)
            CloseSafely();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!_suppressDeactivate)
            CloseSafely();
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        try
        {
            FilmstripPanel.Children.Clear();
            _loadedThumbs.Clear();
            _centerPrevLayer = null;
            _centerPreviewLayer = null;
            _centerEffectCanvas?.Children.Clear();
            WallpaperService.TrimCaches();
            Close();
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
        }
        catch (InvalidOperationException) { }
    }
}
