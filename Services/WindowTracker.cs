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
    bool IsMinimized = false);

public static class WindowTracker
{
    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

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

            string exePath = GetProcessImagePath(pid);
            string procName = string.IsNullOrWhiteSpace(exePath)
                ? title
                : Path.GetFileNameWithoutExtension(exePath);

            if (string.Equals(procName, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(procName, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(procName, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string friendlyName = string.IsNullOrWhiteSpace(exePath)
                ? title
                : AppNameHelper.GetFriendlyName(exePath, procName);

            results.Add(new RunningWindowInfo(
                Handle: hWnd,
                Title: title,
                ExecutablePath: exePath,
                ProcessName: friendlyName,
                IsForeground: hWnd == foreground,
                IsMinimized: Win32.IsIconic(hWnd)));

            return true;
        }, IntPtr.Zero);

        return results;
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

    private static string GetProcessImagePath(uint pid)
    {
        IntPtr hProcess = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero)
            return string.Empty;

        try
        {
            var sb = new StringBuilder(512);
            int size = sb.Capacity;
            if (Win32.QueryFullProcessImageName(hProcess, 0, sb, ref size))
                return sb.ToString();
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

    private static string GetWindowTitle(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        _ = Win32.GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    private static string GetWindowClass(IntPtr hWnd)
    {
        var sb = new StringBuilder(128);
        _ = Win32.GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }
}
