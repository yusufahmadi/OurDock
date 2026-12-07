using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using OurDock.Native;

namespace OurDock.Services;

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
    private const int eMultimedia = 1;
    private const int AudioSessionStateExpired = 2;

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int NotImpl1();
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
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

    public static int GetVolumePercent()
    {
        object? dev = null, enm = null;
        IAudioEndpointVolume? vol = null;
        try
        {
            vol = ActivateEndpointInterface<IAudioEndpointVolume>(out dev, out enm);
            if (vol is null) return 0;

            vol.GetMasterVolumeLevelScalar(out float level);
            return Math.Clamp((int)Math.Round(level * 100f), 0, 100);
        }
        catch
        {
            return 0;
        }
        finally
        {
            ReleaseCom(vol, dev, enm);
        }
    }

    public static void SetVolumePercent(int percent)
    {
        object? dev = null, enm = null;
        IAudioEndpointVolume? vol = null;
        try
        {
            vol = ActivateEndpointInterface<IAudioEndpointVolume>(out dev, out enm);
            if (vol is null) return;

            float scalar = Math.Clamp(percent, 0, 100) / 100f;
            var ctx = Guid.Empty;
            vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
        }
        catch
        {
            // Ignore audio endpoint errors
        }
        finally
        {
            ReleaseCom(vol, dev, enm);
        }
    }

    public static bool IsMuted()
    {
        object? dev = null, enm = null;
        IAudioEndpointVolume? vol = null;
        try
        {
            vol = ActivateEndpointInterface<IAudioEndpointVolume>(out dev, out enm);
            if (vol is null) return false;

            vol.GetMute(out bool muted);
            return muted;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseCom(vol, dev, enm);
        }
    }

    public static void SetMuted(bool muted)
    {
        object? dev = null, enm = null;
        IAudioEndpointVolume? vol = null;
        try
        {
            vol = ActivateEndpointInterface<IAudioEndpointVolume>(out dev, out enm);
            if (vol is null) return;

            var ctx = Guid.Empty;
            vol.SetMute(muted, ref ctx);
        }
        catch
        {
            // Ignore audio endpoint errors
        }
        finally
        {
            ReleaseCom(vol, dev, enm);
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
