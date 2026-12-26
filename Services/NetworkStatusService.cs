using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using OurDock.Native;

namespace OurDock.Services;

public sealed record NetworkSnapshot(
    bool IsConnected,
    string Label,
    bool IsWifi,
    int SignalPercent = 100,
    string SpeedText = "");

public sealed record WifiNetworkEntry(
    string Ssid,
    int SignalPercent,
    bool IsSecured,
    bool IsConnected);

public sealed record BluetoothDeviceEntry(
    string Id,
    string Name,
    bool IsConnected,
    int? BatteryPercent = null);

public sealed record ActiveWifiDetails(
    string IpAddress,
    long LinkSpeedMbps);

public static class NetworkStatusService
{
    private static readonly object AdapterLock = new();
    private static NetworkInterface? _cachedAdapter;
    private static DateTime _lastAdapterRefreshUtc = DateTime.MinValue;
    private static bool _networkEventsHooked;
    private static DateTime _lastWlanPoll = DateTime.MinValue;
    private static string? _cachedSsid;
    private static int _cachedSignal = 100;
    private static string _lastAdapterId = string.Empty;
    private static long _prevRxBytes;
    private static long _prevTxBytes;
    private static DateTime _prevSampleUtc = DateTime.MinValue;
    private static string _lastRxSpeedText = "0 KB/s";
    private static string _lastTxSpeedText = "0 KB/s";

    private static void EnsureNetworkEvents()
    {
        if (_networkEventsHooked) return;
        _networkEventsHooked = true;
        try
        {
            NetworkChange.NetworkAddressChanged += (_, _) => InvalidateAdapterCache();
            NetworkChange.NetworkAvailabilityChanged += (_, _) => InvalidateAdapterCache();
        }
        catch { }
    }

    private static void InvalidateAdapterCache()
    {
        lock (AdapterLock)
        {
            _cachedAdapter = null;
            _lastAdapterRefreshUtc = DateTime.MinValue;
            _lastWlanPoll = DateTime.MinValue;
        }
    }

    private static NetworkInterface? GetActiveAdapter()
    {
        EnsureNetworkEvents();
        lock (AdapterLock)
        {
            if (_cachedAdapter is not null && (DateTime.UtcNow - _lastAdapterRefreshUtc).TotalSeconds < 30)
                return _cachedAdapter;

            _cachedAdapter = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .FirstOrDefault();
            _lastAdapterRefreshUtc = DateTime.UtcNow;
            return _cachedAdapter;
        }
    }

    public static NetworkSnapshot GetStatus()
    {
        try
        {
            var active = GetActiveAdapter();

            if (active is null)
            {
                _prevSampleUtc = DateTime.MinValue;
                _lastRxSpeedText = "0 KB/s";
                _lastTxSpeedText = "0 KB/s";
                return new NetworkSnapshot(false, "Disconnected", false, 0, string.Empty);
            }

            (string rxSpeed, _) = MeasureSpeeds(active);
            bool isWifi = active.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            if (isWifi)
            {
                if ((DateTime.UtcNow - _lastWlanPoll).TotalSeconds >= 4.5)
                {
                    var (ssid, signal) = GetConnectedWifiInfo();
                    _cachedSsid = ssid;
                    _cachedSignal = signal;
                    _lastWlanPoll = DateTime.UtcNow;
                }
                return new NetworkSnapshot(true, _cachedSsid ?? "Wi-Fi Connected", true, _cachedSignal, rxSpeed);
            }

            return new NetworkSnapshot(true, "Ethernet", false, 100, rxSpeed);
        }
        catch
        {
            return new NetworkSnapshot(false, "Network", false, 0, string.Empty);
        }
    }

    public static (string Label, string DownSpeed, string UpSpeed, bool IsConnected) GetLatestSpeeds()
    {
        var snap = GetStatus();
        return (snap.Label, _lastRxSpeedText, _lastTxSpeedText, snap.IsConnected);
    }

    private static (string RxSpeed, string TxSpeed) MeasureSpeeds(NetworkInterface adapter)
    {
        try
        {
            var ipStats = adapter.GetIPStatistics();
            long rx = ipStats.BytesReceived;
            long tx = ipStats.BytesSent;
            var now = DateTime.UtcNow;
            if (!string.Equals(_lastAdapterId, adapter.Id, StringComparison.Ordinal) ||
                _prevSampleUtc == DateTime.MinValue)
            {
                _lastAdapterId = adapter.Id;
                _prevRxBytes = rx;
                _prevTxBytes = tx;
                _prevSampleUtc = now;
                _lastRxSpeedText = "0 KB/s";
                _lastTxSpeedText = "0 KB/s";
                return (_lastRxSpeedText, _lastTxSpeedText);
            }

            double secs = Math.Max(0.2, (now - _prevSampleUtc).TotalSeconds);
            long rxDelta = Math.Max(0, rx - _prevRxBytes);
            long txDelta = Math.Max(0, tx - _prevTxBytes);
            _prevRxBytes = rx;
            _prevTxBytes = tx;
            _prevSampleUtc = now;

            _lastRxSpeedText = FormatSpeed(rxDelta / secs);
            _lastTxSpeedText = FormatSpeed(txDelta / secs);
            return (_lastRxSpeedText, _lastTxSpeedText);
        }
        catch
        {
            return (_lastRxSpeedText, _lastTxSpeedText);
        }
    }

    private static string FormatSpeed(double bps)
        => bps >= 1024 * 1024
            ? $"{bps / (1024 * 1024):0.0} MB/s"
            : $"{Math.Round(bps / 1024):0} KB/s";

    #region Native WLAN API (zero process spawn)
    private const int WlanIntfOpcodeCurrentConnection = 7;

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int OpCode, IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr pMemory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strInterfaceDescription;
        public int isState;
    }

    private static bool TryGetConnectedWifiViaNativeApi(out string? ssid, out int signalPercent)
    {
        ssid = null;
        signalPercent = 100;
        IntPtr client = IntPtr.Zero;
        IntPtr ifList = IntPtr.Zero;
        try
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out client) != 0 || client == IntPtr.Zero)
                return false;

            if (WlanEnumInterfaces(client, IntPtr.Zero, out ifList) != 0 || ifList == IntPtr.Zero)
                return false;

            int count = Marshal.ReadInt32(ifList);
            if (count <= 0) return false;

            int itemSize = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
            IntPtr basePtr = IntPtr.Add(ifList, 8);

            for (int i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(IntPtr.Add(basePtr, i * itemSize));
                if (info.isState != 1 /* wlan_interface_state_connected */) continue;

                IntPtr dataPtr = IntPtr.Zero;
                try
                {
                    if (WlanQueryInterface(client, ref info.InterfaceGuid, WlanIntfOpcodeCurrentConnection,
                            IntPtr.Zero, out _, out dataPtr, IntPtr.Zero) == 0 && dataPtr != IntPtr.Zero)
                    {
                        // In WLAN_CONNECTION_ATTRIBUTES:
                        // isState(4) + wlanConnectionMode(4) + strProfileName(512) + dot11Ssid(length:4 + bytes:32)
                        // offset 520 = ssid length (uint), offset 524 = ssid bytes (32), offset 572 = wlanSignalQuality (uint)
                        int ssidLen = Marshal.ReadInt32(dataPtr, 520);
                        if (ssidLen is > 0 and <= 32)
                        {
                            var buf = new byte[ssidLen];
                            Marshal.Copy(IntPtr.Add(dataPtr, 524), buf, 0, ssidLen);
                            ssid = Encoding.UTF8.GetString(buf).Trim();
                        }
                        // Search carefully: wlanAssociationAttributes starts at 520 (520..572):
                        // dot11Ssid(36) + dot11BssType(4) + dot11Bssid(6 + 2 pad = 8) + dot11PhyType(4) + uDot11PhyIndex(4) + wlanSignalQuality(4)
                        // => 520 + 36 + 4 + 8 + 4 + 4 = 576
                        int qual = Marshal.ReadInt32(dataPtr, 576);
                        signalPercent = Math.Clamp(qual, 0, 100);
                        return !string.IsNullOrWhiteSpace(ssid);
                    }
                }
                finally
                {
                    if (dataPtr != IntPtr.Zero)
                        WlanFreeMemory(dataPtr);
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ifList != IntPtr.Zero) WlanFreeMemory(ifList);
            if (client != IntPtr.Zero) WlanCloseHandle(client, IntPtr.Zero);
        }
    }
    #endregion

    private static (string? Ssid, int SignalPercent) GetConnectedWifiInfo()
    {
        if (TryGetConnectedWifiViaNativeApi(out var nativeSsid, out int nativeSignal))
            return (nativeSsid, nativeSignal);

        string? foundSsid = null;
        int foundSignal = 100;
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
            if (proc is null) return (null, 100);

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(800);

            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                int colonIdx = line.IndexOf(':');
                if (colonIdx < 0 || colonIdx + 1 >= line.Length) continue;
                string key = line[..colonIdx].Trim();
                string val = line[(colonIdx + 1)..].Trim();

                if (foundSsid is null &&
                    key.Equals("SSID", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(val))
                        foundSsid = val;
                }
                else if (key.Contains("Signal", StringComparison.OrdinalIgnoreCase) && val.EndsWith('%'))
                {
                    if (int.TryParse(val.TrimEnd('%').Trim(), out int pct))
                        foundSignal = Math.Clamp(pct, 0, 100);
                }
            }
        }
        catch
        {
            // Fallback to generic label
        }
        return (foundSsid, foundSignal);
    }

    public static List<WifiNetworkEntry> GetAvailableWifiNetworks()
    {
        var results = new List<WifiNetworkEntry>();
        try
        {
            var (connectedSsid, _) = GetConnectedWifiInfo();

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show networks mode=bssid",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return results;

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(1500);

            string? currentSsid = null;
            bool currentSecured = true;
            int currentSignal = 0;

            void FlushCurrent()
            {
                if (string.IsNullOrWhiteSpace(currentSsid)) return;
                bool isConn = !string.IsNullOrWhiteSpace(connectedSsid) &&
                              string.Equals(currentSsid, connectedSsid, StringComparison.OrdinalIgnoreCase);
                var existingIdx = results.FindIndex(r => string.Equals(r.Ssid, currentSsid, StringComparison.OrdinalIgnoreCase));
                if (existingIdx >= 0)
                {
                    if (currentSignal > results[existingIdx].SignalPercent)
                        results[existingIdx] = new WifiNetworkEntry(currentSsid, currentSignal, currentSecured, isConn);
                }
                else
                {
                    results.Add(new WifiNetworkEntry(currentSsid, currentSignal, currentSecured, isConn));
                }
            }

            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                int colonIdx = line.IndexOf(':');
                if (colonIdx < 0) continue;

                string key = line[..colonIdx].Trim();
                string val = colonIdx + 1 < line.Length ? line[(colonIdx + 1)..].Trim() : string.Empty;

                if (key.StartsWith("SSID ", StringComparison.OrdinalIgnoreCase))
                {
                    FlushCurrent();
                    currentSsid = string.IsNullOrWhiteSpace(val) ? null : val;
                    currentSecured = true;
                    currentSignal = 0;
                }
                else if (key.StartsWith("Authentication", StringComparison.OrdinalIgnoreCase))
                {
                    currentSecured = !val.Equals("Open", StringComparison.OrdinalIgnoreCase);
                }
                else if (key.StartsWith("Signal", StringComparison.OrdinalIgnoreCase) && val.EndsWith('%'))
                {
                    if (int.TryParse(val.TrimEnd('%').Trim(), out int pct))
                        currentSignal = Math.Max(currentSignal, Math.Clamp(pct, 0, 100));
                }
            }
            FlushCurrent();

            results = results
                .OrderByDescending(r => r.IsConnected)
                .ThenByDescending(r => r.SignalPercent)
                .ThenBy(r => r.Ssid, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            LogService.Warn("NetworkStatusService", "GetAvailableWifiNetworks failed", ex);
        }
        return results;
    }

    public static bool ConnectWifi(string ssid)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return false;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"wlan connect name=\"{ssid}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(1500);
            _lastWlanPoll = DateTime.MinValue;
            return proc?.ExitCode == 0;
        }
        catch (Exception ex)
        {
            LogService.Error("NetworkStatusService", $"ConnectWifi failed for '{ssid}'", ex);
            return false;
        }
    }

    public static void DisconnectWifi()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan disconnect",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(1000);
            _lastWlanPoll = DateTime.MinValue;
        }
        catch
        {
            // Ignore
        }
    }

    public static ActiveWifiDetails? GetActiveWifiDetails()
    {
        try
        {
            var wifi = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up &&
                                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
            if (wifi is null) return null;

            string ip = wifi.GetIPProperties().UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?
                .Address.ToString() ?? string.Empty;

            long mbps = wifi.Speed > 0 ? wifi.Speed / 1_000_000 : 0;
            return new ActiveWifiDetails(ip, mbps);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(bool WifiOn, bool BluetoothOn)> GetRadioStatesAsync()
    {
        bool wifiOn = true;
        bool btOn = true;
        try
        {
            var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();
            var wifi = radios.FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.WiFi);
            var bt = radios.FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.Bluetooth);
            if (wifi is not null) wifiOn = wifi.State == Windows.Devices.Radios.RadioState.On;
            if (bt is not null) btOn = bt.State == Windows.Devices.Radios.RadioState.On;
        }
        catch
        {
            // Fallback when Radio API is unavailable
        }
        return (wifiOn, btOn);
    }

    public static async Task<bool> SetRadioStateAsync(Windows.Devices.Radios.RadioKind kind, bool turnOn)
    {
        try
        {
            var access = await Windows.Devices.Radios.Radio.RequestAccessAsync();
            if (access != Windows.Devices.Radios.RadioAccessStatus.Allowed)
                return false;

            var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();
            var target = radios.FirstOrDefault(r => r.Kind == kind);
            if (target is null) return false;

            var result = await target.SetStateAsync(turnOn
                ? Windows.Devices.Radios.RadioState.On
                : Windows.Devices.Radios.RadioState.Off);
            _lastWlanPoll = DateTime.MinValue;
            return result == Windows.Devices.Radios.RadioAccessStatus.Allowed;
        }
        catch (Exception ex)
        {
            LogService.Warn("NetworkStatusService", $"SetRadioStateAsync({kind}, {turnOn}) blocked ({ex.GetType().Name}); using fallback", ex);
            if (kind == Windows.Devices.Radios.RadioKind.WiFi)
            {
                if (TrySetWifiViaNetsh(turnOn))
                {
                    _lastWlanPoll = DateTime.MinValue;
                    return true;
                }
                OpenSettingsUri("ms-settings:network-wifi");
            }
            else if (kind == Windows.Devices.Radios.RadioKind.Bluetooth)
            {
                OpenSettingsUri("ms-settings:bluetooth");
            }
            return false;
        }
    }

    private static bool TrySetWifiViaNetsh(bool turnOn)
    {
        try
        {
            string state = turnOn ? "enabled" : "disabled";
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"interface set interface \"Wi-Fi\" admin={state}",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(2000);
            return proc is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static async Task<List<BluetoothDeviceEntry>> GetPairedBluetoothDevicesAsync()
    {
        const string btBatteryProp = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
        var list = new List<BluetoothDeviceEntry>();
        try
        {
            string selector = Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var infos = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector, [btBatteryProp]);
            foreach (var info in infos)
            {
                if (string.IsNullOrWhiteSpace(info.Name)) continue;
                bool connected = false;
                int? battery = null;
                try
                {
                    if (info.Properties.TryGetValue(btBatteryProp, out var rawBat) && rawBat is not null)
                        battery = Math.Clamp(Convert.ToInt32(rawBat), 0, 100);

                    using var dev = await Windows.Devices.Bluetooth.BluetoothDevice.FromIdAsync(info.Id);
                    if (dev is not null)
                        connected = dev.ConnectionStatus == Windows.Devices.Bluetooth.BluetoothConnectionStatus.Connected;
                }
                catch
                {
                    // Ignore individual device query errors
                }
                list.Add(new BluetoothDeviceEntry(info.Id, info.Name, connected, battery));
            }
        }
        catch
        {
            // Fallback if Bluetooth radio/WinRT is unavailable
        }
        return list
            .OrderByDescending(d => d.IsConnected)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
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

    public static void OpenSettingsUri(string uri) => OpenShell(uri);

    public static void OpenRunDialog()
        => OpenShell("explorer.exe", "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}");

    public static void OpenSearch() => SendWinChord(0x53);

    public static void OpenTerminal(bool asAdmin = false)
    {
        if (!TryOpenShell("wt.exe", string.Empty, asAdmin))
            TryOpenShell("powershell.exe", string.Empty, asAdmin);
    }

    public static void OpenShell(string fileName, string arguments = "", bool asAdmin = false)
        => TryOpenShell(fileName, arguments, asAdmin);

    private static bool TryOpenShell(string fileName, string arguments = "", bool asAdmin = false)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true
            };
            if (asAdmin)
                psi.Verb = "runas";

            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            LogService.Warn("NetworkStatusService", $"TryOpenShell failed for '{fileName}'", ex);
            return false;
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
