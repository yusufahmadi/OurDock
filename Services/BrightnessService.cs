using System.Management;

namespace OurDock.Services;

public static class BrightnessService
{
    private static readonly object QueueLock = new();
    private static int? _pendingTarget;
    private static bool _workerRunning;

    public static void QueueBrightness(int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        bool startWorker = false;
        lock (QueueLock)
        {
            _pendingTarget = clamped;
            if (!_workerRunning)
            {
                _workerRunning = true;
                startWorker = true;
            }
        }

        if (startWorker)
        {
            _ = Task.Run(() =>
            {
                while (true)
                {
                    int target;
                    lock (QueueLock)
                    {
                        if (!_pendingTarget.HasValue)
                        {
                            _workerRunning = false;
                            break;
                        }
                        target = _pendingTarget.Value;
                        _pendingTarget = null;
                    }

                    SetBrightnessPercent(target);
                }
            });
        }
    }

    public static int? GetBrightnessPercent()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                return Convert.ToInt32(obj["CurrentBrightness"]);
            }
        }
        catch
        {
            // Not supported on desktop monitors without WMI brightness
        }
        return null;
    }

    public static void SetBrightnessPercent(int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    obj.InvokeMethod("WmiSetBrightness", [1u, (byte)clamped]);
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Warn("BrightnessService", $"SetBrightnessPercent({clamped}) failed", ex);
        }
    }
}
