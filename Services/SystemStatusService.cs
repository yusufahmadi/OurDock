using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using OurDock.Native;

namespace OurDock.Services;

public sealed record SystemStatusSnapshot(
    int CpuPercent,
    int RamPercent,
    int? BatteryPercent,
    bool IsCharging);

public sealed class SystemStatusService
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasPrevCpu;

    public SystemStatusSnapshot Sample()
    {
        int cpu = SampleCpuPercent();
        int ram = SampleRamPercent();
        var (battery, charging) = SampleBattery();
        return new SystemStatusSnapshot(cpu, ram, battery, charging);
    }

    private int SampleCpuPercent()
    {
        if (!Win32.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = ToUInt64(idleFt);
        ulong kernel = ToUInt64(kernelFt);
        ulong user = ToUInt64(userFt);

        if (!_hasPrevCpu)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasPrevCpu = true;
            return 0;
        }

        ulong idleDiff = idle - _prevIdle;
        ulong totalDiff = (kernel - _prevKernel) + (user - _prevUser);

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        if (totalDiff == 0) return 0;
        double usage = (1.0 - (double)idleDiff / totalDiff) * 100.0;
        return Math.Clamp((int)Math.Round(usage), 0, 100);
    }

    private static int SampleRamPercent()
    {
        var mem = new Win32.MEMORYSTATUSEX
        {
            dwLength = (uint)Marshal.SizeOf<Win32.MEMORYSTATUSEX>()
        };
        if (Win32.GlobalMemoryStatusEx(ref mem))
            return Math.Clamp((int)mem.dwMemoryLoad, 0, 100);
        return 0;
    }

    private static (int? Percent, bool Charging) SampleBattery()
    {
        try
        {
            var status = SystemInformation.PowerStatus;
            if ((status.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0)
                return (null, false);

            int pct = Math.Clamp((int)Math.Round(status.BatteryLifePercent * 100f), 0, 100);
            bool charging = status.PowerLineStatus == PowerLineStatus.Online;
            return (pct, charging);
        }
        catch
        {
            return (null, false);
        }
    }

    public static string GetForegroundAppName(IntPtr ourDockHwnd, IntPtr topBarHwnd)
    {
        var fg = Win32.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == ourDockHwnd || fg == topBarHwnd)
            return "Desktop";

        var root = Win32.GetAncestor(fg, Win32.GA_ROOT);
        if (root != IntPtr.Zero)
            fg = root;

        Win32.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId)
            return "Desktop";

        IntPtr hProc = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(512);
                int size = sb.Capacity;
                if (Win32.QueryFullProcessImageName(hProc, 0, sb, ref size))
                {
                    var exePath = sb.ToString();
                    var name = AppNameHelper.GetFriendlyName(exePath);
                    if (string.Equals(name, "Windows Explorer", StringComparison.OrdinalIgnoreCase))
                        return "Finder";
                    return name;
                }
            }
            finally
            {
                Win32.CloseHandle(hProc);
            }
        }

        return "Desktop";
    }

    public static void SendMediaKey(byte vk)
    {
        Win32.keybd_event(vk, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(vk, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static ulong ToUInt64(Win32.FILETIME ft)
        => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
}
