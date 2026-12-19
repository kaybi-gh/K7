using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// State of the next-episode card shown over the credits
/// (<see cref="NextEpisodeOfferTiming.DuringCredits"/>), shared by the Blazor and native players.
/// The host feeds it every playhead update and draws the card while <see cref="IsVisible"/>.
/// The countdown follows those updates, so it stands still while the video is paused, and also
/// while the controls are on screen: the viewer is busy with something else.
/// </summary>
public sealed class NextEpisodeCreditsOffer
{
    public const int CountdownSeconds = 15;

    /// <summary>Shortest countdown, when the video has less than <see cref="CountdownSeconds"/> left.</summary>
    public const int MinimumCountdownSeconds = 5;

    /// <summary>How long before the outro the next episode is looked up, so the card is ready on time.</summary>
    public const double LookupLeadSeconds = 60;

    private enum LookupState
    {
        NotStarted,
        Running,
        Done
    }

    public enum ActionKind
    {
        None,

        /// <summary>The card appeared, disappeared or shows another second: draw again.</summary>
        Redraw,

        /// <summary>The countdown ran out: start <see cref="NextEpisode"/>.</summary>
        PlayNext
    }

    private LookupState _lookup;
    private bool _closed;
    private bool _leaving;
    private bool _counting;
    private double _remainingSeconds;
    private DateTime _lastUpdateUtc;

    public bool IsVisible { get; private set; }

    /// <summary>The card asks "still watching?" and does not count down.</summary>
    public bool AsksStillWatching { get; private set; }

    public int CountdownDurationSeconds { get; private set; }

    /// <summary>Seconds shown on the card, or null when it waits for the viewer.</summary>
    public int? SecondsLeft => _counting ? (int)Math.Ceiling(_remainingSeconds) : null;

    public LiteSerieEpisodeDto? NextEpisode { get; private set; }

    public static bool IsEnabled(VideoPlayerSettingsDto? settings) =>
        settings is
        {
            NextEpisodeOfferTiming: NextEpisodeOfferTiming.DuringCredits,
            NextEpisodeBehavior: not NextEpisodeBehavior.ClosePlayer
        };

    /// <summary>Another media plays: forget everything about the previous one.</summary>
    public void Reset()
    {
        Hide();
        _lookup = LookupState.NotStarted;
        _closed = false;
        _leaving = false;
        NextEpisode = null;
    }

    /// <summary>
    /// True once per media, shortly before its outro: the host then looks the next episode up and
    /// reports it with <see cref="CompleteLookup"/>.
    /// </summary>
    public bool TryBeginLookup(
        VideoPlayerSettingsDto? settings,
        IReadOnlyList<MediaSegmentDto>? segments,
        double timeSeconds)
    {
        if (_lookup != LookupState.NotStarted || !IsEnabled(settings) || segments is null)
            return false;

        var nearOutro = segments.Any(s =>
            s.Type == MediaSegmentType.Outro
            && timeSeconds >= s.StartMs / 1000.0 - LookupLeadSeconds
            && timeSeconds < s.EndMs / 1000.0);
        if (!nearOutro)
            return false;

        _lookup = LookupState.Running;
        return true;
    }

    /// <param name="nextEpisode">Null for a movie, the last episode, or a failed lookup.</param>
    public void CompleteLookup(LiteSerieEpisodeDto? nextEpisode)
    {
        _lookup = LookupState.Done;
        NextEpisode = nextEpisode;
    }

    /// <summary>
    /// Outro behavior to apply instead of the configured one. The card comes before the skip button
    /// and the automatic skip, which would hide it. Once closed, the viewer asked for the credits:
    /// the automatic skip becomes a button.
    /// </summary>
    public IntroSkipBehavior GetOutroBehavior(VideoPlayerSettingsDto settings)
    {
        // The player can still report the credits while the next episode loads.
        if (_leaving)
            return IntroSkipBehavior.Disabled;

        if (!IsEnabled(settings) || (_lookup == LookupState.Done && NextEpisode is null))
            return settings.OutroSkipBehavior;

        if (!_closed)
            return IntroSkipBehavior.Disabled;

        return settings.OutroSkipBehavior == IntroSkipBehavior.AutoSkip
            ? IntroSkipBehavior.ShowButton
            : settings.OutroSkipBehavior;
    }

    /// <param name="settings">Effective settings of the account.</param>
    /// <param name="activeSegment">Segment under the playhead, null while the clock is not trusted.</param>
    /// <param name="timeSeconds">Playhead.</param>
    /// <param name="durationSeconds">Duration of the video, 0 when unknown.</param>
    /// <param name="controlsVisible">The player controls are on screen.</param>
    /// <param name="shouldAskStillWatching">Asked once, when the card appears.</param>
    /// <param name="utcNow">Current time.</param>
    public ActionKind Update(
        VideoPlayerSettingsDto? settings,
        MediaSegmentDto? activeSegment,
        double timeSeconds,
        double durationSeconds,
        bool controlsVisible,
        Func<bool> shouldAskStillWatching,
        DateTime utcNow)
    {
        var offered = !_closed
            && NextEpisode is not null
            && IsEnabled(settings)
            && activeSegment?.Type == MediaSegmentType.Outro;

        if (!offered)
            return Hide() ? ActionKind.Redraw : ActionKind.None;

        if (!IsVisible)
        {
            IsVisible = true;
            var countsDown = settings!.NextEpisodeBehavior == NextEpisodeBehavior.PlayAfterCountdown;
            AsksStillWatching = countsDown && shouldAskStillWatching();
            _counting = countsDown && !AsksStillWatching;
            CountdownDurationSeconds = GetCountdownDuration(timeSeconds, durationSeconds);
            _remainingSeconds = CountdownDurationSeconds;
            _lastUpdateUtc = utcNow;
            return ActionKind.Redraw;
        }

        // A long gap between two updates is a pause or a stall, not time spent on the card.
        var elapsed = Math.Clamp((utcNow - _lastUpdateUtc).TotalSeconds, 0, 1);
        _lastUpdateUtc = utcNow;
        if (!_counting || controlsVisible)
            return ActionKind.None;

        var shown = SecondsLeft;
        _remainingSeconds = Math.Max(0, _remainingSeconds - elapsed);
        if (_remainingSeconds <= 0)
        {
            Leave();
            return ActionKind.PlayNext;
        }

        return SecondsLeft == shown ? ActionKind.None : ActionKind.Redraw;
    }

    /// <summary>
    /// The viewer answered, or the episode ended: the card does not come back for this media.
    /// Returns false when no card was visible.
    /// </summary>
    public bool Close()
    {
        if (!IsVisible)
            return false;

        _closed = true;
        return Hide();
    }

    /// <summary>
    /// The next episode starts from the card: nothing else is offered on the credits left behind.
    /// Returns false when no card was visible.
    /// </summary>
    public bool Leave()
    {
        var wasVisible = Close();
        _leaving |= wasVisible;
        return wasVisible;
    }

    /// <summary>The viewer is choosing on the card: keep it up without a countdown.</summary>
    public void StopCountdown() => _counting = false;

    private static int GetCountdownDuration(double timeSeconds, double durationSeconds) =>
        durationSeconds > 0
            ? (int)Math.Clamp(durationSeconds - timeSeconds, MinimumCountdownSeconds, CountdownSeconds)
            : CountdownSeconds;

    private bool Hide()
    {
        var wasVisible = IsVisible;
        IsVisible = false;
        AsksStillWatching = false;
        _counting = false;
        return wasVisible;
    }
}
