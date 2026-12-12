using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using OurDock.Native;

namespace OurDock.Services;

public sealed record PowerPlanInfo(string Guid, string Name, bool IsActive);

public sealed record BatteryDetailSnapshot(
    bool HasBattery,
    int Percent,
    bool IsCharging,
    int RemainingSeconds,
    List<PowerPlanInfo> Plans);

public static class PowerService
{
    private static readonly object PlansLock = new();
    private static List<PowerPlanInfo>? _cachedPlans;
    private static DateTime _lastPlansPollUtc = DateTime.MinValue;
    private static readonly Regex PowerPlanRegex = new(
        @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s+\(([^)]+)\)(\s*\*?)",
        RegexOptions.Compiled);

    public static bool IsOnBatteryOrEnergySaver()
    {
        try
        {
            var status = System.Windows.Forms.SystemInformation.PowerStatus;
            bool hasBattery = (status.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0;
            return hasBattery && status.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
        }
        catch
        {
            return false;
        }
    }

    public static BatteryDetailSnapshot GetBatteryDetail(bool forceRefreshPlans = false)
    {
        bool hasBattery = false;
        int pct = 100;
        bool charging = true;
        int remaining = -1;

        try
        {
            var status = System.Windows.Forms.SystemInformation.PowerStatus;
            hasBattery = (status.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0;
            pct = Math.Clamp((int)Math.Round(status.BatteryLifePercent * 100f), 0, 100);
            charging = status.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            remaining = status.BatteryLifeRemaining;
        }
        catch
        {
            // Fallback defaults
        }

        return new BatteryDetailSnapshot(hasBattery, pct, charging, remaining, GetPowerPlans(forceRefreshPlans));
    }

    private static List<PowerPlanInfo> GetPowerPlans(bool forceRefresh)
    {
        lock (PlansLock)
        {
            if (!forceRefresh && _cachedPlans is not null &&
                (DateTime.UtcNow - _lastPlansPollUtc).TotalSeconds < 30)
            {
                return _cachedPlans;
            }
        }

        var plans = new List<PowerPlanInfo>();
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powercfg",
                Arguments = "/list",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return plans;

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(1000);

            foreach (Match m in PowerPlanRegex.Matches(output))
            {
                string guid = m.Groups[1].Value;
                string name = m.Groups[2].Value.Trim();
                bool active = m.Groups[3].Value.Contains('*');
                plans.Add(new PowerPlanInfo(guid, name, active));
            }
        }
        catch
        {
            // Ignore powercfg errors
        }

        lock (PlansLock)
        {
            _cachedPlans = plans;
            _lastPlansPollUtc = DateTime.UtcNow;
        }
        return plans;
    }

    public static bool SetPowerPlan(string guid)
    {
        if (string.IsNullOrWhiteSpace(guid)) return false;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powercfg",
                Arguments = $"/setactive {guid}",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(1000);
            bool ok = proc?.ExitCode == 0;
            if (ok)
            {
                lock (PlansLock)
                    _lastPlansPollUtc = DateTime.MinValue;
            }
            return ok;
        }
        catch
        {
            return false;
        }
    }
    public static void LockScreen()
    {
        try
        {
            Win32.LockWorkStation();
        }
        catch
        {
            // Ignore lock errors
        }
    }

    public static void Sleep()
    {
        try
        {
            System.Windows.Forms.Application.SetSuspendState(
                System.Windows.Forms.PowerState.Suspend,
                force: false,
                disableWakeEvent: false);
        }
        catch
        {
            // Ignore sleep errors
        }
    }

    public static void SignOut()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to sign out of Windows now?",
            "Sign Out",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/l");
    }

    public static void RestartWindows()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to restart your computer now?",
            "Restart Computer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/r /t 0");
    }

    public static void ShutDownWindows()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to shut down your computer now?",
            "Shut Down",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/s /t 0");
    }

    private static void RunShutdown(string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }
}
