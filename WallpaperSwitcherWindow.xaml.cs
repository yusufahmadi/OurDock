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
        FilmstripStage.Height = Math.Round(272 * _cardScale);
    }

    private void RenderCurrentStyle()
    {
        BuildMonitorPills(CarouselMonitorPills);

        bool favActive = _favoritesOnly;
        var favBg = favActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        CarouselFavFilterBtn.Background = favBg;

        string styleLabel = _config.WallpaperSwitcherStyle.ToString();
        string transLabel = _config.WallpaperTransitionEffect.ToString();
        CarouselStyleBtn.Content = $"Style: {styleLabel}";
        CarouselTransitionBtn.Content = $"Transition: {transLabel}";
        HintsText.Text = $"← → browse   ·   Enter set   ·   T transition: {transLabel}   ·   P preview   ·   S style: {styleLabel}   ·   V fav   ·   Q favs   ·   F folder   ·   R random   ·   Esc close";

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
            CarouselMetaText.Text = _favoritesOnly ? "No favorite wallpapers" : "No wallpapers found";
            CarouselFavStarText.Text = "☆";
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
                WallpaperSwitcherStyle.Deck => CreateStyledCard(wpPath, idx, offset, isCenter, isActive, 14, offset * 3.5, Math.Abs(offset) * 8, -28),
                WallpaperSwitcherStyle.Liquid => CreateStyledCard(wpPath, idx, offset, isCenter, isActive, 28, 0, 0, 8),
                WallpaperSwitcherStyle.Orbit => CreateStyledCard(wpPath, idx, offset, isCenter, isActive, 16, offset * 2.0, offset * offset * 11, 4),
                WallpaperSwitcherStyle.Strip => CreateStripCard(wpPath, idx, offset, isCenter, isActive),
                _ => CreateCoverflowCard(wpPath, idx, offset, isCenter, isActive)
            });
        }

        string currentPath = _filteredWallpapers[_selectedIndex];
        bool isFav = _config.FavoriteWallpapers.Any(f => string.Equals(f, currentPath, StringComparison.OrdinalIgnoreCase));
        bool isCurrentActive = string.Equals(currentPath, activeWp, StringComparison.OrdinalIgnoreCase);
        CarouselFavStarText.Text = isFav ? "★" : "☆";
        CarouselFavStarText.Foreground = isFav
            ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
            : new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));

        string fileName = Path.GetFileName(currentPath);
        string activeTag = isCurrentActive ? "  ·  ACTIVE" : string.Empty;
        CarouselMetaText.Text = $"{fileName}   ·   {_selectedIndex + 1} / {_filteredWallpapers.Count}{activeTag}";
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

    private UIElement CreateStyledCard(
        string path, int index, int offset, bool isCenter, bool isActive,
        double cornerRadius, double angleDeg, double yShift, double overlapMargin)
    {
        double w = Math.Round((isCenter ? 430 : Math.Abs(offset) switch { 1 => 152, 2 => 118, _ => 92 }) * _cardScale);
        double h = Math.Round((isCenter ? 242 : Math.Abs(offset) switch { 1 => 206, 2 => 176, _ => 148 }) * _cardScale);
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
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.80, 2 => 0.58, _ => 0.38 },
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)),
            BorderBrush = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(isCenter ? 2.2 : 1.0)
        };
        System.Windows.Controls.Panel.SetZIndex(card, isCenter ? 10 : 5 - Math.Abs(offset));

        var host = new Grid { ClipToBounds = true };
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
            _config.WallpaperTransitionEffect);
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
        var host = new Grid { ClipToBounds = true };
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
        double w = Math.Round((isCenter ? 430 : Math.Abs(offset) switch { 1 => 152, 2 => 118, _ => 92 }) * _cardScale);
        double h = Math.Round((isCenter ? 244 : Math.Abs(offset) switch { 1 => 204, 2 => 172, _ => 144 }) * _cardScale);

        var card = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(offset == -3 ? 0 : 6, 0, 0, 0),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            Opacity = isCenter ? 1.0 : Math.Abs(offset) switch { 1 => 0.78, 2 => 0.56, _ => 0.36 },
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28)),
            BorderBrush = isCenter
                ? (isActive ? AccentService.PrimaryBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)))
                : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(isCenter ? 2.2 : 1.0)
        };

        var host = new Grid { ClipToBounds = true };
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
        int count = Enum.GetValues<WallpaperSwitcherStyle>().Length;
        _config.WallpaperSwitcherStyle = (WallpaperSwitcherStyle)(((int)_config.WallpaperSwitcherStyle + 1) % count);
        ConfigManager.Save(_config);
        PositionForCurrentStyle();
        RenderCurrentStyle();
        _ = PreloadVisibleThumbnailsAsync();
    }

    private void CycleTransition_Click(object sender, RoutedEventArgs e)
    {
        int count = Enum.GetValues<WallpaperTransitionEffect>().Length;
        _config.WallpaperTransitionEffect = (WallpaperTransitionEffect)(((int)_config.WallpaperTransitionEffect + 1) % count);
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
        try { Close(); } catch (InvalidOperationException) { }
    }
}
