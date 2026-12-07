using System.Text;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public static class TaskbarService
{
    private static readonly Dictionary<string, Win32.RECT> SavedWorkAreas = new(StringComparer.OrdinalIgnoreCase);

    public static void SetTaskbarVisible(bool visible, int topBarReservePx = 0)
    {
        int cmd = visible ? Win32.SW_SHOW : Win32.SW_HIDE;

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero)
            Win32.ShowWindow(primaryTray, cmd);

        // Also show/hide all secondary monitor taskbars
        Win32.EnumWindows((hWnd, _) =>
        {
            var sb = new StringBuilder(64);
            _ = Win32.GetClassName(hWnd, sb, sb.Capacity);
            if (string.Equals(sb.ToString(), "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
            {
                Win32.ShowWindow(hWnd, cmd);
            }
            return true;
        }, IntPtr.Zero);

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
        }
        else if (SavedWorkAreas.Count > 0)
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
}
