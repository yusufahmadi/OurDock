using System.Diagnostics;
using System.Net.NetworkInformation;
using OurDock.Native;

namespace OurDock.Services;

public sealed record NetworkSnapshot(bool IsConnected, string Label, bool IsWifi);

public static class NetworkStatusService
{
    public static NetworkSnapshot GetStatus()
    {
        try
        {
            var active = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .FirstOrDefault();

            if (active is null)
                return new NetworkSnapshot(false, "Disconnected", false);

            bool isWifi = active.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            string label = isWifi ? (GetConnectedWifiSsid() ?? "Wi-Fi Connected") : "Ethernet";
            return new NetworkSnapshot(true, label, isWifi);
        }
        catch
        {
            return new NetworkSnapshot(false, "Network", false);
        }
    }

    private static string? GetConnectedWifiSsid()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show interfaces",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return null;

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(800);

            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                    !line.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
                {
                    int colonIdx = line.IndexOf(':');
                    if (colonIdx >= 0 && colonIdx + 1 < line.Length)
                    {
                        var ssid = line[(colonIdx + 1)..].Trim();
                        if (!string.IsNullOrWhiteSpace(ssid))
                            return ssid;
                    }
                }
            }
        }
        catch
        {
            // Fallback to generic label
        }
        return null;
    }

    public static void OpenQuickSettings() => SendWinChord(Win32.VK_A);

    public static void OpenNotificationsCenter() => SendWinChord(Win32.VK_N);

    public static void ShowDesktop() => SendWinChord(Win32.VK_D);

    public static void OpenTaskManager()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "taskmgr.exe",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }

    public static void OpenSettingsUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }

    private static void SendWinChord(byte key)
    {
        Win32.keybd_event(Win32.VK_LWIN, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(key, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(key, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
        Win32.keybd_event(Win32.VK_LWIN, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}
