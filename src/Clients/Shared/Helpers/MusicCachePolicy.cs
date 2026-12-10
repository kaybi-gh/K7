using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Rules of the music cache: tracks fetched ahead of the queue so playback carries on through a
/// network gap (car, tunnel, server briefly down).
/// </summary>
public static class MusicCachePolicy
{
    public const int DefaultLookaheadWifi = 3;

    /// <summary>
    /// Two tracks (about 10-20 MB) keep several minutes of music without spending much data.
    /// Applies until the user picks a value, 0 included.
    /// </summary>
    public const int DefaultLookaheadMobile = 2;

    /// <summary>
    /// Lookahead starts once the current track is past its start, not in its last seconds:
    /// a late start left no time to fetch more than one track before the next one began.
    /// </summary>
    public const double LookaheadStartSeconds = 10;

    /// <summary>
    /// Buffer ahead of the play head under which cache downloads yield to the stream, and over
    /// which they resume. The gap keeps them from flapping on every position tick.
    /// </summary>
    public const double PauseBelowBufferedSeconds = 15;
    public const double ResumeFromBufferedSeconds = 30;

    public static bool ShouldStartLookahead(double currentTime, double duration) =>
        duration > 0
        && currentTime > 0
        && (currentTime >= LookaheadStartSeconds || currentTime / duration >= 0.8);

    /// <summary>
    /// Cache downloads wait only while the stream itself is short of data. Once the current track
    /// is fully loaded (or played from the device) or well ahead, the next tracks can download.
    /// An unknown buffer (platform that does not report it) keeps the stream first.
    /// </summary>
    public static bool ShouldPauseCacheDownloads(
        PlaybackState state,
        double currentTime,
        double bufferedTime,
        double duration,
        bool pausedNow)
    {
        if (state is not (PlaybackState.Playing or PlaybackState.Buffering))
            return false;

        if (state is PlaybackState.Buffering)
            return true;

        if (bufferedTime <= 0 || duration <= 0)
            return true;

        if (bufferedTime >= duration - 1)
            return false;

        var ahead = bufferedTime - currentTime;
        return pausedNow ? ahead < ResumeFromBufferedSeconds : ahead < PauseBelowBufferedSeconds;
    }
}
