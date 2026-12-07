using System.IO;
using Windows.Media.Control;

namespace OurDock.Services;

public sealed record MediaNowPlaying(
    bool HasSession,
    bool IsPlaying,
    string DisplayText,
    string SourceAppId = "");

public static class MediaSessionService
{
    public static async Task<MediaNowPlaying> GetNowPlayingAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is null)
                return new MediaNowPlaying(false, false, string.Empty, string.Empty);

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var props = await session.TryGetMediaPropertiesAsync();
            string title = props?.Title?.Trim() ?? string.Empty;
            string artist = props?.Artist?.Trim() ?? string.Empty;

            string display = (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
                ? $"{artist} — {title}"
                : title;

            return new MediaNowPlaying(true, isPlaying, display, session.SourceAppUserModelId ?? string.Empty);
        }
        catch
        {
            return new MediaNowPlaying(false, false, string.Empty, string.Empty);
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
