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
            string label = isWifi ? "Wi-Fi Connected" : "Ethernet";
            return new NetworkSnapshot(true, label, isWifi);
        }
        catch
        {
            return new NetworkSnapshot(false, "Network", false);
        }
    }

    public static void OpenQuickSettings() => SendWinChord(Win32.VK_A);

    public static void OpenNotificationsCenter() => SendWinChord(Win32.VK_N);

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
