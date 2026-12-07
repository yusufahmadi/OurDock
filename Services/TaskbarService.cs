using System.Text;
using OurDock.Native;

namespace OurDock.Services;

public static class TaskbarService
{
    public static void SetTaskbarVisible(bool visible)
    {
        int cmd = visible ? Win32.SW_SHOW : Win32.SW_HIDE;

        var primaryTray = Win32.FindWindow("Shell_TrayWnd", null);
        if (primaryTray != IntPtr.Zero)
            Win32.ShowWindow(primaryTray, cmd);

        // Also show/hide secondary monitor taskbars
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
    }
}
