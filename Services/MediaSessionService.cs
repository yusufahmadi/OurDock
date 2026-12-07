using Windows.Media.Control;

namespace OurDock.Services;

public sealed record MediaNowPlaying(bool HasSession, bool IsPlaying, string DisplayText);

public static class MediaSessionService
{
    public static async Task<MediaNowPlaying> GetNowPlayingAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is null)
                return new MediaNowPlaying(false, false, string.Empty);

            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var props = await session.TryGetMediaPropertiesAsync();
            string title = props?.Title?.Trim() ?? string.Empty;
            string artist = props?.Artist?.Trim() ?? string.Empty;

            string display = (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
                ? $"{artist} — {title}"
                : title;

            return new MediaNowPlaying(true, isPlaying, display);
        }
        catch
        {
            return new MediaNowPlaying(false, false, string.Empty);
        }
    }
}
