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
        bool isGenericHost = !string.IsNullOrWhiteSpace(exePath) &&
            exePath.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

        if (!isGenericHost && !string.IsNullOrWhiteSpace(exePath) &&
            Cache.TryGetValue(exePath, out var cached) && cached is not null)
        {
            return cached;
        }

        string? hwndCacheKey = hWnd != IntPtr.Zero ? $"hwnd:{hWnd}" : null;
        if (hwndCacheKey is not null && Cache.TryGetValue(hwndCacheKey, out var cachedHwnd) && cachedHwnd is not null)
        {
            return cachedHwnd;
        }

        ImageSource? icon = null;

        // 1. If we have a live window handle, prefer AUMID (shell:AppsFolder) for UWP/Store/PWA apps
        if (hWnd != IntPtr.Zero)
        {
            icon = GetIconFromAppUserModelId(hWnd);
            if (icon is not null)
            {
                Cache[hwndCacheKey!] = icon;
                if (!isGenericHost && !string.IsNullOrWhiteSpace(exePath))
                    Cache[exePath] = icon;
                return icon;
            }
        }

        // 2. For normal Win32 executables that actually contain an embedded icon resource, extract from file
        if (!isGenericHost && !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath) && HasEmbeddedIcon(exePath))
        {
            icon = ExtractFromFile(exePath);
        }

        // 3. Fallback to window HICON (WM_GETICON / GCLP_HICON / child CoreWindow)
        if (icon is null && hWnd != IntPtr.Zero)
        {
            icon = ExtractFromWindow(hWnd);
        }

        // 4. Last-resort shell/associated icon for non-host executables without embedded resources
        if (icon is null && !isGenericHost && !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            icon = ExtractFromFile(exePath);
        }

        if (Cache.Count > 256)
        {
            foreach (var key in Cache.Keys)
            {
                if (key.StartsWith("hwnd:", StringComparison.Ordinal) &&
                    long.TryParse(key.AsSpan(5), out long rawHwnd) &&
                    !Win32.IsWindow((IntPtr)rawHwnd))
                {
                    Cache.TryRemove(key, out _);
                }
            }
        }

        if (icon is not null)
        {
            if (hwndCacheKey is not null)
                Cache[hwndCacheKey] = icon;
            if (!isGenericHost && !string.IsNullOrWhiteSpace(exePath))
                Cache[exePath] = icon;
        }

        return icon;
    }

    public static bool HasEmbeddedIcon(string exePath)
    {
        try
        {
            return Win32.ExtractIconEx(exePath, -1, null, null, 0) > 0;
        }
        catch
        {
            return false;
        }
    }

    private static ImageSource? GetIconFromAppUserModelId(IntPtr hWnd)
    {
        try
        {
            var propStoreGuid = typeof(Win32.IPropertyStore).GUID;
            if (Win32.SHGetPropertyStoreForWindow(hWnd, ref propStoreGuid, out var store) != 0 || store is null)
                return null;

            string? aumid = null;
            try
            {
                var key = Win32.PKEY_AppUserModel_ID;
                if (store.GetValue(ref key, out var pv) == 0)
                {
                    try
                    {
                        if (pv.vt == 31 && pv.ptr1 != IntPtr.Zero) // VT_LPWSTR
                            aumid = System.Runtime.InteropServices.Marshal.PtrToStringUni(pv.ptr1);
                    }
                    finally
                    {
                        Win32.PropVariantClear(ref pv);
                    }
                }
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(store);
            }

            if (string.IsNullOrWhiteSpace(aumid))
                return null;

            string aumidCacheKey = $"aumid:{aumid}";
            if (Cache.TryGetValue(aumidCacheKey, out var cached) && cached is not null)
                return cached;

            var source = GetShellItemImage($"shell:AppsFolder\\{aumid}", 128);
            if (source is not null)
                Cache[aumidCacheKey] = source;
            return source;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? GetShellItemImage(string parsingName, int size = 128)
    {
        try
        {
            var factoryGuid = typeof(Win32.IShellItemImageFactory).GUID;
            if (Win32.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref factoryGuid, out var factory) != 0 || factory is null)
                return null;

            try
            {
                int hr = factory.GetImage(
                    new Win32.SIZE { cx = size, cy = size },
                    Win32.SIIGBF.SIIGBF_ICONONLY,
                    out IntPtr hBitmap);

                if (hr != 0 || hBitmap == IntPtr.Zero)
                    return null;

                try
                {
                    var source = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally
                {
                    Win32.DeleteObject(hBitmap);
                }
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            return null;
        }
    }

    public static ImageSource? GetIconForShellApp(string? shellParsingName)
    {
        if (string.IsNullOrWhiteSpace(shellParsingName))
            return null;

        string cacheKey = $"shell:{shellParsingName}";
        if (Cache.TryGetValue(cacheKey, out var cached) && cached is not null)
            return cached;

        var icon = GetShellItemImage(shellParsingName, 96);
        if (icon is not null)
            Cache[cacheKey] = icon;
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

        var hdIcon = GetShellItemImage(path, 128);
        if (hdIcon is not null)
        {
            Cache[cacheKey] = hdIcon;
            return hdIcon;
        }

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
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
        {
            try
            {
                var hIcons = new IntPtr[1];
                var iconIds = new uint[1];
                uint count = Win32.PrivateExtractIcons(path, 0, 96, 96, hIcons, iconIds, 1, 0);
                if (count > 0 && hIcons[0] != IntPtr.Zero)
                {
                    try
                    {
                        var source = Imaging.CreateBitmapSourceFromHIcon(
                            hIcons[0],
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        source.Freeze();
                        return source;
                    }
                    finally
                    {
                        Win32.DestroyIcon(hIcons[0]);
                    }
                }
            }
            catch
            {
                // Fall back to shell item image
            }
        }

        var hdIcon = GetShellItemImage(path, 96);
        if (hdIcon is not null)
            return hdIcon;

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
            IntPtr hIcon = QueryWindowHIcon(hWnd);
            if (hIcon == IntPtr.Zero)
            {
                Win32.EnumChildWindows(hWnd, (child, _) =>
                {
                    IntPtr childIcon = QueryWindowHIcon(child);
                    if (childIcon != IntPtr.Zero)
                    {
                        hIcon = childIcon;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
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

    private static IntPtr QueryWindowHIcon(IntPtr hWnd)
    {
        Win32.SendMessageTimeout(hWnd, Win32.WM_GETICON, (IntPtr)Win32.ICON_BIG, IntPtr.Zero, 0x0002, 100, out var hIcon);
        if (hIcon == IntPtr.Zero)
            hIcon = Win32.GetClassLongPtr(hWnd, Win32.GCLP_HICON);
        if (hIcon == IntPtr.Zero)
            Win32.SendMessageTimeout(hWnd, Win32.WM_GETICON, (IntPtr)Win32.ICON_SMALL2, IntPtr.Zero, 0x0002, 100, out hIcon);
        if (hIcon == IntPtr.Zero)
            Win32.SendMessageTimeout(hWnd, Win32.WM_GETICON, (IntPtr)Win32.ICON_SMALL, IntPtr.Zero, 0x0002, 100, out hIcon);
        if (hIcon == IntPtr.Zero)
            hIcon = Win32.GetClassLongPtr(hWnd, Win32.GCLP_HICONSM);
        return hIcon;
    }
}
