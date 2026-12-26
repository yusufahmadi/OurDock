using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OurDock.Models;
using OurDock.Native;

namespace OurDock.Services;

public enum DesktopWallpaperPosition
{
    Center = 0,
    Tile = 1,
    Stretch = 2,
    Fit = 3,
    Fill = 4,
    Span = 5
}

public sealed record MonitorWallpaperInfo(
    uint Index,
    string MonitorId,
    string DisplayName,
    string Resolution,
    string WallpaperPath,
    System.Drawing.Rectangle Bounds = default);

public static class WallpaperService
{
    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        void GetMonitorDevicePathAt(uint monitorIndex, [MarshalAs(UnmanagedType.LPWStr)] out string monitorID);
        void GetMonitorDevicePathCount(out uint count);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out Win32.RECT displayRect);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(DesktopWallpaperPosition position);
        void GetPosition(out DesktopWallpaperPosition position);
        void SetSlideshow(IntPtr items);
        void GetSlideshow(out IntPtr items);
        void SetSlideshowOptions(uint options, uint slideshowTick);
        void GetSlideshowOptions(out uint options, out uint slideshowTick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, int direction);
        void GetStatus(out uint state);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
    }

    [ComImport]
    [Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass { }

    private static IDesktopWallpaper CreateInstance() => (IDesktopWallpaper)new DesktopWallpaperClass();

    public static List<MonitorWallpaperInfo> GetMonitors()
    {
        var list = new List<MonitorWallpaperInfo>();
        try
        {
            var dw = CreateInstance();
            dw.GetMonitorDevicePathCount(out uint count);
            var screens = Screen.AllScreens;

            for (uint i = 0; i < count; i++)
            {
                try
                {
                    dw.GetMonitorDevicePathAt(i, out string monitorId);
                    if (string.IsNullOrWhiteSpace(monitorId)) continue;

                    string res = string.Empty;
                    bool isPrimary = false;
                    var bounds = System.Drawing.Rectangle.Empty;
                    try
                    {
                        dw.GetMonitorRECT(monitorId, out var rect);
                        int w = rect.Right - rect.Left;
                        int h = rect.Bottom - rect.Top;
                        if (w > 0 && h > 0)
                        {
                            res = $"{w}×{h}";
                            bounds = new System.Drawing.Rectangle(rect.Left, rect.Top, w, h);
                        }

                        var matchedScreen = screens.FirstOrDefault(s =>
                            s.Bounds.Left == rect.Left && s.Bounds.Top == rect.Top);
                        if (matchedScreen is not null)
                            isPrimary = matchedScreen.Primary;
                    }
                    catch
                    {
                        // Disconnected/inactive monitor may not have an active RECT
                    }

                    if (string.IsNullOrEmpty(res)) continue;

                    string wp = string.Empty;
                    try { dw.GetWallpaper(monitorId, out wp); } catch { }

                    string label = isPrimary ? $"Display {list.Count + 1} (Primary)" : $"Display {list.Count + 1}";
                    list.Add(new MonitorWallpaperInfo(i, monitorId, label, res, wp ?? string.Empty, bounds));
                }
                catch (Exception ex)
                {
                    LogService.Warn("WallpaperService", $"Failed reading monitor {i}", ex);
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Error("WallpaperService", "GetMonitors failed", ex);
        }
        return list;
    }

    public static DesktopWallpaperPosition GetPosition()
    {
        try
        {
            var dw = CreateInstance();
            dw.GetPosition(out var pos);
            return pos;
        }
        catch
        {
            return DesktopWallpaperPosition.Fill;
        }
    }

    public static bool SetPosition(DesktopWallpaperPosition pos)
    {
        try
        {
            var dw = CreateInstance();
            dw.SetPosition(pos);
            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("WallpaperService", $"SetPosition({pos}) failed", ex);
            return false;
        }
    }

    public static bool SetWallpaper(string? monitorId, string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return false;

        try
        {
            var dw = CreateInstance();
            dw.SetWallpaper(monitorId, imagePath);
            LogService.Info("WallpaperService", $"Wallpaper set ({monitorId ?? "All"}): {imagePath}");
            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("WallpaperService", $"SetWallpaper failed for '{imagePath}'", ex);
            return false;
        }
    }

    private static readonly ConcurrentDictionary<string, ImageSource> ThumbCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp"
    };

    public static MonitorWallpaperInfo? GetMonitorAtCursor(List<MonitorWallpaperInfo>? monitors = null)
    {
        monitors ??= GetMonitors();
        if (monitors.Count == 0) return null;

        var pt = Cursor.Position;
        var matched = monitors.FirstOrDefault(m => !m.Bounds.IsEmpty && m.Bounds.Contains(pt));
        return matched
               ?? monitors.FirstOrDefault(m => m.DisplayName.Contains("Primary", StringComparison.OrdinalIgnoreCase))
               ?? monitors[0];
    }

    public static Screen GetScreenAtCursor()
    {
        var pt = Cursor.Position;
        return Screen.FromPoint(pt);
    }

    public static List<string> ScanFolder(string? folderPath, int limit = 80)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return [];

        try
        {
            return Directory.EnumerateFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f)))
                .Select(f => new FileInfo(f))
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .Take(limit)
                .Select(fi => fi.FullName)
                .ToList();
        }
        catch (Exception ex)
        {
            LogService.Warn("WallpaperService", $"ScanFolder failed for '{folderPath}'", ex);
            return [];
        }
    }

    public static List<string> GetCollection(DockConfig config, int limit = 100)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var f in ScanFolder(config.WallpaperFolderPath, limit))
        {
            if (seen.Add(f))
                result.Add(f);
        }

        foreach (var r in config.RecentWallpapers)
        {
            if (!string.IsNullOrWhiteSpace(r) && File.Exists(r) && seen.Add(r))
                result.Add(r);
        }

        return result.Take(limit).ToList();
    }

    public static void RecordRecent(DockConfig config, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        config.RecentWallpapers.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
        config.RecentWallpapers.Insert(0, path);
        if (config.RecentWallpapers.Count > 12)
            config.RecentWallpapers.RemoveRange(12, config.RecentWallpapers.Count - 12);
    }

    public static bool ApplyAndSync(DockConfig config, string? monitorId, string imagePath)
    {
        if (!SetWallpaper(monitorId, imagePath))
            return false;

        RecordRecent(config, imagePath);
        ConfigManager.Save(config);
        if (config.TintFromWallpaper)
            AccentService.ApplyFromConfig(config);
        return true;
    }

    public static ImageSource? LoadThumbnail(string? imagePath, int decodeWidth = 160)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return null;

        bool useCache = decodeWidth <= 640;
        string cacheKey = $"{imagePath}|{decodeWidth}";
        if (useCache && ThumbCache.TryGetValue(cacheKey, out var cached))
            return cached;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(imagePath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();

            if (useCache)
            {
                if (ThumbCache.Count >= 48)
                    ThumbCache.Clear();
                ThumbCache[cacheKey] = bmp;
            }
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static void TrimCaches()
    {
        ThumbCache.Clear();
    }

    public static Task<ImageSource?> LoadThumbnailAsync(string? imagePath, int decodeWidth = 420)
        => Task.Run(() => LoadThumbnail(imagePath, decodeWidth));

    public static System.Windows.Media.Color? GetDominantColorFromPrimaryWallpaper()
    {
        try
        {
            var monitors = GetMonitors();
            var primary = monitors.FirstOrDefault(m => m.DisplayName.Contains("Primary", StringComparison.OrdinalIgnoreCase))
                          ?? monitors.FirstOrDefault();
            if (primary is null || string.IsNullOrWhiteSpace(primary.WallpaperPath) || !File.Exists(primary.WallpaperPath))
                return null;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 24;
            bmp.DecodePixelHeight = 24;
            bmp.UriSource = new Uri(primary.WallpaperPath, UriKind.Absolute);
            bmp.EndInit();

            var converted = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth;
            int h = converted.PixelHeight;
            byte[] pixels = new byte[w * h * 4];
            converted.CopyPixels(pixels, w * 4, 0);

            double sumR = 0, sumG = 0, sumB = 0, weightSum = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];

                int max = Math.Max(r, Math.Max(g, b));
                int min = Math.Min(r, Math.Min(g, b));
                double sat = max == 0 ? 0 : (max - min) / (double)max;
                double lum = (r * 0.299 + g * 0.587 + b * 0.114) / 255.0;
                if (lum < 0.12 || lum > 0.92) continue;

                double weight = 0.2 + sat * 2.0;
                sumR += r * weight;
                sumG += g * weight;
                sumB += b * weight;
                weightSum += weight;
            }

            if (weightSum <= 0) return null;

            byte avgR = (byte)Math.Clamp((int)Math.Round(sumR / weightSum), 40, 245);
            byte avgG = (byte)Math.Clamp((int)Math.Round(sumG / weightSum), 40, 245);
            byte avgB = (byte)Math.Clamp((int)Math.Round(sumB / weightSum), 40, 245);
            return System.Windows.Media.Color.FromRgb(avgR, avgG, avgB);
        }
        catch
        {
            return null;
        }
    }
}
