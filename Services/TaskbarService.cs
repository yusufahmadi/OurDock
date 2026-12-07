using System.Text;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public static class TaskbarService
{
    private static Win32.RECT? _savedPrimaryWorkArea;

    public static void SetTaskbarVisible(bool visible, int topBarReservePx = 0)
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

        if (!visible)
        {
            if (_savedPrimaryWorkArea is null)
            {
                var current = new Win32.RECT();
                if (Win32.SystemParametersInfo(Win32.SPI_GETWORKAREA, 0, ref current, 0))
                    _savedPrimaryWorkArea = current;
            }

            var primary = Screen.PrimaryScreen;
            if (primary is not null)
            {
                var b = primary.Bounds;
                var newWorkArea = new Win32.RECT
                {
                    Left = b.Left,
                    Top = b.Top + Math.Max(0, topBarReservePx),
                    Right = b.Right,
                    Bottom = b.Bottom
                };
                Win32.SystemParametersInfo(Win32.SPI_SETWORKAREA, 0, ref newWorkArea, Win32.SPIF_SENDCHANGE);
            }
        }
        else if (_savedPrimaryWorkArea.HasValue)
        {
            var restore = _savedPrimaryWorkArea.Value;
            Win32.SystemParametersInfo(Win32.SPI_SETWORKAREA, 0, ref restore, Win32.SPIF_SENDCHANGE);
            _savedPrimaryWorkArea = null;
        }
    }
}
