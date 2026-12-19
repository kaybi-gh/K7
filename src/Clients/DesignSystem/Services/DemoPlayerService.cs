using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;

namespace K7.Clients.DesignSystem.Services;

public sealed class DemoPlayerService : IPlayerService
{
    // Control events - wired to VideoPlayer component
    public event Func<Task>? PlayRequested;
    public event Func<Task>? PauseRequested;
    public event Func<Task>? StopRequested;
    public event Func<double, Task>? SeekRequested;
    public event Func<Task>? EnterFullScreenRequested;
    public event Func<Task>? ExitFullScreenRequested;
    public event Func<Task>? MuteRequested;
    public event Func<Task>? UnmuteRequest;
    public event Func<double, Task>? VolumeChangeRequested;
    public event Func<double, Task>? PlaybackRateChangeRequested;
    public event Action<AspectRatioMode>? AspectRatioModeChangeRequested;
    public event Action<PlayerSource>? SourceChanged;
    public event Action? IsVisibleChanged;

    // Unused in demo context
#pragma warning disable CS0067
    public event Action<string>? SwitchAudioTrackRequested;
    public event Action<string?>? SwitchSubtitleTrackRequested;

    // State feedback events - fired back by VideoPlayer via [JSInvokable]
    public event Action<bool>? IsFullScreenChanged;
    public event Action<PlaybackState>? PlaybackStateChanged;
    public event Action<double>? DurationChanged;
    public event Action<double>? CurrentTimeChanged;
    public event Action<double>? BufferedTimeChanged;
    public event Action<double>? VolumeChanged;
    public event Action<double>? PlaybackRateChanged;
    public event Action<bool>? IsMutedChanged;
    public event Action<AudioFileTrackDto?>? AudioTrackChanged;
    public event Action<SubtitleFileTrackDto?>? SubtitleTrackChanged;
    public event Action? SubtitleTracksChanged;
    public event Action<VideoQualityOption?>? QualityChanged;
    public event Action<VideoQualityOption?>? RenditionLockRequested;
    public event Action<AspectRatioMode>? AspectRatioModeChanged;
    public event Action? BackPressed;
    public event Action? PlaybackStartFailed;
#pragma warning restore CS0067

    public string? PlaybackStartFailureMessageKey { get; private set; }

    public IReadOnlyList<AudioFileTrackDto> AudioTracks => [];
    public AudioFileTrackDto? SelectedAudioTrack => null;
    public IReadOnlyList<SubtitleFileTrackDto> SubtitleTracks => [];
    public SubtitleFileTrackDto? SelectedSubtitleTrack => null;
    public IReadOnlyList<VideoQualityOption> AvailableQualities => [];
    public VideoQualityOption? SelectedQuality => null;
    public bool HlsLadderReady => false;
    public void NotifyHlsLadder(int variantCount) { }

    public bool IsVisible { get; private set; }
    public PlayerSource Source { get; set; } = new();
    public PlaybackState PlaybackState { get; set; } = PlaybackState.Idle;
    public bool IsFullScreen { get; set; }
    public double Duration { get; set; }

    // Raised on every change like the real players: the seek bar only redraws on this event.
    public double CurrentTime
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            CurrentTimeChanged?.Invoke(value);
        }
    }

    public double BufferedTime { get; set; }
    public double Volume { get; set; } = 1.0;
    public double PlaybackRate { get; set; } = 1.0;
    public bool IsMuted { get; set; }
    public AspectRatioMode AspectRatio => AspectRatioMode.Fit;

    public void Play() => _ = PlayRequested?.Invoke();
    public void Pause() => _ = PauseRequested?.Invoke();
    public void Stop() => _ = StopRequested?.Invoke();
    public void Seek(double time) => _ = SeekRequested?.Invoke(time);
    public void Mute() => _ = MuteRequested?.Invoke();
    public void Unmute() => _ = UnmuteRequest?.Invoke();
    public void SetVolume(double volume) => _ = VolumeChangeRequested?.Invoke(volume);
    public void SetPlaybackRate(double rate)
    {
        PlaybackRate = rate;
        _ = PlaybackRateChangeRequested?.Invoke(rate);
    }
    public void EnterFullScreen() => _ = EnterFullScreenRequested?.Invoke();
    public void ExitFullScreen() => _ = ExitFullScreenRequested?.Invoke();
    public void SetAspectRatioMode(AspectRatioMode mode) => AspectRatioModeChangeRequested?.Invoke(mode);
    public double GetResumePosition() => CurrentTime;

    public Task ShowAsync()
    {
        IsVisible = true;
        IsVisibleChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task HideAsync()
    {
        IsVisible = false;
        IsVisibleChanged?.Invoke();
        return Task.CompletedTask;
    }

    // Sync audio player state into SeekBar (which reads IPlayerService)
    public void FireAudioState(double duration, double currentTime, K7.Server.Domain.Enums.PlaybackState state)
    {
        Duration = duration;
        CurrentTime = currentTime;
        PlaybackState = state;
        DurationChanged?.Invoke(duration);
        PlaybackStateChanged?.Invoke(state);
    }

    public async Task PlayFromUrlAsync(string url, string mimeType, Guid? mediaId = null, string? coverUrl = null)
    {
        Source = new PlayerSource { Url = url, MimeType = mimeType, MediaId = mediaId, CoverUrl = coverUrl };
        SourceChanged?.Invoke(Source);

        IsVisible = true;
        IsVisibleChanged?.Invoke();

        // VideoPlayer.PlayAsync() will set _playPending=true since it isn't initialized yet;
        // the flag is then picked up in OnAfterRenderAsync to autoplay.
        if (PlayRequested is not null)
            await PlayRequested.Invoke();
    }

    public Task PlayIndexedFileAsync(Guid indexedFileId, IEnumerable<AudioFileTrackDto> audioTracks, IEnumerable<SubtitleFileTrackDto>? subtitleTracks = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, VideoResolutionIdentifier? videoResolution = null, string? thumbnailsUrl = null, Guid? mediaId = null, string? title = null, string? coverUrl = null, double? startPosition = null, IReadOnlyList<ChapterMarkerDto>? chapters = null, double? durationSeconds = null, Guid? libraryId = null, string? filePath = null, string? originalLanguage = null, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PlayRemoteIndexedFileAsync(Guid remoteFileId, IEnumerable<AudioFileTrackDto> audioTracks, IEnumerable<SubtitleFileTrackDto>? subtitleTracks = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, VideoResolutionIdentifier? videoResolution = null, string? thumbnailsUrl = null, Guid? mediaId = null, string? title = null, string? coverUrl = null, double? startPosition = null, string? originalLanguage = null, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public void SetSubtitleTracks(IEnumerable<SubtitleFileTrackDto>? tracks) { }

    public Task ChangeAudioTrackAsync(AudioFileTrackDto track, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task ChangeSubtitleTrackAsync(SubtitleFileTrackDto? track, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task ChangeQualityAsync(VideoQualityOption? quality, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<bool> TryRecoverPlaybackStartAsync(bool allowQualityLadder = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> TryRecoverHlsAudioRemuxAsync(string? errorMessage, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task AbortPlaybackStartAsync(string? messageKey = null, CancellationToken cancellationToken = default)
    {
        PlaybackStartFailureMessageKey = messageKey ?? "StreamPlaybackFailed";
        return Task.CompletedTask;
    }

    public event Action? PlayerUxSettingsChanged;
    public VideoPlayerSettingsDto? VideoPlayerUxSettings { get; private set; }
    public int SkipBackSeconds { get; private set; } = 10;
    public int SkipForwardSeconds { get; private set; } = 10;

    public void ApplyExternalClock(double positionSeconds, double? durationSeconds, PlaybackState state)
    {
        if (durationSeconds is > 1)
            Duration = durationSeconds.Value;

        CurrentTime = Math.Max(0, positionSeconds);
        PlaybackState = state;
    }

    public void SetTranscodeAllowed(bool allowed)
    {
    }

    public bool ScreenSleepAllowed { get; private set; }

    public event Action? ScreenSleepAllowedChanged;

    public void SetScreenSleepAllowed(bool allowed)
    {
        if (ScreenSleepAllowed == allowed)
            return;

        ScreenSleepAllowed = allowed;
        ScreenSleepAllowedChanged?.Invoke();
    }

    public void ApplyVideoPlayerUxSettings(VideoPlayerSettingsDto settings)
    {
        VideoPlayerUxSettings = settings;
        SkipBackSeconds = Math.Max(1, settings.SkipBackSeconds);
        SkipForwardSeconds = Math.Max(1, settings.SkipForwardSeconds);
        PlayerUxSettingsChanged?.Invoke();
    }

    public void SetSkipBackSeconds(int seconds)
    {
        SkipBackSeconds = Math.Max(1, seconds);
        PlayerUxSettingsChanged?.Invoke();
    }

    public void SetSkipForwardSeconds(int seconds)
    {
        SkipForwardSeconds = Math.Max(1, seconds);
        PlayerUxSettingsChanged?.Invoke();
    }
}
