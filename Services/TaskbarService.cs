using System.IO;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public static class TaskbarService
{
    private static readonly Dictionary<string, Win32.RECT> SavedWorkAreas = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _peekUntil = DateTime.MinValue;

    public static bool IsPeekingTray { get; private set; }

    public static void ToggleTrayPeek()
    {
        if (IsPeekingTray)
        {
            IsPeekingTray = false;
            ApplyTaskbarVisibility(visible: false);
            return;
        }

        IsPeekingTray = true;
        _peekUntil = DateTime.UtcNow.AddSeconds(7.0);
        ApplyTaskbarVisibility(visible: true);

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero)
            Win32.SetForegroundWindow(primaryTray);
    }

    public static void SetTaskbarVisible(bool visible, int topBarReservePx = 0)
    {
        IsPeekingTray = false;

        if (!visible)
        {
            foreach (var screen in Screen.AllScreens)
            {
                if (!SavedWorkAreas.ContainsKey(screen.DeviceName))
                {
                    var wa = screen.WorkingArea;
                    SavedWorkAreas[screen.DeviceName] = new Win32.RECT
                    {
                        Left = wa.Left,
                        Top = wa.Top,
                        Right = wa.Right,
                        Bottom = wa.Bottom
                    };
                }

                var b = screen.Bounds;
                var newWorkArea = new Win32.RECT
                {
                    Left = b.Left,
                    Top = b.Top + Math.Max(0, topBarReservePx),
                    Right = b.Right,
                    Bottom = b.Bottom
                };
                Win32.SystemParametersInfo(Win32.SPI_SETWORKAREA, 0, ref newWorkArea, Win32.SPIF_SENDCHANGE);
                RefreshMaximizedWindows(screen);
            }

            // Hide AFTER SPI_SETWORKAREA because SPIF_SENDCHANGE causes Explorer to re-show secondary taskbars
            ApplyTaskbarVisibility(visible: false);
        }
        else
        {
            ApplyTaskbarVisibility(visible: true);

            if (SavedWorkAreas.Count > 0)
            {
                foreach (var screen in Screen.AllScreens)
                {
                    if (SavedWorkAreas.TryGetValue(screen.DeviceName, out var restore))
                    {
                        Win32.SystemParametersInfo(Win32.SPI_SETWORKAREA, 0, ref restore, Win32.SPIF_SENDCHANGE);
                        RefreshMaximizedWindows(screen);
                    }
                }
                SavedWorkAreas.Clear();
            }
        }
    }

    public static void EnsureTaskbarsHidden()
    {
        if (IsPeekingTray)
        {
            if (IsCursorOverAnyTaskbarOrOverflow())
            {
                _peekUntil = DateTime.UtcNow.AddSeconds(2.5);
                return;
            }

            if (DateTime.UtcNow < _peekUntil)
                return;

            IsPeekingTray = false;
        }

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero && Win32.IsWindowVisible(primaryTray))
            Win32.ShowWindow(primaryTray, Win32.SW_HIDE);

        IntPtr secondary = IntPtr.Zero;
        while ((secondary = Win32.FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
        {
            if (Win32.IsWindowVisible(secondary))
                Win32.ShowWindow(secondary, Win32.SW_HIDE);
        }
    }

    private static bool IsCursorOverAnyTaskbarOrOverflow()
    {
        if (!Win32.GetCursorPos(out var pt))
            return false;

        var overflow = Win32.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
        if (overflow != IntPtr.Zero && Win32.IsWindowVisible(overflow))
            return true;

        var legacyOverflow = Win32.FindWindow("NotifyIconOverflowWindow", null);
        if (legacyOverflow != IntPtr.Zero && Win32.IsWindowVisible(legacyOverflow))
            return true;

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero && Win32.GetWindowRect(primaryTray, out var r))
        {
            if (pt.X >= r.Left && pt.X <= r.Right && pt.Y >= r.Top && pt.Y <= r.Bottom)
                return true;
        }

        return false;
    }

    private static void ApplyTaskbarVisibility(bool visible)
    {
        int cmd = visible ? Win32.SW_SHOW : Win32.SW_HIDE;

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero)
            Win32.ShowWindow(primaryTray, cmd);

        IntPtr secondary = IntPtr.Zero;
        while ((secondary = Win32.FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
        {
            Win32.ShowWindow(secondary, cmd);
        }
    }

    private static void RefreshMaximizedWindows(Screen targetScreen)
    {
        var fg = Win32.GetForegroundWindow();
        Win32.EnumWindows((hWnd, _) =>
        {
            if (!Win32.IsWindowVisible(hWnd) || !Win32.IsZoomed(hWnd))
                return true;

            var s = Screen.FromHandle(hWnd);
            if (!string.Equals(s.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                return true;

            Win32.ShowWindow(hWnd, Win32.SW_SHOWNOACTIVATE);
            Win32.ShowWindow(hWnd, Win32.SW_MAXIMIZE);
            return true;
        }, IntPtr.Zero);

        if (fg != IntPtr.Zero)
            Win32.SetForegroundWindow(fg);
    }

    public static List<Models.PinnedAppConfig> GetTaskbarPinnedApps()
    {
        var result = new List<Models.PinnedAppConfig>();
        try
        {
            string taskBarDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar");

            if (!Directory.Exists(taskBarDir))
                return result;

            var files = Directory.EnumerateFiles(taskBarDir, "*.lnk", SearchOption.TopDirectoryOnly).ToList();
            var orderMap = GetTaskbarOrderOffsets(files);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var lnk in files
                         .OrderBy(f => orderMap.TryGetValue(f, out int pos) ? pos : int.MaxValue)
                         .ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var (targetPath, args, name) = ShortcutResolver.Resolve(lnk);
                if (string.IsNullOrWhiteSpace(targetPath))
                    continue;

                if (targetPath.EndsWith("OurDock.exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                string dedupKey = $"{targetPath}|{args}";
                if (!seen.Add(dedupKey))
                    continue;

                result.Add(new Models.PinnedAppConfig
                {
                    Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(lnk) : name,
                    ExecutablePath = targetPath,
                    Arguments = args
                });
            }
        }
        catch
        {
            // Ignore restricted folder access errors
        }
        return result;
    }

    private static Dictionary<string, int> GetTaskbarOrderOffsets(List<string> files)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
            if (key?.GetValue("Favorites") is not byte[] bytes || bytes.Length < 4)
                return map;

            string evenText = System.Text.Encoding.Unicode.GetString(bytes, 0, bytes.Length & ~1);
            string oddText = bytes.Length > 2
                ? System.Text.Encoding.Unicode.GetString(bytes, 1, (bytes.Length - 1) & ~1)
                : string.Empty;

            foreach (var file in files)
            {
                string fileName = Path.GetFileName(file);
                int idxEven = evenText.IndexOf(fileName, StringComparison.OrdinalIgnoreCase);
                int idxOdd = oddText.IndexOf(fileName, StringComparison.OrdinalIgnoreCase);

                int byteOffset = int.MaxValue;
                if (idxEven >= 0) byteOffset = Math.Min(byteOffset, idxEven * 2);
                if (idxOdd >= 0) byteOffset = Math.Min(byteOffset, idxOdd * 2 + 1);

                if (byteOffset < int.MaxValue)
                    map[file] = byteOffset;
            }
        }
        catch
        {
            // Fallback to alphabetical order if registry read fails
        }
        return map;
    }
}
