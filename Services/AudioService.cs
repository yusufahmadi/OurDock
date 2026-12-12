using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using OurDock.Native;

namespace OurDock.Services;

public sealed record AudioEndpointInfo(
    string Id,
    string Name,
    bool IsDefault,
    bool IsInput);

public sealed record AppAudioSession(
    string Key,
    string AppName,
    string ExecutablePath,
    ImageSource? Icon,
    int VolumePercent,
    bool IsMuted,
    List<uint> ProcessIds);

public static class AudioService
{
    private const int eRender = 0;
    private const int eCapture = 1;
    private const int eConsole = 0;
    private const int eMultimedia = 1;
    private const int eCommunications = 2;
    private const uint DEVICE_STATE_ACTIVE = 0x00000001;
    private const int STGM_READ = 0;
    private const int AudioSessionStateExpired = 2;

    private static readonly Win32.PROPERTYKEY PKEY_Device_FriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14
    };

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport]
    [Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClientComObject { }

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        int GetMixFormat(string pszDeviceName, IntPtr ppFormat);
        int GetDeviceFormat(string pszDeviceName, int bDefault, IntPtr ppFormat);
        int ResetDeviceFormat(string pszDeviceName);
        int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        int GetProcessingPeriod(string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);
        int GetShareMode(string pszDeviceName, IntPtr pMode);
        int SetShareMode(string pszDeviceName, IntPtr mode);
        int GetPropertyValue(string pszDeviceName, int bFxStore, IntPtr key, IntPtr pv);
        int SetPropertyValue(string pszDeviceName, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig]
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
        int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint pcDevices);
        [PreserveSig]
        int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out Win32.IPropertyStore ppProperties);
        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
    }

    [ComImport]
    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(IntPtr pNotifyData);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AUDIO_VOLUME_NOTIFICATION_DATA
    {
        public Guid guidEventContext;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bMuted;
        public float fMasterVolume;
        public uint nChannels;
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float pfPeak);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        [PreserveSig]
        int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr AudioVolume);
        [PreserveSig]
        int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        int RegisterSessionNotification(IntPtr SessionNotification);
        int UnregisterSessionNotification(IntPtr SessionNotification);
        int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionID, IntPtr duckNotification);
        int UnregisterDuckNotification(IntPtr duckNotification);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int SessionCount);
        [PreserveSig]
        int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [ComImport]
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig]
        int GetState(out int pRetVal);
        [PreserveSig]
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        int RegisterAudioSessionNotification(IntPtr NewNotifications);
        int UnregisterAudioSessionNotification(IntPtr NewNotifications);
    }

    [ComImport]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl methods first in vtable
        [PreserveSig]
        int GetState(out int pRetVal);
        [PreserveSig]
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        int RegisterAudioSessionNotification(IntPtr NewNotifications);
        int UnregisterAudioSessionNotification(IntPtr NewNotifications);

        // IAudioSessionControl2 methods
        [PreserveSig]
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig]
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig]
        int GetProcessId(out uint pRetVal);
        [PreserveSig]
        int IsSystemSoundsSession();
        [PreserveSig]
        int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport]
    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig]
        int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig]
        int GetMasterVolume(out float pfLevel);
        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    private static T? ActivateEndpointInterface<T>(out object? deviceObj, out object? enumObj) where T : class
    {
        deviceObj = null;
        enumObj = null;
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumObj = enumerator;

            if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out var device) != 0 || device is null)
                return null;
            deviceObj = device;

            var iid = typeof(T).GUID;
            if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var obj) != 0)
                return null;

            return obj as T;
        }
        catch
        {
            return null;
        }
    }

    private static void ReleaseCom(params object?[] objs)
    {
        foreach (var o in objs)
        {
            if (o is not null && Marshal.IsComObject(o))
                Marshal.ReleaseComObject(o);
        }
    }

    private static readonly object EndpointLock = new();
    private static readonly Guid OurDockEventContext = new("7B7D6A23-4C3B-4E19-9A82-120C9F4B0D11");
    private static IMMDeviceEnumerator? _cachedEnum;
    private static IMMDevice? _cachedDevice;
    private static IAudioEndpointVolume? _cachedEndpointVolume;
    private static VolumeCallback? _volumeCallback;
    private static int _cachedVolumePercent;
    private static bool _cachedMuted;
    private static bool _hasCachedVolume;
    private static DateTime _lastEndpointVerifyUtc = DateTime.MinValue;

    /// <summary>
    /// Fired when the default output endpoint volume or mute state changes.
    /// Args: (volumePercent, isMuted, isExternal).
    /// </summary>
    public static event Action<int, bool, bool>? VolumeChanged;

    private sealed class VolumeCallback : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr pNotifyData)
        {
            if (pNotifyData == IntPtr.Zero) return 0;
            try
            {
                var data = Marshal.PtrToStructure<AUDIO_VOLUME_NOTIFICATION_DATA>(pNotifyData);
                int pct = Math.Clamp((int)Math.Round(data.fMasterVolume * 100f), 0, 100);
                bool muted = data.bMuted;
                bool isExternal = data.guidEventContext != OurDockEventContext;
                lock (EndpointLock)
                {
                    _cachedVolumePercent = pct;
                    _cachedMuted = muted;
                    _hasCachedVolume = true;
                }
                VolumeChanged?.Invoke(pct, muted, isExternal);
            }
            catch
            {
                // Never throw back into native audio callback
            }
            return 0;
        }
    }

    private static IAudioEndpointVolume? GetCachedEndpointVolume()
    {
        lock (EndpointLock)
        {
            if (_cachedEndpointVolume is not null && (DateTime.UtcNow - _lastEndpointVerifyUtc).TotalSeconds < 10)
                return _cachedEndpointVolume;

            try
            {
                var enumerator = _cachedEnum ?? (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                _cachedEnum = enumerator;

                if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out var device) != 0 || device is null)
                {
                    InvalidateCachedEndpointLocked();
                    return null;
                }

                string? newId = null;
                string? oldId = null;
                try { device.GetId(out newId); } catch { }
                if (_cachedDevice is not null)
                {
                    try { _cachedDevice.GetId(out oldId); } catch { }
                }

                if (_cachedEndpointVolume is not null &&
                    !string.IsNullOrEmpty(newId) &&
                    string.Equals(newId, oldId, StringComparison.OrdinalIgnoreCase))
                {
                    ReleaseCom(device);
                    _lastEndpointVerifyUtc = DateTime.UtcNow;
                    return _cachedEndpointVolume;
                }

                InvalidateCachedEndpointLocked(keepEnum: true);
                _cachedDevice = device;

                var iid = typeof(IAudioEndpointVolume).GUID;
                if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var obj) != 0 ||
                    obj is not IAudioEndpointVolume vol)
                {
                    InvalidateCachedEndpointLocked(keepEnum: true);
                    return null;
                }

                _cachedEndpointVolume = vol;
                _volumeCallback = new VolumeCallback();
                vol.RegisterControlChangeNotify(_volumeCallback);

                if (vol.GetMasterVolumeLevelScalar(out float lvl) == 0)
                    _cachedVolumePercent = Math.Clamp((int)Math.Round(lvl * 100f), 0, 100);
                if (vol.GetMute(out bool m) == 0)
                    _cachedMuted = m;
                _hasCachedVolume = true;
                _lastEndpointVerifyUtc = DateTime.UtcNow;
                return vol;
            }
            catch
            {
                InvalidateCachedEndpointLocked();
                return null;
            }
        }
    }

    public static void InvalidateCachedEndpoint()
    {
        lock (EndpointLock)
            InvalidateCachedEndpointLocked();
    }

    private static void InvalidateCachedEndpointLocked(bool keepEnum = false)
    {
        try
        {
            if (_cachedEndpointVolume is not null && _volumeCallback is not null)
                _cachedEndpointVolume.UnregisterControlChangeNotify(_volumeCallback);
        }
        catch { }

        ReleaseCom(_cachedEndpointVolume, _cachedDevice);
        _cachedEndpointVolume = null;
        _cachedDevice = null;
        _volumeCallback = null;
        _hasCachedVolume = false;
        _lastEndpointVerifyUtc = DateTime.MinValue;

        if (!keepEnum)
        {
            ReleaseCom(_cachedEnum);
            _cachedEnum = null;
        }
    }

    public static (int Percent, bool IsMuted) GetVolumeState()
    {
        lock (EndpointLock)
        {
            if (_hasCachedVolume && _cachedEndpointVolume is not null &&
                (DateTime.UtcNow - _lastEndpointVerifyUtc).TotalSeconds < 10)
            {
                return (_cachedVolumePercent, _cachedMuted);
            }
        }

        var vol = GetCachedEndpointVolume();
        if (vol is null) return (0, false);

        lock (EndpointLock)
        {
            try
            {
                if (vol.GetMasterVolumeLevelScalar(out float level) == 0)
                    _cachedVolumePercent = Math.Clamp((int)Math.Round(level * 100f), 0, 100);
                if (vol.GetMute(out bool muted) == 0)
                    _cachedMuted = muted;
                _hasCachedVolume = true;
                return (_cachedVolumePercent, _cachedMuted);
            }
            catch
            {
                InvalidateCachedEndpointLocked();
                return (0, false);
            }
        }
    }

    public static int GetVolumePercent() => GetVolumeState().Percent;

    [ThreadStatic]
    private static IAudioMeterInformation? _threadMeter;
    [ThreadStatic]
    private static IMMDevice? _threadMeterDevice;
    [ThreadStatic]
    private static IMMDeviceEnumerator? _threadMeterEnum;
    [ThreadStatic]
    private static DateTime _threadMeterVerifiedUtc;

    public static float GetMasterPeakLevel()
    {
        try
        {
            if (_threadMeter is null || (DateTime.UtcNow - _threadMeterVerifiedUtc).TotalSeconds > 10)
            {
                ReleaseCom(_threadMeter, _threadMeterDevice, _threadMeterEnum);
                _threadMeter = null;
                _threadMeterDevice = null;
                _threadMeterEnum = null;

                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                _threadMeterEnum = enumerator;

                if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var device) != 0 || device is null)
                {
                    if (enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out device) != 0 || device is null)
                        return 0f;
                }
                _threadMeterDevice = device;

                var iid = typeof(IAudioMeterInformation).GUID;
                int hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var obj);
                if (hr != 0 || obj is not IAudioMeterInformation meter)
                {
                    LogService.Warn("AudioService", $"IAudioMeterInformation.Activate failed (hr=0x{hr:X8})");
                    return 0f;
                }

                _threadMeter = meter;
                _threadMeterVerifiedUtc = DateTime.UtcNow;
            }

            int pHr = _threadMeter.GetPeakValue(out float peak);
            if (pHr == 0)
                return Math.Clamp(peak, 0f, 1f);

            ReleaseCom(_threadMeter, _threadMeterDevice, _threadMeterEnum);
            _threadMeter = null;
            _threadMeterDevice = null;
            _threadMeterEnum = null;
            return 0f;
        }
        catch (Exception ex)
        {
            LogService.Warn("AudioService", "GetMasterPeakLevel failed", ex);
            ReleaseCom(_threadMeter, _threadMeterDevice, _threadMeterEnum);
            _threadMeter = null;
            _threadMeterDevice = null;
            _threadMeterEnum = null;
            return 0f;
        }
    }

    public static void SetVolumePercent(int percent)
    {
        var vol = GetCachedEndpointVolume();
        if (vol is null) return;
        int clamped = Math.Clamp(percent, 0, 100);
        try
        {
            float scalar = clamped / 100f;
            var ctx = OurDockEventContext;
            vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
            lock (EndpointLock)
            {
                _cachedVolumePercent = clamped;
                _hasCachedVolume = true;
            }
        }
        catch
        {
            InvalidateCachedEndpoint();
        }
    }

    public static bool IsMuted() => GetVolumeState().IsMuted;

    public static void SetMuted(bool muted)
    {
        var vol = GetCachedEndpointVolume();
        if (vol is null) return;
        try
        {
            var ctx = OurDockEventContext;
            vol.SetMute(muted, ref ctx);
            lock (EndpointLock)
            {
                _cachedMuted = muted;
                _hasCachedVolume = true;
            }
        }
        catch
        {
            InvalidateCachedEndpoint();
        }
    }

    public static List<AppAudioSession> GetAppAudioSessions()
    {
        var grouped = new Dictionary<string, (string Name, string ExePath, ImageSource? Icon, int Vol, bool Muted, List<uint> Pids)>(StringComparer.OrdinalIgnoreCase);

        object? dev = null, enm = null;
        IAudioSessionManager2? mgr = null;
        IAudioSessionEnumerator? sessionEnum = null;

        try
        {
            mgr = ActivateEndpointInterface<IAudioSessionManager2>(out dev, out enm);
            if (mgr is null || mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum is null)
                return [];

            sessionEnum.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl? ctrl = null;
                try
                {
                    if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl is null) continue;
                    ctrl.GetState(out int state);
                    if (state == AudioSessionStateExpired) continue;

                    if (ctrl is not IAudioSessionControl2 ctrl2) continue;
                    if (ctrl2.IsSystemSoundsSession() == 0) continue; // S_OK => system sounds

                    ctrl2.GetProcessId(out uint pid);
                    if (pid == 0 || pid == (uint)Environment.ProcessId) continue;

                    if (ctrl is not ISimpleAudioVolume simpleVol) continue;
                    simpleVol.GetMasterVolume(out float scalar);
                    simpleVol.GetMute(out bool muted);

                    string exePath = GetProcessExePath(pid);
                    string key = string.IsNullOrWhiteSpace(exePath) ? pid.ToString() : exePath;
                    string appName = string.IsNullOrWhiteSpace(exePath)
                        ? GetFallbackProcessName(pid)
                        : AppNameHelper.GetFriendlyName(exePath);

                    if (string.IsNullOrWhiteSpace(appName)) continue;

                    int volPct = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);

                    if (grouped.TryGetValue(key, out var existing))
                    {
                        if (!existing.Pids.Contains(pid))
                            existing.Pids.Add(pid);
                    }
                    else
                    {
                        var icon = IconHelper.GetIconForExecutable(exePath);
                        grouped[key] = (appName, exePath, icon, volPct, muted, [pid]);
                    }
                }
                catch
                {
                    // Skip broken individual session
                }
                finally
                {
                    ReleaseCom(ctrl);
                }
            }
        }
        catch
        {
            // Ignore session enumeration failures
        }
        finally
        {
            ReleaseCom(sessionEnum, mgr, dev, enm);
        }

        return grouped
            .Select(kv => new AppAudioSession(kv.Key, kv.Value.Name, kv.Value.ExePath, kv.Value.Icon, kv.Value.Vol, kv.Value.Muted, kv.Value.Pids))
            .OrderBy(s => s.AppName)
            .ToList();
    }

    public static List<AudioEndpointInfo> GetAudioEndpoints(bool isInput)
    {
        var list = new List<AudioEndpointInfo>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            int dataFlow = isInput ? eCapture : eRender;

            string defaultId = string.Empty;
            if (enumerator.GetDefaultAudioEndpoint(dataFlow, eMultimedia, out var defDevice) == 0 && defDevice is not null)
            {
                if (defDevice.GetId(out var id) == 0 && !string.IsNullOrEmpty(id))
                    defaultId = id;
            }

            if (enumerator.EnumAudioEndpoints(dataFlow, DEVICE_STATE_ACTIVE, out var collection) != 0 || collection is null)
                return list;

            if (collection.GetCount(out uint count) != 0)
                return list;

            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0 || dev is null)
                    continue;

                if (dev.GetId(out var devId) != 0 || string.IsNullOrWhiteSpace(devId))
                    continue;

                string friendly = devId;
                if (dev.OpenPropertyStore(STGM_READ, out var store) == 0 && store is not null)
                {
                    var key = PKEY_Device_FriendlyName;
                    if (store.GetValue(ref key, out var pv) == 0)
                    {
                        try
                        {
                            if (pv.vt == 31 && pv.ptr1 != IntPtr.Zero)
                                friendly = Marshal.PtrToStringUni(pv.ptr1) ?? friendly;
                        }
                        finally
                        {
                            Win32.PropVariantClear(ref pv);
                        }
                    }
                }

                bool isDef = string.Equals(devId, defaultId, StringComparison.OrdinalIgnoreCase);
                list.Add(new AudioEndpointInfo(devId, friendly, isDef, isInput));
            }
        }
        catch
        {
            // Ignore COM enumeration errors
        }
        return list;
    }

    public static bool SetDefaultAudioEndpoint(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return false;
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClientComObject();
            int hr1 = policy.SetDefaultEndpoint(deviceId, eConsole);
            int hr2 = policy.SetDefaultEndpoint(deviceId, eMultimedia);
            int hr3 = policy.SetDefaultEndpoint(deviceId, eCommunications);
            if (hr1 == 0 || hr2 == 0 || hr3 == 0)
            {
                InvalidateCachedEndpoint();
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static void SetAppSessionVolume(IReadOnlyCollection<uint> processIds, int percent)
        => ModifyAppSessions(processIds, (vol, ctx) => vol.SetMasterVolume(Math.Clamp(percent, 0, 100) / 100f, ref ctx));

    public static void SetAppSessionMuted(IReadOnlyCollection<uint> processIds, bool muted)
        => ModifyAppSessions(processIds, (vol, ctx) => vol.SetMute(muted, ref ctx));

    private static void ModifyAppSessions(IReadOnlyCollection<uint> processIds, Action<ISimpleAudioVolume, Guid> action)
    {
        if (processIds.Count == 0) return;

        object? dev = null, enm = null;
        IAudioSessionManager2? mgr = null;
        IAudioSessionEnumerator? sessionEnum = null;

        try
        {
            mgr = ActivateEndpointInterface<IAudioSessionManager2>(out dev, out enm);
            if (mgr is null || mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum is null)
                return;

            var pidSet = processIds.ToHashSet();
            sessionEnum.GetCount(out int count);
            var ctx = Guid.Empty;

            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl? ctrl = null;
                try
                {
                    if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl is null) continue;
                    if (ctrl is IAudioSessionControl2 ctrl2 && ctrl is ISimpleAudioVolume simpleVol)
                    {
                        ctrl2.GetProcessId(out uint pid);
                        if (pidSet.Contains(pid))
                            action(simpleVol, ctx);
                    }
                }
                catch
                {
                    // Skip individual failures
                }
                finally
                {
                    ReleaseCom(ctrl);
                }
            }
        }
        catch
        {
            // Ignore errors
        }
        finally
        {
            ReleaseCom(sessionEnum, mgr, dev, enm);
        }
    }

    private static string GetProcessExePath(uint pid)
    {
        IntPtr hProc = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return string.Empty;

        try
        {
            var sb = new StringBuilder(512);
            int size = sb.Capacity;
            return Win32.QueryFullProcessImageName(hProc, 0, sb, ref size) ? sb.ToString() : string.Empty;
        }
        finally
        {
            Win32.CloseHandle(hProc);
        }
    }

    private static string GetFallbackProcessName(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }
}
