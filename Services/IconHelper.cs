using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OurDock.Native;

namespace OurDock.Services;

public static class IconHelper
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object ShellIconLock = new();

    public static ImageSource? GetIconForExecutable(string? exePath, IntPtr hWnd = default)
    {
        if (!string.IsNullOrWhiteSpace(exePath) && Cache.TryGetValue(exePath, out var cached) && cached is not null)
        {
            return cached;
        }

        ImageSource? icon = null;

        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            icon = ExtractFromFile(exePath);
        }

        if (icon is null && hWnd != IntPtr.Zero)
        {
            icon = ExtractFromWindow(hWnd);
        }

        if (icon is not null && !string.IsNullOrWhiteSpace(exePath))
        {
            Cache[exePath] = icon;
        }

        return icon;
    }

    public static ImageSource? GetIconForPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        bool isDir = Directory.Exists(path);
        string cacheKey = isDir ? path : $"ext:{Path.GetExtension(path)}";
        if (Cache.TryGetValue(cacheKey, out var cached) && cached is not null)
            return cached;

        if (!isDir && !File.Exists(path))
            return null;

        try
        {
            var shfi = new Win32.SHFILEINFO();
            uint flags = Win32.SHGFI_ICON | Win32.SHGFI_LARGEICON;
            IntPtr res;
            lock (ShellIconLock)
            {
                res = Win32.SHGetFileInfo(
                    path,
                    0,
                    ref shfi,
                    (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.SHFILEINFO>(),
                    flags);
            }

            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
                return null;

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(
                    shfi.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                Cache[cacheKey] = source;
                return source;
            }
            finally
            {
                Win32.DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    public static ImageSource? LoadCustomImage(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return null;

        try
        {
            var ext = Path.GetExtension(imagePath);
            if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase))
                return ExtractFromFile(imagePath);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
            bitmap.DecodePixelWidth = 128;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    public static ImageSource CreateDefaultWindowsStartIcon()
    {
        var group = new DrawingGroup();
        var topLeftBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x4F, 0xC3, 0xFF));
        var topRightBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3B, 0xB2, 0xFA));
        var bottomLeftBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x28, 0x99, 0xEE));
        var bottomRightBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x16, 0x82, 0xE0));

        group.Children.Add(new GeometryDrawing(topLeftBrush, null, new RectangleGeometry(new Rect(0, 0, 14, 14), 2, 2)));
        group.Children.Add(new GeometryDrawing(topRightBrush, null, new RectangleGeometry(new Rect(16, 0, 14, 14), 2, 2)));
        group.Children.Add(new GeometryDrawing(bottomLeftBrush, null, new RectangleGeometry(new Rect(0, 16, 14, 14), 2, 2)));
        group.Children.Add(new GeometryDrawing(bottomRightBrush, null, new RectangleGeometry(new Rect(16, 16, 14, 14), 2, 2)));

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    public static Icon? LoadRoundedTrayIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
                return new Icon(path, 32, 32);

            using var src = Image.FromFile(path);
            using var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                using var gp = new System.Drawing.Drawing2D.GraphicsPath();
                int r = 7;
                int d = r * 2;
                gp.AddArc(1, 1, d, d, 180, 90);
                gp.AddArc(30 - d, 1, d, d, 270, 90);
                gp.AddArc(30 - d, 30 - d, d, d, 0, 90);
                gp.AddArc(1, 30 - d, d, d, 90, 90);
                gp.CloseFigure();

                g.SetClip(gp);
                g.DrawImage(src, 0, 0, 32, 32);
                g.ResetClip();
            }

            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using var tempIcon = Icon.FromHandle(hIcon);
                return (Icon)tempIcon.Clone();
            }
            finally
            {
                Win32.DestroyIcon(hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractFromFile(string path)
    {
        try
        {
            using var sysIcon = Icon.ExtractAssociatedIcon(path);
            if (sysIcon is null) return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                sysIcon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractFromWindow(IntPtr hWnd)
    {
        try
        {
            Win32.SendMessageTimeout(hWnd, Win32.WM_GETICON, (IntPtr)Win32.ICON_BIG, IntPtr.Zero, 0x0002, 100, out var hIcon);
            if (hIcon == IntPtr.Zero)
            {
                hIcon = Win32.GetClassLongPtr(hWnd, Win32.GCLP_HICON);
            }
            if (hIcon == IntPtr.Zero)
            {
                Win32.SendMessageTimeout(hWnd, Win32.WM_GETICON, (IntPtr)Win32.ICON_SMALL2, IntPtr.Zero, 0x0002, 100, out hIcon);
            }
            if (hIcon == IntPtr.Zero) return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }
}
