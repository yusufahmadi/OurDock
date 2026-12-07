using System.Text;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public enum WindowSnapLayout
{
    LeftHalf,
    RightHalf,
    CenterLarge,
    Maximize
}

public static class WindowTilingService
{
    private static readonly uint CurrentPid = (uint)Environment.ProcessId;

    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd"
    };

    public static IntPtr GetEligibleForegroundWindow()
    {
        var fg = Win32.GetForegroundWindow();
        if (!IsEligibleTarget(fg))
            return IntPtr.Zero;
        return fg;
    }

    public static bool IsEligibleTarget(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd) || !Win32.IsWindowVisible(hWnd))
            return false;

        Win32.GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == 0 || pid == CurrentPid)
            return false;

        var sb = new StringBuilder(128);
        Win32.GetClassName(hWnd, sb, sb.Capacity);
        if (ShellClasses.Contains(sb.ToString()))
            return false;

        return true;
    }

    public static bool SnapWindow(IntPtr hWnd, WindowSnapLayout layout)
    {
        if (!IsEligibleTarget(hWnd))
            return false;

        if (layout == WindowSnapLayout.Maximize)
        {
            Win32.ShowWindow(hWnd, Win32.SW_MAXIMIZE);
            Win32.SetForegroundWindow(hWnd);
            return true;
        }

        if (Win32.IsIconic(hWnd) || Win32.IsZoomed(hWnd))
            Win32.ShowWindow(hWnd, Win32.SW_RESTORE);

        var wa = Screen.FromHandle(hWnd).WorkingArea;
        var (x, y, w, h) = layout switch
        {
            WindowSnapLayout.LeftHalf => (wa.Left, wa.Top, wa.Width / 2, wa.Height),
            WindowSnapLayout.RightHalf => (wa.Left + wa.Width / 2, wa.Top, wa.Width - (wa.Width / 2), wa.Height),
            WindowSnapLayout.CenterLarge => (
                wa.Left + (wa.Width - (int)(wa.Width * 0.76)) / 2,
                wa.Top + (wa.Height - (int)(wa.Height * 0.84)) / 2,
                (int)(wa.Width * 0.76),
                (int)(wa.Height * 0.84)),
            _ => (wa.Left, wa.Top, wa.Width, wa.Height)
        };

        Win32.SetWindowPos(
            hWnd,
            IntPtr.Zero,
            x,
            y,
            Math.Max(200, w),
            Math.Max(150, h),
            Win32.SWP_NOZORDER | Win32.SWP_SHOWWINDOW);
        Win32.SetForegroundWindow(hWnd);
        return true;
    }
}
