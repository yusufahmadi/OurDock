using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using Microsoft.Win32;
using OurDock.Native;

namespace OurDock.Services;

public sealed record SystemStatusSnapshot(
    int CpuPercent,
    int RamPercent,
    int? BatteryPercent,
    bool IsCharging);

public sealed record DiskDriveInfo(
    string Name,
    double UsedGb,
    double TotalGb,
    int UsedPercent);

public sealed record DetailedSystemSnapshot(
    int CpuPercent,
    string CpuName,
    int RamPercent,
    double RamUsedGb,
    double RamTotalGb,
    int? GpuPercent,
    string GpuName,
    List<DiskDriveInfo> Drives,
    int? DiskActivePercent,
    string NetworkLabel,
    string NetworkDownSpeed,
    string NetworkUpSpeed,
    bool NetworkConnected);

public sealed class SystemStatusService
{
    private static string? _cachedCpuName;
    private static string? _cachedGpuName;
    private static int? _cachedGpuPercent;
    private static DateTime _lastGpuPollUtc = DateTime.MinValue;
    private static int? _cachedDiskActive;
    private static DateTime _lastDiskPollUtc = DateTime.MinValue;
    private static List<TopProcessEntry> _cachedTopProcs = [];
    private static bool _cachedTopProcsSortByCpu;
    private static DateTime _lastTopProcsPollUtc = DateTime.MinValue;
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

    public DetailedSystemSnapshot SampleDetailed()
    {
        int cpu = SampleCpuPercent();
        var (ramPct, ramUsedGb, ramTotalGb) = SampleRamDetailed();
        int? gpuPct = SampleGpuPercent();
        int? diskActive = SampleDiskActivePercent();
        var drives = SampleDrives();
        var (netLabel, netDown, netUp, netConn) = NetworkStatusService.GetLatestSpeeds();

        return new DetailedSystemSnapshot(
            CpuPercent: cpu,
            CpuName: GetCpuName(),
            RamPercent: ramPct,
            RamUsedGb: ramUsedGb,
            RamTotalGb: ramTotalGb,
            GpuPercent: gpuPct,
            GpuName: GetGpuName(),
            Drives: drives,
            DiskActivePercent: diskActive,
            NetworkLabel: netLabel,
            NetworkDownSpeed: netDown,
            NetworkUpSpeed: netUp,
            NetworkConnected: netConn);
    }

    public static System.Windows.Media.Color GetUsageColor(int percent) => percent switch
    {
        >= 80 => System.Windows.Media.Color.FromRgb(0xF8, 0x71, 0x71), // Red
        >= 50 => System.Windows.Media.Color.FromRgb(0xFA, 0xCC, 0x15), // Yellow
        _ => System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99)      // Green
    };

    public static Geometry BuildDonutArcGeometry(double size, double strokeThickness, int percent)
    {
        double clamped = Math.Clamp(percent, 0, 100);
        if (clamped <= 0)
            return Geometry.Empty;

        double cx = size / 2.0;
        double cy = size / 2.0;
        double r = Math.Max(1.0, (size - strokeThickness) / 2.0);

        if (clamped >= 99.5)
        {
            var full = new EllipseGeometry(new System.Windows.Point(cx, cy), r, r);
            full.Freeze();
            return full;
        }

        double angleRad = (clamped / 100.0) * 2.0 * Math.PI;
        double startX = cx;
        double startY = cy - r;
        double endX = cx + r * Math.Sin(angleRad);
        double endY = cy - r * Math.Cos(angleRad);
        bool isLargeArc = clamped > 50.0;

        var fig = new PathFigure { StartPoint = new System.Windows.Point(startX, startY), IsClosed = false };
        fig.Segments.Add(new ArcSegment(
            new System.Windows.Point(endX, endY),
            new System.Windows.Size(r, r),
            0,
            isLargeArc,
            SweepDirection.Clockwise,
            true));

        var geom = new PathGeometry();
        geom.Figures.Add(fig);
        geom.Freeze();
        return geom;
    }

    private static (int Percent, double UsedGb, double TotalGb) SampleRamDetailed()
    {
        var mem = new Win32.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Win32.MEMORYSTATUSEX>() };
        if (Win32.GlobalMemoryStatusEx(ref mem))
        {
            const double gb = 1024.0 * 1024.0 * 1024.0;
            double total = mem.ullTotalPhys / gb;
            double avail = mem.ullAvailPhys / gb;
            return (Math.Clamp((int)mem.dwMemoryLoad, 0, 100), Math.Max(0, total - avail), total);
        }
        return (0, 0, 0);
    }

    private static List<DiskDriveInfo> SampleDrives()
    {
        var list = new List<DiskDriveInfo>();
        try
        {
            const double gb = 1024.0 * 1024.0 * 1024.0;
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed || d.TotalSize <= 0)
                    continue;
                double total = d.TotalSize / gb;
                double used = (d.TotalSize - d.TotalFreeSpace) / gb;
                int pct = Math.Clamp((int)Math.Round(used / total * 100.0), 0, 100);
                list.Add(new DiskDriveInfo(d.Name.TrimEnd('\\'), used, total, pct));
                if (list.Count >= 3) break;
            }
        }
        catch
        {
            // Ignore drive enumeration failures
        }
        return list;
    }

    private static string GetCpuName()
    {
        if (_cachedCpuName is not null) return _cachedCpuName;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = key?.GetValue("ProcessorNameString")?.ToString()?.Trim();
            _cachedCpuName = string.IsNullOrWhiteSpace(name) ? $"{Environment.ProcessorCount} Cores" : name;
        }
        catch
        {
            _cachedCpuName = $"{Environment.ProcessorCount} Cores";
        }
        return _cachedCpuName;
    }

    private static string GetGpuName()
    {
        if (_cachedGpuName is not null) return _cachedGpuName;
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            using var results = searcher.Get();
            foreach (var obj in results)
            {
                using (obj)
                {
                    var name = obj["Name"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        _cachedGpuName = name;
                        return _cachedGpuName;
                    }
                }
            }
        }
        catch
        {
            // Fallback below
        }
        _cachedGpuName = "GPU";
        return _cachedGpuName;
    }

    private static int? SampleGpuPercent()
    {
        if ((DateTime.UtcNow - _lastGpuPollUtc).TotalSeconds < 2.5)
            return _cachedGpuPercent;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine");
            using var results = searcher.Get();
            double maxUtil = 0;
            bool any = false;
            foreach (var obj in results)
            {
                using (obj)
                {
                    any = true;
                    if (double.TryParse(obj["UtilizationPercentage"]?.ToString(), out double val))
                        maxUtil = Math.Max(maxUtil, val);
                }
            }
            _cachedGpuPercent = any ? Math.Clamp((int)Math.Round(maxUtil), 0, 100) : null;
        }
        catch
        {
            _cachedGpuPercent = null;
        }
        _lastGpuPollUtc = DateTime.UtcNow;
        return _cachedGpuPercent;
    }

    private static int? SampleDiskActivePercent()
    {
        if ((DateTime.UtcNow - _lastDiskPollUtc).TotalSeconds < 2.5)
            return _cachedDiskActive;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PercentDiskTime FROM Win32_PerfFormattedData_PerfDisk_LogicalDisk WHERE Name='_Total'");
            using var results = searcher.Get();
            foreach (var obj in results)
            {
                using (obj)
                {
                    if (double.TryParse(obj["PercentDiskTime"]?.ToString(), out double val))
                    {
                        _cachedDiskActive = Math.Clamp((int)Math.Round(val), 0, 100);
                        _lastDiskPollUtc = DateTime.UtcNow;
                        return _cachedDiskActive;
                    }
                }
            }
        }
        catch
        {
            // Ignore
        }
        _cachedDiskActive = null;
        _lastDiskPollUtc = DateTime.UtcNow;
        return null;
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
            bool charging = status.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            return (pct, charging);
        }
        catch
        {
            return (null, false);
        }
    }

    public static string GetForegroundAppName(IntPtr ourDockHwnd, IntPtr topBarHwnd)
        => GetForegroundAppInfo(ourDockHwnd, topBarHwnd).AppName;

    private static readonly HashSet<string> IgnoredShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "SearchUI",
        "TextInputHost",
        "LockApp",
        "ShellHost"
    };

    private static (string AppName, string ExePath, IntPtr Hwnd) _lastExternalApp = ("Desktop", string.Empty, IntPtr.Zero);

    public static (string AppName, string ExePath, IntPtr Hwnd) GetForegroundAppInfo(IntPtr ourDockHwnd, IntPtr topBarHwnd)
    {
        var fg = Win32.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == ourDockHwnd || fg == topBarHwnd)
        {
            if (_lastExternalApp.Hwnd != IntPtr.Zero && Win32.IsWindow(_lastExternalApp.Hwnd) && !Win32.IsIconic(_lastExternalApp.Hwnd))
                return _lastExternalApp;
            return ("Desktop", string.Empty, IntPtr.Zero);
        }

        var root = Win32.GetAncestor(fg, Win32.GA_ROOT);
        if (root != IntPtr.Zero)
            fg = root;

        Win32.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId)
        {
            if (_lastExternalApp.Hwnd != IntPtr.Zero && Win32.IsWindow(_lastExternalApp.Hwnd) && !Win32.IsIconic(_lastExternalApp.Hwnd))
                return _lastExternalApp;
            return ("Desktop", string.Empty, IntPtr.Zero);
        }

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
                    var procName = Path.GetFileNameWithoutExtension(exePath);
                    if (IgnoredShellProcesses.Contains(procName))
                    {
                        _lastExternalApp = ("Desktop", string.Empty, IntPtr.Zero);
                        return _lastExternalApp;
                    }

                    if (string.Equals(procName, "explorer", StringComparison.OrdinalIgnoreCase))
                    {
                        string cls = WindowTracker.GetWindowClass(fg);
                        bool isExplorerWindow =
                            string.Equals(cls, "CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(cls, "ExploreWClass", StringComparison.OrdinalIgnoreCase);
                        if (!isExplorerWindow)
                        {
                            _lastExternalApp = ("Desktop", string.Empty, IntPtr.Zero);
                            return _lastExternalApp;
                        }
                        _lastExternalApp = ("File Explorer", exePath, fg);
                        return _lastExternalApp;
                    }

                    var name = AppNameHelper.GetFriendlyName(exePath);
                    if (string.Equals(name, "Windows Explorer", StringComparison.OrdinalIgnoreCase))
                        name = "File Explorer";
                    _lastExternalApp = (name, exePath, fg);
                    return _lastExternalApp;
                }
            }
            finally
            {
                Win32.CloseHandle(hProc);
            }
        }

        return ("Desktop", string.Empty, IntPtr.Zero);
    }

    public static void SendMediaKey(byte vk)
    {
        Win32.keybd_event(vk, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(vk, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static ulong ToUInt64(Win32.FILETIME ft)
        => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    public sealed record TopProcessEntry(string Name, int CpuPercent, double MemoryMb);

    private static readonly object TopProcsLock = new();
    private static readonly Dictionary<int, (TimeSpan Cpu, DateTime Stamp)> ProcCpuPrev = [];

    public static List<TopProcessEntry> GetTopProcesses(bool sortByCpu, int count = 5)
    {
        lock (TopProcsLock)
        {
            if (_cachedTopProcsSortByCpu == sortByCpu &&
                _cachedTopProcs.Count > 0 &&
                (DateTime.UtcNow - _lastTopProcsPollUtc).TotalSeconds < 2.5)
            {
                return _cachedTopProcs;
            }

            var list = new List<TopProcessEntry>();
            var seenPids = new HashSet<int>();
            var now = DateTime.UtcNow;
            int cores = Math.Max(1, Environment.ProcessorCount);

            try
            {
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    try
                    {
                        if (p.Id <= 4) continue;
                        if (string.Equals(p.ProcessName, "Memory Compression", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.ProcessName, "Registry", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.ProcessName, "Secure System", StringComparison.OrdinalIgnoreCase))
                            continue;
                        seenPids.Add(p.Id);
                        double memMb = p.WorkingSet64 / (1024.0 * 1024.0);
                        int cpuPct = 0;

                        try
                        {
                            var totalCpu = p.TotalProcessorTime;
                            if (ProcCpuPrev.TryGetValue(p.Id, out var prev))
                            {
                                double elapsedMs = (now - prev.Stamp).TotalMilliseconds;
                                if (elapsedMs > 50)
                                {
                                    double cpuMs = (totalCpu - prev.Cpu).TotalMilliseconds;
                                    cpuPct = Math.Clamp((int)Math.Round((cpuMs / (elapsedMs * cores)) * 100.0), 0, 100);
                                }
                            }
                            ProcCpuPrev[p.Id] = (totalCpu, now);
                        }
                        catch
                        {
                            // Protected process CPU time unavailable
                        }

                        list.Add(new TopProcessEntry(p.ProcessName, cpuPct, memMb));
                    }
                    catch
                    {
                        // Ignore exited processes
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch
            {
                // Ignore enumeration errors
            }

            var stalePids = new List<int>();
            foreach (int pid in ProcCpuPrev.Keys)
            {
                if (!seenPids.Contains(pid))
                    stalePids.Add(pid);
            }
            foreach (int stalePid in stalePids)
                ProcCpuPrev.Remove(stalePid);

            var result = (sortByCpu
                    ? list.OrderByDescending(x => x.CpuPercent).ThenByDescending(x => x.MemoryMb)
                    : list.OrderByDescending(x => x.MemoryMb))
                .Take(count)
                .ToList();
            _cachedTopProcs = result;
            _cachedTopProcsSortByCpu = sortByCpu;
            _lastTopProcsPollUtc = DateTime.UtcNow;
            return result;
        }
    }

    public static async Task<int?> PingAsync(string host = "1.1.1.1")
    {
        try
        {
            using var ping = new System.Net.NetworkInformation.Ping();
            var reply = await ping.SendPingAsync(host, 800);
            if (reply.Status == System.Net.NetworkInformation.IPStatus.Success)
                return (int)reply.RoundtripTime;
        }
        catch
        {
            // Offline or ICMP blocked
        }
        return null;
    }
}
