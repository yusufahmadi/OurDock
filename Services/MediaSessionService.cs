using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace OurDock.Services;

public sealed record MediaNowPlaying(
    bool HasSession,
    bool IsPlaying,
    string DisplayText,
    string SourceAppId = "",
    string Title = "",
    string Artist = "",
    string Album = "",
    TimeSpan Position = default,
    TimeSpan Duration = default,
    ImageSource? Thumbnail = null);

public static class MediaSessionService
{
    private static GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
    private static GlobalSystemMediaTransportControlsSession? _hookedSession;
    private static bool _managerHooked;
    private static string _lastThumbKey = string.Empty;
    private static ImageSource? _lastThumbImage;
    private static DateTime _lastThumbSetUtc = DateTime.MinValue;
    private static DateTime _lastTrackKeyChangeUtc = DateTime.MinValue;
    private static string _lastTrackKey = string.Empty;

    public static event Action? SessionChanged;

    private static void HookManager(GlobalSystemMediaTransportControlsSessionManager? manager)
    {
        if (manager is null || _managerHooked) return;
        _managerHooked = true;
        try
        {
            manager.CurrentSessionChanged += (_, _) =>
            {
                _lastThumbKey = string.Empty;
                _lastThumbImage = null;
                try { HookSession(manager.GetCurrentSession()); } catch { }
                SessionChanged?.Invoke();
            };
        }
        catch { }
    }

    private static void HookSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(_hookedSession, session)) return;
        if (_hookedSession is not null)
        {
            try
            {
                _hookedSession.PlaybackInfoChanged -= OnSessionPlaybackChanged;
                _hookedSession.MediaPropertiesChanged -= OnSessionMediaPropsChanged;
            }
            catch { }
        }
        _hookedSession = session;
        if (_hookedSession is not null)
        {
            try
            {
                _hookedSession.PlaybackInfoChanged += OnSessionPlaybackChanged;
                _hookedSession.MediaPropertiesChanged += OnSessionMediaPropsChanged;
            }
            catch { }
        }
    }

    private static void OnSessionPlaybackChanged(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e)
        => SessionChanged?.Invoke();

    private static void OnSessionMediaPropsChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e)
    {
        _lastThumbKey = string.Empty;
        SessionChanged?.Invoke();
    }

    public static async Task<MediaNowPlaying> GetNowPlayingAsync()
    {
        try
        {
            if (_sessionManager is null)
            {
                _sessionManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                HookManager(_sessionManager);
            }
            var session = _sessionManager?.GetCurrentSession();
            HookSession(session);
            if (session is null)
                return new MediaNowPlaying(false, false, string.Empty, string.Empty);

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var props = await session.TryGetMediaPropertiesAsync();
            string title = props?.Title?.Trim() ?? string.Empty;
            string artist = props?.Artist?.Trim() ?? string.Empty;
            string album = props?.AlbumTitle?.Trim() ?? string.Empty;
            string sourceAppId = session.SourceAppUserModelId ?? string.Empty;

            var timeline = session.GetTimelineProperties();
            TimeSpan start = timeline?.StartTime ?? TimeSpan.Zero;
            TimeSpan end = timeline?.EndTime ?? TimeSpan.Zero;
            TimeSpan pos = timeline?.Position ?? TimeSpan.Zero;
            TimeSpan duration = end > start ? end - start : TimeSpan.Zero;
            TimeSpan elapsed = pos > start ? pos - start : TimeSpan.Zero;
            if (isPlaying && timeline is not null && timeline.LastUpdatedTime > DateTimeOffset.MinValue)
            {
                var delta = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                if (delta > TimeSpan.Zero)
                    elapsed += delta;
            }
            if (duration > TimeSpan.Zero && elapsed > duration)
                elapsed = duration;

            string display = (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
                ? $"{artist} — {title}"
                : title;

            ImageSource? thumb = null;
            string thumbKey = $"{sourceAppId}|{title}|{artist}";
            if (!string.Equals(thumbKey, _lastTrackKey, StringComparison.Ordinal))
            {
                _lastTrackKey = thumbKey;
                _lastTrackKeyChangeUtc = DateTime.UtcNow;
                _lastThumbKey = string.Empty;
            }

            // Re-read thumbnail briefly after track change in case browser updates cover art after title
            bool withinLateArtWindow = (DateTime.UtcNow - _lastTrackKeyChangeUtc).TotalSeconds < 3.0
                                       && (DateTime.UtcNow - _lastThumbSetUtc).TotalMilliseconds > 450;

            if (!withinLateArtWindow &&
                string.Equals(thumbKey, _lastThumbKey, StringComparison.Ordinal) &&
                _lastThumbImage is not null)
            {
                thumb = _lastThumbImage;
            }
            else if (props?.Thumbnail is not null)
            {
                thumb = await LoadThumbnailAsync(props.Thumbnail);
                if (thumb is not null)
                {
                    _lastThumbKey = thumbKey;
                    _lastThumbImage = thumb;
                    _lastThumbSetUtc = DateTime.UtcNow;
                }
            }
            else
            {
                _lastThumbKey = string.Empty;
                _lastThumbImage = null;
            }

            return new MediaNowPlaying(
                HasSession: true,
                IsPlaying: isPlaying,
                DisplayText: display,
                SourceAppId: sourceAppId,
                Title: title,
                Artist: artist,
                Album: album,
                Position: elapsed,
                Duration: duration,
                Thumbnail: thumb);
        }
        catch
        {
            _sessionManager = null;
            return new MediaNowPlaying(false, false, string.Empty, string.Empty);
        }
    }

    private static async Task<ImageSource?> LoadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference thumbRef)
    {
        try
        {
            using var winStream = await thumbRef.OpenReadAsync();
            using var netStream = winStream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms);
            ms.Position = 0;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 128;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static bool FocusSessionApp(string? sourceAppId)
    {
        if (string.IsNullOrWhiteSpace(sourceAppId))
            return false;

        string token = sourceAppId.Trim();
        int bangIdx = token.IndexOf('!');
        if (bangIdx > 0)
            token = token[(bangIdx + 1)..];
        if (token.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            token = Path.GetFileNameWithoutExtension(token);

        var windows = WindowTracker.GetRunningWindows();
        var match = windows.FirstOrDefault(w =>
            (!string.IsNullOrEmpty(w.ExecutablePath) &&
             Path.GetFileNameWithoutExtension(w.ExecutablePath).Contains(token, StringComparison.OrdinalIgnoreCase)) ||
            w.ProcessName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
            w.Title.Contains(token, StringComparison.OrdinalIgnoreCase));

        if (match is null)
            return false;

        WindowTracker.ActivateOrToggleWindow(match.Handle);
        return true;
    }
}
