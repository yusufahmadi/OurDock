using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OurDock.Services;

public sealed record SharedWindowSnapshot(
    IReadOnlyList<RunningWindowInfo> Windows,
    bool RecycleBinEmpty);

/// <summary>
/// Centralizes window enumeration (and Recycle Bin query) for all dock instances.
/// Uses out-of-context SetWinEventHook notifications (debounced ~60ms) with a
/// low-frequency safety poll (2s normal, 4s power saving).
/// </summary>
public static class WindowSnapshotService
{
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_HIDE = 0x8003;
    private const uint EVENT_OBJECT_DESTROY = 0x8001;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    private const int OBJID_WINDOW = 0;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private static readonly object Sync = new();
    private static readonly List<IntPtr> Hooks = [];
    private static WinEventDelegate? _hookProc;
    private static CancellationTokenSource? _cts;
    private static int _subscribers;
    private static int _isRefreshing;
    private static int _debouncePending;
    private static int _recycleBinChecking;
    private static DateTime _lastRecycleBinCheckUtc = DateTime.MinValue;
    private static bool _cachedRecycleBinEmpty = true;
    private static double _lastSyncMs;
    private static double _avgSyncMs;

    public static SharedWindowSnapshot Latest { get; private set; } = new([], true);
    public static double LastSyncMs => Volatile.Read(ref _lastSyncMs);
    public static double AvgSyncMs => Volatile.Read(ref _avgSyncMs);

    public static event Action? SnapshotUpdated;

    public static void Acquire()
    {
        bool start = false;
        lock (Sync)
        {
            _subscribers++;
            if (_subscribers == 1)
            {
                start = true;
                _cts = new CancellationTokenSource();
            }
        }

        if (start)
        {
            InstallHooks();
            _ = RunSafetyPollAsync(_cts!.Token);
            _ = RefreshNowAsync();
        }
    }

    public static void Release()
    {
        CancellationTokenSource? toCancel = null;
        lock (Sync)
        {
            _subscribers = Math.Max(0, _subscribers - 1);
            if (_subscribers == 0)
            {
                toCancel = _cts;
                _cts = null;
            }
        }

        if (toCancel is not null)
        {
            RemoveHooks();
            try { toCancel.Cancel(); } catch { }
            toCancel.Dispose();
        }
    }

    public static void RequestRefresh()
    {
        if (Interlocked.Exchange(ref _debouncePending, 1) == 1)
            return;

        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            Interlocked.Exchange(ref _debouncePending, 0);
            await RefreshNowAsync();
        });
    }

    private static void InstallHooks()
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        app.Dispatcher.BeginInvoke(() =>
        {
            lock (Sync)
            {
                if (Hooks.Count > 0 || _subscribers == 0) return;
                _hookProc = OnWinEvent;
                uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
                AddHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, flags);
                AddHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, flags);
                AddHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, flags);
                AddHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, flags);
                AddHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, flags);
            }
        });
    }

    private static void AddHook(uint min, uint max, uint flags)
    {
        try
        {
            IntPtr h = SetWinEventHook(min, max, IntPtr.Zero, _hookProc!, 0, 0, flags);
            if (h != IntPtr.Zero)
                Hooks.Add(h);
        }
        catch { }
    }

    private static void RemoveHooks()
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        app.Dispatcher.BeginInvoke(() =>
        {
            lock (Sync)
            {
                foreach (var h in Hooks)
                {
                    try { UnhookWinEvent(h); } catch { }
                }
                Hooks.Clear();
                _hookProc = null;
            }
        });
    }

    private static void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero || idObject != OBJID_WINDOW)
            return;

        // Skip invisible helper/tool windows on high-frequency show/title-change events
        if ((eventType == EVENT_OBJECT_NAMECHANGE || eventType == EVENT_OBJECT_SHOW) &&
            !OurDock.Native.Win32.IsWindowVisible(hwnd))
        {
            return;
        }

        RequestRefresh();
    }

    private static async Task RunSafetyPollAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                int delayMs = TopBarDataHub.IsPowerSavingActive() ? 4000 : 2000;
                await Task.Delay(delayMs, ct);
            }
            catch (TaskCanceledException)
            {
                break;
            }

            if (ct.IsCancellationRequested) break;
            await RefreshNowAsync();
        }
    }

    public static async Task<SharedWindowSnapshot> RefreshNowAsync()
    {
        if (Interlocked.Exchange(ref _isRefreshing, 1) == 1)
            return Latest;

        var sw = Stopwatch.StartNew();
        try
        {
            var snap = await Task.Run(() =>
            {
                var windows = WindowTracker.GetRunningWindows();
                return new SharedWindowSnapshot(windows, _cachedRecycleBinEmpty);
            });

            if ((DateTime.UtcNow - _lastRecycleBinCheckUtc).TotalSeconds >= 15.0 &&
                Interlocked.Exchange(ref _recycleBinChecking, 1) == 0)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        _cachedRecycleBinEmpty = RecycleBinService.IsEmpty();
                        _lastRecycleBinCheckUtc = DateTime.UtcNow;
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _recycleBinChecking, 0);
                    }
                });
            }

            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            Volatile.Write(ref _lastSyncMs, ms);
            double prevAvg = Volatile.Read(ref _avgSyncMs);
            Volatile.Write(ref _avgSyncMs, prevAvg <= 0 ? ms : (prevAvg * 0.8 + ms * 0.2));

            Latest = snap;

            var app = System.Windows.Application.Current;
            if (app is not null && !app.Dispatcher.HasShutdownStarted)
                _ = app.Dispatcher.BeginInvoke(() => SnapshotUpdated?.Invoke());

            return snap;
        }
        catch (Exception ex)
        {
            LogService.Warn("WindowSnapshotService", "RefreshNowAsync failed", ex);
            return Latest;
        }
        finally
        {
            Interlocked.Exchange(ref _isRefreshing, 0);
        }
    }
}
