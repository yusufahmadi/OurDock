using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OurDock.Native;

namespace OurDock.Services;

public static class RecycleBinService
{
    private static ImageSource? _emptyIcon;
    private static ImageSource? _fullIcon;

    public static bool IsEmpty()
    {
        try
        {
            var info = new Win32.SHQUERYRBINFO
            {
                cbSize = Marshal.SizeOf<Win32.SHQUERYRBINFO>()
            };
            if (Win32.SHQueryRecycleBin(null, ref info) == 0)
                return info.i64NumItems == 0;
        }
        catch
        {
            // Ignore query failures
        }
        return true;
    }

    public static ImageSource? GetIcon(bool isEmpty)
    {
        if (isEmpty && _emptyIcon is not null) return _emptyIcon;
        if (!isEmpty && _fullIcon is not null) return _fullIcon;

        uint siid = isEmpty ? Win32.SIID_RECYCLER : Win32.SIID_RECYCLERFULL;
        var sii = new Win32.SHSTOCKICONINFO
        {
            cbSize = (uint)Marshal.SizeOf<Win32.SHSTOCKICONINFO>()
        };

        if (Win32.SHGetStockIconInfo(siid, Win32.SHGSI_ICON | Win32.SHGSI_LARGEICON, ref sii) != 0 ||
            sii.hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                sii.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));
            source.Freeze();

            if (isEmpty) _emptyIcon = source;
            else _fullIcon = source;

            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            Win32.DestroyIcon(sii.hIcon);
        }
    }

    public static void Open()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "shell:RecycleBinFolder",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore launch failures
        }
    }

    public static void Empty(IntPtr ownerHwnd)
    {
        try
        {
            // Shows native Windows confirmation & progress UI
            Win32.SHEmptyRecycleBin(ownerHwnd, null, 0);
        }
        catch
        {
            // Ignore shell errors
        }
    }
}
