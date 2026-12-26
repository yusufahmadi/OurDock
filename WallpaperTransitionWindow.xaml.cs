using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Services;

namespace OurDock;

public partial class WallpaperTransitionWindow : Window
{
    private readonly WallpaperTransitionEffect _effect;

    private WallpaperTransitionWindow(
        System.Drawing.Rectangle bounds,
        ImageSource? oldImg,
        ImageSource newImg,
        WallpaperTransitionEffect effect)
    {
        InitializeComponent();
        _effect = effect;

        var dpi = GetDpiScale();
        Left = bounds.Left * dpi.X;
        Top = bounds.Top * dpi.Y;
        Width = Math.Max(100, bounds.Width * dpi.X);
        Height = Math.Max(100, bounds.Height * dpi.Y);

        if (oldImg is not null)
            OldImage.Source = oldImg;
        NewImage.Source = newImg;
    }

    private static (double X, double Y) GetDpiScale()
    {
        try
        {
            var src = PresentationSource.FromVisual(System.Windows.Application.Current.MainWindow);
            if (src?.CompositionTarget is not null)
                return (src.CompositionTarget.TransformFromDevice.M11, src.CompositionTarget.TransformFromDevice.M22);
        }
        catch { }
        return (1.0, 1.0);
    }

    public static void PlayAndApply(
        DockConfig config,
        string? targetMonitorId,
        string newImagePath,
        List<MonitorWallpaperInfo> monitors,
        Action? onApplied = null)
    {
        var effect = WallpaperTransitionAnimator.ResolveEffect(config.WallpaperTransitionEffect);
        var targetMonitors = targetMonitorId is null
            ? monitors
            : monitors.Where(m => string.Equals(m.MonitorId, targetMonitorId, StringComparison.OrdinalIgnoreCase)).ToList();

        int maxMonW = targetMonitors.Count > 0 ? targetMonitors.Max(m => m.Bounds.Width) : 1920;
        int decodeW = Math.Clamp(maxMonW, 1920, 2560);
        var newImg = WallpaperService.LoadThumbnail(newImagePath, decodeW);
        if (newImg is null || targetMonitors.Count == 0)
        {
            if (WallpaperService.ApplyAndSync(config, targetMonitorId, newImagePath))
                onApplied?.Invoke();
            return;
        }

        foreach (var mon in targetMonitors)
        {
            if (mon.Bounds.IsEmpty) continue;
            var oldImg = !string.IsNullOrWhiteSpace(mon.WallpaperPath)
                ? WallpaperService.LoadThumbnail(mon.WallpaperPath, decodeW)
                : null;
            var win = new WallpaperTransitionWindow(mon.Bounds, oldImg, newImg, effect);
            win.Show();
            win.RunAnimation();
        }

        // Delay applying the actual Windows wallpaper slightly so WallpaperTransitionWindow
        // paints OldImage on screen first and never flashes the new wallpaper early.
        var applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        applyTimer.Tick += (_, _) =>
        {
            applyTimer.Stop();
            if (WallpaperService.ApplyAndSync(config, targetMonitorId, newImagePath))
                onApplied?.Invoke();
        };
        applyTimer.Start();
    }

    private void RunAnimation()
    {
        int totalMs = WallpaperTransitionAnimator.Run(
            NewLayer, NewScale, NewSkew, NewTranslate, EffectCanvas, Width, Height, _effect, OldImage);

        var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(totalMs) };
        closeTimer.Tick += (_, _) =>
        {
            closeTimer.Stop();
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120));
            fadeOut.Completed += (_, _) =>
            {
                try
                {
                    WallpaperTransitionAnimator.Reset(NewLayer, NewScale, NewSkew, NewTranslate, EffectCanvas);
                    OldImage.Source = null;
                    NewImage.Source = null;
                    Close();
                }
                catch { }
            };
            Root.BeginAnimation(OpacityProperty, fadeOut);
        };
        closeTimer.Start();
    }
}
