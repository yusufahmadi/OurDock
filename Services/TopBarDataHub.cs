using System.Diagnostics;
using System.Windows;
using OurDock.Models;

namespace OurDock.Services;

public sealed record TopBarSnapshot(
    SystemStatusSnapshot Stats,
    MediaNowPlaying Media,
    NetworkSnapshot? Network,
    int VolumePercent,
    bool IsMuted,
    (string AppName, string ExePath, IntPtr Hwnd) Foreground,
    bool IsPowerSaving);

/// <summary>
/// Shared background polling hub so multiple TopBarWindow instances share a single
/// sampling loop instead of multiplying CPU, COM, SMTC, and network queries per monitor.
/// </summary>
public static class TopBarDataHub
{
    private static readonly object Sync = new();
    private static readonly HashSet<TopBarWindow> Subscribers = [];
    private static readonly SystemStatusService StatusService = new();
    private static CancellationTokenSource? _cts;
    private static int _isSampling;
    private static DateTime _lastMediaPollUtc = DateTime.MinValue;
    private static MediaNowPlaying _cachedMedia = new(false, false, string.Empty, string.Empty);
    private static double _lastSampleMs;
    private static double _avgSampleMs;
    private static bool _audioSubscribed;
    private static bool _mediaSubscribed;
    private static bool _powerSavingEnabled = true;

    public static TopBarSnapshot Latest { get; private set; } = new(
        new SystemStatusSnapshot(0, 0, null, false),
        new MediaNowPlaying(false, false, string.Empty, string.Empty),
        null,
        0,
        false,
        ("Desktop", string.Empty, IntPtr.Zero),
        false);

    public static double LastSampleMs => Volatile.Read(ref _lastSampleMs);
    public static double AvgSampleMs => Volatile.Read(ref _avgSampleMs);

    public static event Action<TopBarSnapshot>? Updated;
    public static event Action<int, bool, bool>? VolumeChanged;

    public static void SetPowerSavingEnabled(bool enabled)
    {
        Volatile.Write(ref _powerSavingEnabled, enabled);
    }

    public static bool IsPowerSavingActive()
    {
        if (!Volatile.Read(ref _powerSavingEnabled))
            return false;
        return PowerService.IsOnBatteryOrEnergySaver();
    }

    public static void Subscribe(TopBarWindow bar)
    {
        bool shouldStart = false;
        lock (Sync)
        {
            Subscribers.Add(bar);
            if (_cts is null)
            {
                _cts = new CancellationTokenSource();
                shouldStart = true;
            }
        }

        if (shouldStart)
        {
            EnsureEventHooks();
            _ = RunLoopAsync(_cts!.Token);
        }
    }

    public static void Unsubscribe(TopBarWindow bar)
    {
        CancellationTokenSource? toCancel = null;
        lock (Sync)
        {
            Subscribers.Remove(bar);
            if (Subscribers.Count == 0 && _cts is not null)
            {
                toCancel = _cts;
                _cts = null;
            }
        }

        if (toCancel is not null)
        {
            try { toCancel.Cancel(); } catch { }
            toCancel.Dispose();
        }
    }

    public static void TriggerRefresh()
    {
        _ = SampleOnceAsync(forceMedia: true);
    }

    private static void EnsureEventHooks()
    {
        if (!_audioSubscribed)
        {
            _audioSubscribed = true;
            AudioService.VolumeChanged += OnAudioVolumeChanged;
        }

        if (!_mediaSubscribed)
        {
            _mediaSubscribed = true;
            MediaSessionService.SessionChanged += OnMediaSessionChanged;
        }
    }

    private static void OnAudioVolumeChanged(int percent, bool isMuted, bool isExternal)
    {
        var latest = Latest;
        Latest = latest with { VolumePercent = percent, IsMuted = isMuted };
        var app = System.Windows.Application.Current;
        if (app is null) return;
        app.Dispatcher.BeginInvoke(() =>
        {
            VolumeChanged?.Invoke(percent, isMuted, isExternal);
            Updated?.Invoke(Latest);
        });
    }

    private static void OnMediaSessionChanged()
    {
        _lastMediaPollUtc = DateTime.MinValue;
        _ = SampleOnceAsync(forceMedia: true);
        _ = RefreshDelayedThumbnailAsync();
    }

    private static async Task RefreshDelayedThumbnailAsync()
    {
        try
        {
            await Task.Delay(750);
            _lastMediaPollUtc = DateTime.MinValue;
            await SampleOnceAsync(forceMedia: true);
        }
        catch { }
    }

    private static async Task RunLoopAsync(CancellationToken ct)
    {
        await SampleOnceAsync(forceMedia: true);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                int delayMs = IsPowerSavingActive() ? 2000 : 1000;
                await Task.Delay(delayMs, ct);
            }
            catch (TaskCanceledException)
            {
                break;
            }

            if (ct.IsCancellationRequested) break;
            await SampleOnceAsync(forceMedia: false);
        }
    }

    private static async Task SampleOnceAsync(bool forceMedia)
    {
        if (Interlocked.Exchange(ref _isSampling, 1) == 1)
            return;

        var sw = Stopwatch.StartNew();
        try
        {
            bool powerSaving = IsPowerSavingActive();

            var (stats, media, net, volState, fg) = await Task.Run(async () =>
            {
                var snapshot = StatusService.Sample();
                var v = AudioService.GetVolumeState();
                var fgInfo = SystemStatusService.GetForegroundAppInfo(IntPtr.Zero, IntPtr.Zero);

                MediaNowPlaying nowPlaying = _cachedMedia;
                if (forceMedia || (DateTime.UtcNow - _lastMediaPollUtc).TotalSeconds >= (powerSaving ? 8 : 5))
                {
                    var mediaTask = MediaSessionService.GetNowPlayingAsync();
                    var completed = await Task.WhenAny(mediaTask, Task.Delay(1200));
                    if (completed == mediaTask)
                        nowPlaying = await mediaTask;
                    _cachedMedia = nowPlaying;
                    _lastMediaPollUtc = DateTime.UtcNow;
                }
                else if (nowPlaying.HasSession && nowPlaying.IsPlaying)
                {
                    var elapsedSincePoll = DateTime.UtcNow - _lastMediaPollUtc;
                    if (elapsedSincePoll > TimeSpan.Zero)
                    {
                        var nextPos = nowPlaying.Position + elapsedSincePoll;
                        if (nowPlaying.Duration > TimeSpan.Zero && nextPos > nowPlaying.Duration)
                            nextPos = nowPlaying.Duration;
                        nowPlaying = nowPlaying with { Position = nextPos };
                    }
                }

                var netSnap = NetworkStatusService.GetStatus();
                return (snapshot, nowPlaying, netSnap, v, fgInfo);
            });

            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            Volatile.Write(ref _lastSampleMs, ms);
            double prevAvg = Volatile.Read(ref _avgSampleMs);
            Volatile.Write(ref _avgSampleMs, prevAvg <= 0 ? ms : (prevAvg * 0.8 + ms * 0.2));

            var snap = new TopBarSnapshot(stats, media, net, volState.Percent, volState.IsMuted, fg, powerSaving);
            Latest = snap;

            var app = System.Windows.Application.Current;
            if (app is not null && !app.Dispatcher.HasShutdownStarted)
                _ = app.Dispatcher.BeginInvoke(() => Updated?.Invoke(snap));
        }
        catch (Exception ex)
        {
            LogService.Warn("TopBarDataHub", "SampleOnceAsync failed", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _isSampling, 0);
        }
    }
}
