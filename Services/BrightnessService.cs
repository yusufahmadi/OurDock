using System.Management;

namespace OurDock.Services;

public static class BrightnessService
{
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
                obj.InvokeMethod("WmiSetBrightness", [1u, (byte)clamped]);
                break;
            }
        }
        catch
        {
            // Ignore unsupported displays
        }
    }
}
