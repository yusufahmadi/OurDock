using System.Runtime.InteropServices;

namespace OurDock.Services;

public static class AudioService
{
    private const int eRender = 0;
    private const int eMultimedia = 1;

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

    private static IAudioEndpointVolume? GetEndpointVolume(out object? deviceObj, out object? enumObj)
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

            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var volObj) != 0)
                return null;

            return volObj as IAudioEndpointVolume;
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
            vol = GetEndpointVolume(out dev, out enm);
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
            vol = GetEndpointVolume(out dev, out enm);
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
            vol = GetEndpointVolume(out dev, out enm);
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
            vol = GetEndpointVolume(out dev, out enm);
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
}
