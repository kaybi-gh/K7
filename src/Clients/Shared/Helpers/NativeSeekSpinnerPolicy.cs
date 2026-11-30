using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Seek buffering shows a spinner over the last frame. Do not arm the startup black veil
/// or <c>_awaitingFirstFrame</c> or a keep-content Playing event hides the spinner immediately.
/// Exo / LibVLC own the first-frame signal. Video.js Playing must not lift a Direct veil.
/// </summary>
public static class NativeSeekSpinnerPolicy
{
    public const double SeekFirstFrameSlopSeconds = 2.5;
    public const double SeekSpinnerClockAdvanceSeconds = 0.75;
    public static readonly TimeSpan SeekFirstFrameHoldWindow = TimeSpan.FromSeconds(15);

    public static bool ShouldArmStartupVeil(bool dimBackground) => dimBackground;

    /// <summary>
    /// Video.js has no decoder first-frame callback. Exo and LibVLC do: ignore Playing
    /// or a keep-content / leftover HLS frame lifts the veil too early.
    /// </summary>
    public static bool ShouldLiftVeilOnPlaying(
        bool awaitingFirstFrame,
        bool seekSpinnerActive,
        bool decoderOwnsFirstFrame)
    {
        if (!awaitingFirstFrame || seekSpinnerActive || decoderOwnsFirstFrame)
            return false;

        return true;
    }

    /// <summary>
    /// Original HLS is remux video + often AAC audio. After a seek the last video frame
    /// stays on screen while ffmpeg writes the landing window. Do not drop the spinner
    /// on a keep-content Playing / first-frame at the old position.
    /// </summary>
    public static bool ShouldHoldUntilDecoderReachesSeek(bool isOriginalQuality, bool isHls) =>
        isOriginalQuality && isHls;

    /// <summary>
    /// Hold the startup veil only for an in-flight remux seek. A leftover target from
    /// the previous title would ignore the new first frame and leave the spinner up.
    /// </summary>
    public static bool ShouldHoldStartupFirstFrameForSeek(
        bool isOriginalQuality,
        bool isHls,
        bool hasSeekTarget,
        TimeSpan sinceSeek)
    {
        if (!hasSeekTarget || sinceSeek < TimeSpan.Zero || sinceSeek > SeekFirstFrameHoldWindow)
            return false;

        return ShouldHoldUntilDecoderReachesSeek(isOriginalQuality, isHls);
    }

    public static bool ShouldHideOnPlaying(
        bool isWindows,
        bool sawSeekBuffering,
        bool holdUntilDecoderReachesSeek = false) =>
        isWindows && sawSeekBuffering && !holdUntilDecoderReachesSeek;

    public static bool ShouldShowOnMidPlayBuffering(bool isWindows, bool awaitingFirstFrame) =>
        isWindows && !awaitingFirstFrame;

    public static bool ShouldHideAfterWindowsInstantSeek(PlaybackState stateAfterDelay) =>
        stateAfterDelay == PlaybackState.Playing;

    /// <summary>
    /// Windows Video.js often stays on waiting after frames and audio have started.
    /// A small forward clock step is playback. A resume seek jump is not.
    /// </summary>
    public static bool IsForwardPlaybackStep(double? previousClock, double currentClock)
    {
        if (previousClock is not double previous)
            return false;

        var delta = currentClock - previous;
        return delta >= 0.2 && delta <= 1.5;
    }

    public static bool ShouldPromoteWebBufferingToPlaying(
        double? previousClock,
        double currentClock,
        PlaybackState state) =>
        state is PlaybackState.Buffering or PlaybackState.Idle
        && IsForwardPlaybackStep(previousClock, currentClock);

    /// <summary>
    /// Hide once playback has moved forward from the landing point.
    /// A remux keep-frame still reports the old position, so that sample does not count.
    /// Buffer lead is not required: Video.js often plays at the end of the buffered range.
    /// </summary>
    public static bool ShouldHideSeekSpinnerOnClock(
        bool spinnerActive,
        bool awaitingFirstFrame,
        bool holdUntilDecoderReachesSeek,
        double seekTargetSeconds,
        double baselineSeconds,
        double currentSeconds)
    {
        if (!spinnerActive || awaitingFirstFrame || currentSeconds <= 0)
            return false;

        if (holdUntilDecoderReachesSeek
            && !ShouldAcceptSeekFirstFrame(currentSeconds, seekTargetSeconds))
            return false;

        if (double.IsNaN(baselineSeconds))
            return false;

        return currentSeconds - baselineSeconds >= SeekSpinnerClockAdvanceSeconds;
    }

    public static bool ShouldAcceptSeekFirstFrame(double decoderPositionSeconds, double seekTargetSeconds)
    {
        if (seekTargetSeconds < 0)
            return true;

        if (decoderPositionSeconds <= 0)
            return false;

        return Math.Abs(decoderPositionSeconds - seekTargetSeconds) <= SeekFirstFrameSlopSeconds;
    }
}
