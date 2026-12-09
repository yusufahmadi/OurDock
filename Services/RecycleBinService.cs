using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OurDock.Native;

namespace OurDock.Services;

public static class RecycleBinService
{
    private static ImageSource? _emptyIcon;
    private static ImageSource? _fullIcon;
    private static DateTime _lastLaunchUtc = DateTime.MinValue;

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

    public static void Open() => Open(null);

    public static void Open(Screen? targetScreen)
    {
        try
        {
            IntPtr existing = FindExistingRecycleBinWindow();
            if (existing != IntPtr.Zero)
            {
                if (targetScreen is not null)
                    WindowTracker.MoveWindowToScreen(existing, targetScreen);

                if (Win32.IsIconic(existing))
                    Win32.ShowWindow(existing, Win32.SW_RESTORE);
                else
                    Win32.ShowWindow(existing, Win32.SW_SHOW);

                Win32.SetForegroundWindow(existing);
                return;
            }

            if ((DateTime.UtcNow - _lastLaunchUtc).TotalMilliseconds < 900)
                return;
            _lastLaunchUtc = DateTime.UtcNow;

            HashSet<IntPtr>? existingExplorers = targetScreen is not null
                ? GetExplorerWindowHandles()
                : null;

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "shell:RecycleBinFolder",
                UseShellExecute = true
            });

            if (targetScreen is not null && existingExplorers is not null)
            {
                _ = Task.Run(async () =>
                {
                    for (int i = 0; i < 35; i++)
                    {
                        await Task.Delay(40);
                        IntPtr target = FindNewOrForegroundExplorer(existingExplorers);
                        if (target != IntPtr.Zero)
                        {
                            WindowTracker.MoveWindowToScreen(target, targetScreen);
                            return;
                        }
                    }
                });
            }
        }
        catch
        {
            // Ignore launch failures
        }
    }

    private static IntPtr FindExistingRecycleBinWindow()
    {
        IntPtr found = IntPtr.Zero;
        Win32.EnumWindows((hWnd, _) =>
        {
            if (!Win32.IsWindowVisible(hWnd))
                return true;

            if (!string.Equals(WindowTracker.GetWindowClass(hWnd), "CabinetWClass", StringComparison.Ordinal))
                return true;

            string title = WindowTracker.GetWindowTitle(hWnd);
            bool isRecycleBin = title.Contains("Recycle Bin", StringComparison.OrdinalIgnoreCase) ||
                                title.Contains("Tempat Sampah", StringComparison.OrdinalIgnoreCase);
            if (!isRecycleBin)
                return true;

            found = hWnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static HashSet<IntPtr> GetExplorerWindowHandles()
    {
        var handles = new HashSet<IntPtr>();
        Win32.EnumWindows((hWnd, _) =>
        {
            if (Win32.IsWindowVisible(hWnd) &&
                string.Equals(WindowTracker.GetWindowClass(hWnd), "CabinetWClass", StringComparison.Ordinal))
            {
                handles.Add(hWnd);
            }
            return true;
        }, IntPtr.Zero);
        return handles;
    }

    private static IntPtr FindNewOrForegroundExplorer(HashSet<IntPtr> existing)
    {
        IntPtr found = IntPtr.Zero;
        Win32.EnumWindows((hWnd, _) =>
        {
            if (!Win32.IsWindowVisible(hWnd))
                return true;

            if (!string.Equals(WindowTracker.GetWindowClass(hWnd), "CabinetWClass", StringComparison.Ordinal))
                return true;

            if (!existing.Contains(hWnd))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (found != IntPtr.Zero)
            return found;

        var fg = Win32.GetForegroundWindow();
        if (fg != IntPtr.Zero &&
            string.Equals(WindowTracker.GetWindowClass(fg), "CabinetWClass", StringComparison.Ordinal))
        {
            return fg;
        }

        return IntPtr.Zero;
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
