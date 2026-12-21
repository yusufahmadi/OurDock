using System.IO;
using System.Text;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public sealed record RunningWindowInfo(
    IntPtr Handle,
    string Title,
    string ExecutablePath,
    string ProcessName,
    bool IsForeground,
    bool IsMinimized = false,
    string ScreenDeviceName = "");

public static class WindowTracker
{
    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;
    private static readonly Dictionary<uint, string> PidExeCache = [];
    private static readonly Dictionary<IntPtr, string> UwpFrameExeCache = [];
    private static readonly object CacheLock = new();

    [ThreadStatic]
    private static StringBuilder? _titleBuffer;
    [ThreadStatic]
    private static StringBuilder? _classBuffer;
    [ThreadStatic]
    private static StringBuilder? _pathBuffer;

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "Windows.UI.Core.CoreWindow"
    };

    public static List<RunningWindowInfo> GetRunningWindows()
    {
        var results = new List<RunningWindowInfo>();
        var seenPids = new HashSet<uint>();
        var seenFrames = new HashSet<IntPtr>();
        var foreground = Win32.GetForegroundWindow();

        Win32.EnumWindows((hWnd, _) =>
        {
            if (!IsEligibleTaskbarWindow(hWnd))
                return true;

            Win32.GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0 || pid == CurrentProcessId)
                return true;

            var title = GetWindowTitle(hWnd);
            if (string.IsNullOrWhiteSpace(title))
                return true;

            seenPids.Add(pid);
            string exePath = GetProcessImagePath(pid);
            string procName = string.IsNullOrWhiteSpace(exePath)
                ? title
                : Path.GetFileNameWithoutExtension(exePath);

            if (string.Equals(procName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                seenFrames.Add(hWnd);
                string? uwpExe;
                lock (CacheLock)
                {
                    if (!UwpFrameExeCache.TryGetValue(hWnd, out uwpExe))
                    {
                        uwpExe = ResolveApplicationFrameChildExe(hWnd, pid);
                        if (!string.IsNullOrWhiteSpace(uwpExe))
                            UwpFrameExeCache[hWnd] = uwpExe;
                    }
                }
                if (!string.IsNullOrWhiteSpace(uwpExe))
                {
                    exePath = uwpExe;
                    procName = Path.GetFileNameWithoutExtension(exePath);
                }
            }

            if (string.Equals(procName, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(procName, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(procName, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string friendlyName = string.IsNullOrWhiteSpace(exePath)
                ? title
                : AppNameHelper.GetFriendlyName(exePath, procName);

            string screenDevice = Screen.FromHandle(hWnd).DeviceName;

            results.Add(new RunningWindowInfo(
                Handle: hWnd,
                Title: title,
                ExecutablePath: exePath,
                ProcessName: friendlyName,
                IsForeground: hWnd == foreground,
                IsMinimized: Win32.IsIconic(hWnd),
                ScreenDeviceName: screenDevice));

            return true;
        }, IntPtr.Zero);

        lock (CacheLock)
        {
            if (PidExeCache.Count > 128)
            {
                var stalePids = PidExeCache.Keys.Where(p => !seenPids.Contains(p)).ToList();
                foreach (var p in stalePids)
                    PidExeCache.Remove(p);
            }
            if (UwpFrameExeCache.Count > 64)
            {
                var staleFrames = UwpFrameExeCache.Keys.Where(f => !seenFrames.Contains(f)).ToList();
                foreach (var f in staleFrames)
                    UwpFrameExeCache.Remove(f);
            }
        }

        return results;
    }

    public static List<RunningWindowInfo> FilterWindowsForScreen(
        IReadOnlyList<RunningWindowInfo> windows,
        Models.MultiDisplayMode displayMode,
        Models.MultiDisplayAppsMode appsMode,
        string targetScreenDeviceName,
        bool isPrimaryDock)
    {
        if (displayMode == Models.MultiDisplayMode.PrimaryOnly ||
            appsMode == Models.MultiDisplayAppsMode.AllTaskbars)
        {
            return windows as List<RunningWindowInfo> ?? [.. windows];
        }

        if (appsMode == Models.MultiDisplayAppsMode.MainAndWhereWindowIsOpen && isPrimaryDock)
        {
            return windows as List<RunningWindowInfo> ?? [.. windows];
        }

        return windows
            .Where(w => string.IsNullOrEmpty(w.ScreenDeviceName) ||
                        string.Equals(w.ScreenDeviceName, targetScreenDeviceName, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static string? ResolveApplicationFrameChildExe(IntPtr frameHwnd, uint hostPid)
    {
        string? resolved = null;
        Win32.EnumChildWindows(frameHwnd, (child, _) =>
        {
            Win32.GetWindowThreadProcessId(child, out uint childPid);
            if (childPid != 0 && childPid != hostPid)
            {
                string path = GetProcessImagePath(childPid);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    resolved = path;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return resolved;
    }

    public static Screen GetActiveScreen()
    {
        if (Win32.GetCursorPos(out var pt))
        {
            return Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
        }

        var fg = Win32.GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            return Screen.FromHandle(fg);
        }

        return Screen.PrimaryScreen ?? Screen.AllScreens[0];
    }

    public static bool ShouldAutoHide(
        IntPtr ourDockHandle,
        Models.AutoHideMode mode,
        Models.DockPosition position,
        Screen targetScreen)
    {
        if (mode == Models.AutoHideMode.Never)
            return false;

        if (mode == Models.AutoHideMode.Always)
            return !IsCursorNearDockEdge(position, targetScreen);

        var fg = Win32.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == ourDockHandle)
            return false;

        // Resolve root owner window so child/video controls still match
        var root = Win32.GetAncestor(fg, Win32.GA_ROOT);
        if (root != IntPtr.Zero)
            fg = root;

        var cls = GetWindowClass(fg);
        if (IgnoredClasses.Contains(cls))
            return false;

        // Only auto-hide this dock if the foreground window is on this dock's monitor
        var fgScreen = Screen.FromHandle(fg);
        if (!string.Equals(fgScreen.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (mode == Models.AutoHideMode.FullscreenOrMaximized && Win32.IsZoomed(fg))
            return !IsCursorNearDockEdge(position, targetScreen);

        if (!Win32.GetWindowRect(fg, out var rect))
            return false;

        var bounds = targetScreen.Bounds;
        const int tolerance = 2;

        bool isFullscreen =
            rect.Left <= bounds.Left + tolerance &&
            rect.Top <= bounds.Top + tolerance &&
            rect.Right >= bounds.Right - tolerance &&
            rect.Bottom >= bounds.Bottom - tolerance;

        if (!isFullscreen)
            return false;

        return !IsCursorNearDockEdge(position, targetScreen);
    }

    public static bool IsCursorNearDockEdge(Models.DockPosition position, Screen screen)
    {
        if (!Win32.GetCursorPos(out var pt))
            return false;

        var b = screen.Bounds;
        if (pt.X < b.Left || pt.X > b.Right || pt.Y < b.Top || pt.Y > b.Bottom)
            return false;

        const int edgeThreshold = 6;
        return position switch
        {
            Models.DockPosition.Bottom => pt.Y >= b.Bottom - edgeThreshold,
            Models.DockPosition.Top => pt.Y <= b.Top + edgeThreshold,
            Models.DockPosition.Left => pt.X <= b.Left + edgeThreshold,
            Models.DockPosition.Right => pt.X >= b.Right - edgeThreshold,
            _ => false
        };
    }

    public static void ActivateOrToggleWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;

        var fg = Win32.GetForegroundWindow();
        if (Win32.IsIconic(hWnd))
        {
            Win32.ShowWindow(hWnd, Win32.SW_RESTORE);
            Win32.SetForegroundWindow(hWnd);
        }
        else if (fg == hWnd)
        {
            Win32.ShowWindow(hWnd, Win32.SW_MINIMIZE);
        }
        else
        {
            Win32.ShowWindow(hWnd, Win32.SW_SHOW);
            Win32.SetForegroundWindow(hWnd);
        }
    }

    public static void FocusWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        if (Win32.IsIconic(hWnd))
            Win32.ShowWindow(hWnd, Win32.SW_RESTORE);
        else
            Win32.ShowWindow(hWnd, Win32.SW_SHOW);
        Win32.SetForegroundWindow(hWnd);
    }

    public static int GetScreenIndex(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return 0;
        var screens = Screen.AllScreens;
        var cur = Screen.FromHandle(hWnd);
        for (int i = 0; i < screens.Length; i++)
        {
            if (string.Equals(screens[i].DeviceName, cur.DeviceName, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return 0;
    }

    public static void MoveWindowToNextScreen(IntPtr hWnd, int direction = 1, bool focusAfterMove = true)
    {
        var screens = Screen.AllScreens;
        if (screens.Length <= 1 || hWnd == IntPtr.Zero) return;
        int curIdx = GetScreenIndex(hWnd);
        int nextIdx = ((curIdx + direction) % screens.Length + screens.Length) % screens.Length;
        MoveWindowToScreen(hWnd, screens[nextIdx], alignBottom: false, focusAfterMove: focusAfterMove);
    }

    public static void MoveWindowToScreen(IntPtr hWnd, Screen targetScreen, bool alignBottom = false, bool focusAfterMove = false)
    {
        if (hWnd == IntPtr.Zero) return;

        var currentScreen = Screen.FromHandle(hWnd);
        if (string.Equals(currentScreen.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            if (focusAfterMove) FocusWindow(hWnd);
            return;
        }

        bool wasMaximized = Win32.IsZoomed(hWnd);
        if (wasMaximized || Win32.IsIconic(hWnd))
            Win32.ShowWindow(hWnd, Win32.SW_RESTORE);

        if (!Win32.GetWindowRect(hWnd, out var rect))
            return;

        var wa = targetScreen.WorkingArea;
        int w = Math.Min(Math.Max(200, rect.Right - rect.Left), wa.Width);
        int h = Math.Min(Math.Max(200, rect.Bottom - rect.Top), wa.Height);
        int x = wa.Left + (wa.Width - w) / 2;
        int y = alignBottom
            ? Math.Max(wa.Top, wa.Bottom - h - 12)
            : wa.Top + (wa.Height - h) / 2;

        Win32.SetWindowPos(hWnd, IntPtr.Zero, x, y, w, h, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

        if (wasMaximized)
            Win32.ShowWindow(hWnd, Win32.SW_MAXIMIZE);

        if (focusAfterMove)
            FocusWindow(hWnd);
    }

    private static string GetProcessImagePath(uint pid)
    {
        lock (CacheLock)
        {
            if (PidExeCache.TryGetValue(pid, out var cached))
                return cached;
        }

        IntPtr hProcess = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero)
            return string.Empty;

        try
        {
            var sb = _pathBuffer ??= new StringBuilder(512);
            sb.Clear();
            int size = sb.Capacity;
            if (Win32.QueryFullProcessImageName(hProcess, 0, sb, ref size))
            {
                string path = sb.ToString();
                lock (CacheLock)
                    PidExeCache[pid] = path;
                return path;
            }
            return string.Empty;
        }
        finally
        {
            Win32.CloseHandle(hProcess);
        }
    }

    private static bool IsEligibleTaskbarWindow(IntPtr hWnd)
    {
        if (!Win32.IsWindowVisible(hWnd))
            return false;

        if (Win32.GetWindow(hWnd, Win32.GW_OWNER) != IntPtr.Zero)
            return false;

        int exStyle = Win32.GetWindowLong(hWnd, Win32.GWL_EXSTYLE);
        if ((exStyle & Win32.WS_EX_TOOLWINDOW) != 0 && (exStyle & Win32.WS_EX_APPWINDOW) == 0)
            return false;

        if (Win32.DwmGetWindowAttribute(hWnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        var className = GetWindowClass(hWnd);
        if (IgnoredClasses.Contains(className))
            return false;

        return true;
    }

    public static string GetWindowTitle(IntPtr hWnd)
    {
        var sb = _titleBuffer ??= new StringBuilder(256);
        sb.Clear();
        _ = Win32.GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    public static string GetWindowClass(IntPtr hWnd)
    {
        var sb = _classBuffer ??= new StringBuilder(128);
        sb.Clear();
        _ = Win32.GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }
}
