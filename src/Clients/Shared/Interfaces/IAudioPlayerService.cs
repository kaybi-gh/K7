using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.Interfaces;

public interface IAudioPlayerService
{
    // Transport events
    event Func<Task>? PlayRequested;
    event Func<Task>? PauseRequested;
    event Func<Task>? StopRequested;
    event Func<double, Task>? SeekRequested;
    event Func<Task>? MuteRequested;
    event Func<Task>? UnmuteRequested;
    event Func<double, Task>? VolumeChangeRequested;

    // State change events
    event Action<PlayerSource>? SourceChanged;
    event Action? IsVisibleChanged;
    event Action<PlaybackState>? PlaybackStateChanged;
    event Action<double>? DurationChanged;
    event Action<double>? CurrentTimeChanged;
    event Action<double>? BufferedTimeChanged;
    event Action<double>? VolumeChanged;
    event Action<bool>? IsMutedChanged;

    // Queue events
    event Action? QueueChanged;
    event Action<AudioQueueItem?>? CurrentTrackChanged;
    event Action<RepeatMode>? RepeatModeChanged;
    event Action<bool>? ShuffleChanged;

    // Playback state
    PlaybackState PlaybackState { get; set; }
    double Duration { get; set; }
    double CurrentTime { get; set; }
    double BufferedTime { get; set; }
    double Volume { get; set; }
    bool IsMuted { get; set; }
    bool IsVisible { get; }

    // Queue state
    IReadOnlyList<AudioQueueItem> Queue { get; }
    IReadOnlyList<AudioQueueItem> PlayHistory { get; }
    /// <summary>
    /// Queue / notification title. During a crossfade this is already the incoming track.
    /// Prefer this over <see cref="CurrentDisplayedTrack"/> for skip, progress, and now-playing.
    /// </summary>
    AudioQueueItem? CurrentPlayingTrack { get; }
    /// <summary>
    /// Track shown in the in-app player (title, cover, rating). During a crossfade
    /// blend this stays on the outgoing track until the handoff completes.
    /// </summary>
    AudioQueueItem? CurrentDisplayedTrack { get; }
    /// <summary>Alias of <see cref="CurrentPlayingTrack"/>.</summary>
    AudioQueueItem? CurrentTrack { get; }
    int CurrentIndex { get; }
    RepeatMode Repeat { get; }
    bool Shuffle { get; }
    string? ActiveRadioTitle { get; }
    /// <summary>
    /// Name of a queue whose origin has no id (similar tracks, suggestions). Another queue clears it.
    /// </summary>
    string? QueueTitle { get; }
    Guid? ActivePlaylistId { get; }
    MusicSessionSourceKind SessionSource { get; }
    Guid? SessionSourceId { get; }
    int ShuffleSeed { get; }
    event Action? ActiveRadioChanged;
    event Action? ActivePlaylistChanged;
    event Action? RestoredPlaybackStarted;
    /// <summary>
    /// True after a paused restore until the user starts playback.
    /// </summary>
    bool IsAwaitingRestoredPlay { get; }

    /// <summary>
    /// True when playback reached the end of the queue and nothing follows.
    /// </summary>
    bool IsQueueExhausted { get; }

    // Transport controls
    void Play();
    void Pause();
    void Stop();
    /// <summary>
    /// Keep the current track position so the next <see cref="Play"/> seeks back to it.
    /// Used when video hides the music player.
    /// </summary>
    void HoldResumePosition();
    void ForceIdle();
    void Seek(double time);
    void Mute();
    void Unmute();
    void SetVolume(double volume);

    // Queue management
    Task PlayTrackAsync(AudioQueueItem track, CancellationToken cancellationToken = default);
    Task PlayTracksAsync(
        IEnumerable<AudioQueueItem> tracks,
        int startIndex = 0,
        Guid? playlistId = null,
        MusicSessionSourceKind sourceKind = MusicSessionSourceKind.AdHoc,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default);
    /// <summary>Enable shuffle and start playback on a random track.</summary>
    Task PlayShuffledAsync(
        IEnumerable<AudioQueueItem> tracks,
        Guid? playlistId = null,
        MusicSessionSourceKind sourceKind = MusicSessionSourceKind.AdHoc,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default);
    void RestorePaused(MusicSessionSnapshotDto snapshot, bool replace = false);
    /// <summary>
    /// Build the current restored track source without starting playback.
    /// Returns null when nothing is waiting to resume.
    /// </summary>
    Task<PlayerSource?> ResolveRestoredSourceAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Mark the restored item as prepared so the next Play uses the native player.
    /// </summary>
    void CompleteRestoredPrepare();
    void ReplaceQueueFromSource(IReadOnlyList<AudioQueueItem> tracks, Guid currentMediaId, bool shuffle, int shuffleSeed);
    Task PlayRadioAsync(IEnumerable<AudioQueueItem> tracks, string radioTitle, int startIndex = 0, CancellationToken cancellationToken = default);
    void SetQueueTitle(string? title);
    void AddToQueue(AudioQueueItem track);
    void AddToQueue(IReadOnlyList<AudioQueueItem> tracks);
    void AddToQueueNext(AudioQueueItem track);
    void RemoveFromQueue(int index);
    void ClearQueue();

    // Navigation
    Task SkipToIndexAsync(int index, CancellationToken cancellationToken = default);
    /// <summary>
    /// Skip the current queue / notification title. During a crossfade handoff
    /// that title is already the incoming track.
    /// </summary>
    Task NextAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Restart the displayed title if it has played more than 3s, otherwise go
    /// to the previous title. During a crossfade handoff the displayed title is
    /// the incoming track (notification), so Previous returns to the outgoing one.
    /// </summary>
    Task PreviousAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Align the in-memory queue index with an external player (ExoPlayer / Android Auto)
    /// that already switched tracks. Does not fire <see cref="SourceChanged"/>.
    /// </summary>
    void SyncCurrentIndexFromExternalPlayer(int index);

    // Modes
    void ToggleShuffle();
    void SetShuffle(bool enabled);
    void CycleRepeatMode();
    void SetRepeat(RepeatMode mode);

    // Crossfade
    bool AdaptiveCrossfade { get; }
    double CrossfadeDuration { get; }
    double CrossfadeTriggerWindow { get; }
    event Func<PlayerSource, double, Task>? CrossfadeRequested;
    event Action? CrossfadeDurationChanged;
    event Func<PlayerSource, Task>? GaplessPrebufferRequested;
    void ToggleAdaptiveCrossfade();
    void SetCrossfadeDuration(double seconds);
    Task OnCrossfadeNeededAsync(CancellationToken cancellationToken = default);
    void NotifyCrossfadeCompleted();
    Task OnGaplessPrebufferNeededAsync(CancellationToken cancellationToken = default);

    // Loudness normalization
    bool LoudnessEnabled { get; }
    double LoudnessTargetLufs { get; }
    double LoudnessPreampDb { get; }
    bool LimiterEnabled { get; }
    void SetLoudnessEnabled(bool enabled);
    void SetLoudnessTargetLufs(double lufs);
    void SetLoudnessPreampDb(double db);
    void SetLimiterEnabled(bool enabled);
    event Action? LoudnessSettingsChanged;

    // Equalizer
    bool EqEnabled { get; }
    double[] EqBands { get; }
    string? EqPresetName { get; }
    void SetEqEnabled(bool enabled);
    void SetEqBands(double[] bands);
    void SetEqPresetName(string? name);
    event Action? EqSettingsChanged;

    // Full screen
    bool IsFullScreenVisible { get; }
    bool ShowFullscreenOnPlay { get; }
    event Action? IsFullScreenVisibleChanged;
    void ToggleFullScreen();
    void SetShowFullscreenOnPlay(bool enabled);

    // Player UX preferences
    int SkipBackSeconds { get; }
    int SkipForwardSeconds { get; }
    bool KeepScreenOn { get; }
    void SetSkipBackSeconds(int seconds);
    void SetSkipForwardSeconds(int seconds);
    void SetKeepScreenOn(bool enabled);
    event Action? PlayerUxSettingsChanged;

    // Visibility
    Task ShowAsync();
    Task HideAsync();

    // Called by the component when the current track finishes playing
    Task OnTrackEndedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reset crossfade/gapless flags and reload the current track after a native MediaFailed
    /// (e.g. SourceNotSupported) so playback can recover without restarting the app.
    /// </summary>
    Task RecoverAfterNativePlaybackFailureAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Called by the web player when the current track cannot play. Loads it once more at the
    /// same position, then skips to the next track. Stops after several failed tracks in a row.
    /// </summary>
    Task OnPlaybackFailedAsync(string? detail, CancellationToken cancellationToken = default);

    /// <summary>Raised with the technical reason when a track is given up, before the skip.</summary>
    event Action<AudioQueueItem, string>? TrackPlaybackFailed;

    // Sleep timer: finish the current track (with fade), then pause
    bool StopAfterCurrentTrack { get; }
    void RequestStopAfterCurrentTrack();
    void ClearStopAfterCurrentTrack();
    event Action? StopAfterCurrentTrackCompleted;

    /// <summary>Ramp output gain to silence over the given duration (does not change Volume UI).</summary>
    event Func<double, Task>? FadeOutRequested;

    /// <summary>Restore output gain after a sleep-timer fade.</summary>
    event Func<Task>? FadeResetRequested;
}
