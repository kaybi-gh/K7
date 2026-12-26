using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Interfaces;

namespace K7.Clients.Web.Services;

public class PlayerService(
    IStreamUriService streamUriService,
    IDeviceStorageService deviceStorageService,
    IUserPreferencesService userPreferencesService,
    IConnectivityService connectivityService,
    IFeatureAccessService featureAccessService) : IPlayerService
{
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
#pragma warning disable CS0067 // Reserved for muxed/container audio track switching; demuxed HLS reloads the manifest instead.
    public event Action<string>? SwitchAudioTrackRequested;
#pragma warning restore CS0067
    public event Action<string?>? SwitchSubtitleTrackRequested;
    public event Action<AspectRatioMode>? AspectRatioModeChangeRequested;

#pragma warning disable CS0067
    public event Action<PlayerSource>? SourceChanged;
    public event Action? IsVisibleChanged;
#pragma warning restore CS0067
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

    public string? PlaybackStartFailureMessageKey { get; private set; }

    public PlayerSource Source { get; set
        {
            if (field != value)
            {
                field = value;
                CurrentTime = 0;
                Duration = value.KnownDurationSeconds is double known && known > 1
                    ? known
                    : 0;
                BufferedTime = 0;
                PlaybackState = PlaybackState.Idle;
                SourceChanged?.Invoke(value);
            }
        } } = new();

    public bool IsVisible { get; private set; } = false;

    public PlaybackState PlaybackState { get; set
        {
            if (!NativeVideoPlaybackEnd.ShouldApplyPlaybackState(field, value))
                return;

            field = value;
            PlaybackStateChanged?.Invoke(value);
        } } = PlaybackState.Unknown;

    public bool IsFullScreen { get; set
        {
            if (field != value)
            {
                field = value;
                IsFullScreenChanged?.Invoke(value);
            }
        } } = false;

    public double Duration { get; set
        {
            if (field != value)
            {
                field = value;
                DurationChanged?.Invoke(value);
            }
        } } = 0;

    private double _lastKnownPlaybackTime;

    public double CurrentTime { get; set
        {
            if (field != value)
            {
                field = value;
                if (value > 1)
                    _lastKnownPlaybackTime = value;
                CurrentTimeChanged?.Invoke(value);
            }
        } } = 0;

    public double BufferedTime { get; set
        {
            if (field != value)
            {
                field = value;
                BufferedTimeChanged?.Invoke(value);
            }
        } } = 0;

    public double Volume { get; set
        {
            if (field != value)
            {
                field = value;
                deviceStorageService.Set(PreferenceKeys.PLAYER_VOLUME, value);
                VolumeChanged?.Invoke(value);
            }
        } } = deviceStorageService.Get(PreferenceKeys.PLAYER_VOLUME, 1);

    public double PlaybackRate { get; set
        {
            if (field != value)
            {
                field = value;
                deviceStorageService.Set(PreferenceKeys.PLAYER_PLAYBACK_RATE, value);
                PlaybackRateChanged?.Invoke(value);
            }
        } } = deviceStorageService.Get(PreferenceKeys.PLAYER_PLAYBACK_RATE, 1);

    public bool IsMuted { get; set
        {
            if (field != value)
            {
                field = value;
                deviceStorageService.Set(PreferenceKeys.PLAYER_IS_MUTED, value);
                IsMutedChanged?.Invoke(value);
            }
        } } = deviceStorageService.Get(PreferenceKeys.PLAYER_IS_MUTED, false);

    public event Action? PlayerUxSettingsChanged;

    private VideoPlayerSettingsDto? _videoPlayerUxSettings;
    public VideoPlayerSettingsDto? VideoPlayerUxSettings => _videoPlayerUxSettings;

    private int _skipBackSeconds = deviceStorageService.Get(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS, 10);
    public int SkipBackSeconds => _skipBackSeconds;

    private int _skipForwardSeconds = deviceStorageService.Get(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS, 10);
    public int SkipForwardSeconds => _skipForwardSeconds;

    public bool ScreenSleepAllowed { get; private set; }

    public event Action? ScreenSleepAllowedChanged;

    public void SetScreenSleepAllowed(bool allowed)
    {
        if (ScreenSleepAllowed == allowed)
            return;

        ScreenSleepAllowed = allowed;
        ScreenSleepAllowedChanged?.Invoke();
    }

    public void ApplyExternalClock(double positionSeconds, double? durationSeconds, PlaybackState state)
    {
        if (durationSeconds is > 1)
            Duration = durationSeconds.Value;

        CurrentTime = Math.Max(0, positionSeconds);
        PlaybackState = state;
    }

    public void ApplyVideoPlayerUxSettings(VideoPlayerSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _videoPlayerUxSettings = settings;
        _skipBackSeconds = Math.Max(1, settings.SkipBackSeconds);
        _skipForwardSeconds = Math.Max(1, settings.SkipForwardSeconds);
        deviceStorageService.Set(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS, _skipBackSeconds);
        deviceStorageService.Set(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS, _skipForwardSeconds);
        PlayerUxSettingsChanged?.Invoke();
    }

    private bool? _transcodeAllowed;

    public void SetTranscodeAllowed(bool allowed) => _transcodeAllowed = allowed;

    public void SetSkipBackSeconds(int seconds)
    {
        _skipBackSeconds = Math.Max(1, seconds);
        deviceStorageService.Set(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS, _skipBackSeconds);
        PlayerUxSettingsChanged?.Invoke();
    }

    public void SetSkipForwardSeconds(int seconds)
    {
        _skipForwardSeconds = Math.Max(1, seconds);
        deviceStorageService.Set(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS, _skipForwardSeconds);
        PlayerUxSettingsChanged?.Invoke();
    }

    private Guid? _currentIndexedFileId;
    private List<AudioFileTrackDto> _audioTracks = [];
    public IReadOnlyList<AudioFileTrackDto> AudioTracks => _audioTracks;

    public AudioFileTrackDto? SelectedAudioTrack { get; private set; }

    private List<SubtitleFileTrackDto> _subtitleTracks = [];
    public IReadOnlyList<SubtitleFileTrackDto> SubtitleTracks => _subtitleTracks;

    public SubtitleFileTrackDto? SelectedSubtitleTrack { get; private set; }

    private List<VideoQualityOption> _availableQualities = [];
    public IReadOnlyList<VideoQualityOption> AvailableQualities => _availableQualities;

    public VideoQualityOption? SelectedQuality { get; private set; }
    public AspectRatioMode AspectRatio { get; private set; } = AspectRatioMode.Fit;

    /// <summary>
    /// Base manifest URL (without Quality param) used to rebuild the source when switching quality.
    /// </summary>
    private string? _baseManifestUrl;
    private bool _hlsLadderReady;
    private bool _videoTranscodingAllowed = true;

    public bool HlsLadderReady => _hlsLadderReady;

    public void NotifyHlsLadder(int variantCount) => _hlsLadderReady = variantCount > 1;
    private int _playGeneration;
    private CancellationTokenSource? _playCts;
    private int _playbackStartRecoveryAttempts;
    private int _remuxReloadsDone;
    private const int MaxPlaybackStartRecoveryAttempts = 4;
    private DateTime _lastRemuxRetryUtc = DateTime.MinValue;
    private bool _hlsAudioRemuxFallbackAttempted;
    private readonly SemaphoreSlim _playbackStartRecoveryLock = new(1, 1);

    private string? _originalLanguage;

    // Embedded PGS is drawn in the browser from the .sup sidecar, share pages included.
    // Federated files have no sidecar route: the server still burns those in.
    private bool _clientRendersPgs;

    public async Task PlayIndexedFileAsync(Guid indexedFileId, IEnumerable<AudioFileTrackDto> audioTracks, IEnumerable<SubtitleFileTrackDto>? subtitleTracks = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, VideoResolutionIdentifier? videoResolution = null, string? thumbnailsUrl = null, Guid? mediaId = null, string? title = null, string? coverUrl = null, double? startPosition = null, IReadOnlyList<ChapterMarkerDto>? chapters = null, double? durationSeconds = null, Guid? libraryId = null, string? filePath = null, string? originalLanguage = null, CancellationToken cancellationToken = default)
    {
        var generation = Interlocked.Increment(ref _playGeneration);
        _playCts?.Cancel();
        _playCts?.Dispose();
        _playCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var playToken = _playCts.Token;

        _originalLanguage = originalLanguage;
        _currentIndexedFileId = indexedFileId;
        _clientRendersPgs = true;
        _playbackStartRecoveryAttempts = 0;
        _remuxReloadsDone = 0;
        _lastRemuxRetryUtc = DateTime.MinValue;
        _hlsAudioRemuxFallbackAttempted = false;
        _lastKnownPlaybackTime = startPosition is > 1 ? startPosition.Value : 0;
        _audioTracks = audioTracks.ToList();
        SetSubtitleTracks(subtitleTracks);
        SelectedSubtitleTrack = null;
        SelectedAudioTrack = audioTrackIndex is int idx
            ? _audioTracks.FirstOrDefault(t => t.Index == idx)
            : _audioTracks.FirstOrDefault(t => t.IsDefault) ?? _audioTracks.FirstOrDefault();

        _availableQualities = videoResolution is not null
            ? VideoQualityOption.BuildOptionsForResolution(videoResolution.Value).ToList()
            : [];
        SelectedQuality = await SelectInitialQualityAsync(_availableQualities, playToken);

        Source = new PlayerSource();

        try
        {
            await Task.Yield();
            if (generation != _playGeneration)
                return;

            await ShowAsync();

            var session = await streamUriService.GetOrCreateSessionAsync(
                indexedFileId,
                audioTrackIndex,
                subtitleTrackIndex,
                startPosition,
                playToken);

            if (generation != _playGeneration)
                return;

            if (session.Source is null)
            {
                await HideAsync();
                throw new InvalidOperationException("Streaming session did not return a source URI.");
            }

            if (session.SubtitleTracks is { Count: > 0 })
                SetSubtitleTracks(session.SubtitleTracks);

            PlaybackSessionTrackSelection.Apply(
                _audioTracks,
                _subtitleTracks,
                session.PlaybackSettings,
                audioTrackIndex,
                subtitleTrackIndex,
                out var selectedAudio,
                out var selectedSubtitle);
            SelectedAudioTrack = selectedAudio;
            SelectedSubtitleTrack = selectedSubtitle;

            RestrictQualitiesTo(session.Source);
            _hlsLadderReady = false;
            _baseManifestUrl = HlsManifestUrl.WithLadderIfHls(
                BuildManifestUrlWithQuality(session.Source.Uri.OriginalString, SelectedQuality),
                session.Source.MimeType);

            var resolvedChapters = chapters ?? session.Chapters;
            Source = new PlayerSource
            {
                MediaId = mediaId,
                StreamSessionId = session.Id,
                IndexedFileId = indexedFileId,
                OriginalLanguage = _originalLanguage,
                Url = BuildManifestUrlWithStartPosition(_baseManifestUrl, startPosition),
                MimeType = session.Source.MimeType,
                ThumbnailsUrl = thumbnailsUrl,
                Chapters = resolvedChapters,
                KnownDurationSeconds = ResolveKnownDurationSeconds(durationSeconds, resolvedChapters),
                Title = title,
                CoverUrl = coverUrl,
                PendingSeekTime = startPosition is > 0 ? startPosition : null
            };
            Source.CopyVideoTimingFrom(session.SourceFrameRate, session.SourceVideoWidth, session.SourceVideoHeight);
            Source.ApplyStreamDecision(
                session.StreamDecision ?? session.Source?.StreamDecision,
                SelectedQuality?.IsOriginal ?? true);

            Play();
            AudioTrackChanged?.Invoke(SelectedAudioTrack);
            SubtitleTrackChanged?.Invoke(SelectedSubtitleTrack);
            QualityChanged?.Invoke(SelectedQuality);
        }
        catch (OperationCanceledException) when (generation != _playGeneration)
        {
        }
        catch (HttpRequestException ex) when (generation == _playGeneration
            && ex.StatusCode == System.Net.HttpStatusCode.UnsupportedMediaType)
        {
            await AbortPlaybackStartAsync("VideoTranscodingDisabled", CancellationToken.None);
        }
        catch (Exception) when (generation == _playGeneration)
        {
            await HideAsync();
            throw;
        }
    }

    public async Task PlayRemoteIndexedFileAsync(Guid remoteFileId, IEnumerable<AudioFileTrackDto> audioTracks, IEnumerable<SubtitleFileTrackDto>? subtitleTracks = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, VideoResolutionIdentifier? videoResolution = null, string? thumbnailsUrl = null, Guid? mediaId = null, string? title = null, string? coverUrl = null, double? startPosition = null, string? originalLanguage = null, CancellationToken cancellationToken = default)
    {
        var generation = Interlocked.Increment(ref _playGeneration);
        _playCts?.Cancel();
        _playCts?.Dispose();
        _playCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var playToken = _playCts.Token;

        _originalLanguage = originalLanguage;
        _currentIndexedFileId = null;
        _clientRendersPgs = false;
        _playbackStartRecoveryAttempts = 0;
        _remuxReloadsDone = 0;
        _lastRemuxRetryUtc = DateTime.MinValue;
        _hlsAudioRemuxFallbackAttempted = false;
        _lastKnownPlaybackTime = startPosition is > 1 ? startPosition.Value : 0;
        _audioTracks = audioTracks.ToList();
        SetSubtitleTracks(subtitleTracks);
        SelectedSubtitleTrack = subtitleTrackIndex is int subIdx
            ? _subtitleTracks.FirstOrDefault(t => t.Index == subIdx)
            : null;
        SelectedAudioTrack = audioTrackIndex is int idx
            ? _audioTracks.FirstOrDefault(t => t.Index == idx)
            : _audioTracks.FirstOrDefault(t => t.IsDefault) ?? _audioTracks.FirstOrDefault();

        _availableQualities = videoResolution is not null
            ? VideoQualityOption.BuildOptionsForResolution(videoResolution.Value).ToList()
            : [];
        SelectedQuality = await SelectInitialQualityAsync(_availableQualities, playToken);

        Source = new PlayerSource();

        try
        {
            await Task.Yield();
            if (generation != _playGeneration)
                return;

            await ShowAsync();

            var session = await streamUriService.GetOrCreateRemoteSessionAsync(
                remoteFileId, audioTrackIndex, subtitleTrackIndex, playToken);

            if (generation != _playGeneration)
                return;

            if (session?.Source is null)
            {
                await HideAsync();
                return;
            }

            if (session.AudioTracks is { Count: > 0 })
                _audioTracks = session.AudioTracks.ToList();

            if (session.SubtitleTracks is { Count: > 0 })
                SetSubtitleTracks(session.SubtitleTracks);

            PlaybackSessionTrackSelection.Apply(
                _audioTracks,
                _subtitleTracks,
                session.PlaybackSettings,
                audioTrackIndex,
                subtitleTrackIndex,
                out var selectedAudio,
                out var selectedSubtitle);
            SelectedAudioTrack = selectedAudio;
            SelectedSubtitleTrack = selectedSubtitle;

            RestrictQualitiesTo(session.Source);
            _hlsLadderReady = false;
            _baseManifestUrl = HlsManifestUrl.WithLadderIfHls(
                BuildManifestUrlWithQuality(session.Source.Uri.OriginalString, SelectedQuality),
                session.Source.MimeType);

            Source = new PlayerSource
            {
                MediaId = mediaId,
                StreamSessionId = session.Id,
                OriginalLanguage = _originalLanguage,
                Url = BuildManifestUrlWithStartPosition(_baseManifestUrl, startPosition),
                MimeType = session.Source.MimeType,
                Title = title,
                CoverUrl = coverUrl,
                ThumbnailsUrl = thumbnailsUrl,
                PendingSeekTime = startPosition is > 0 ? startPosition : null
            };
            Source.CopyVideoTimingFrom(session.SourceFrameRate, session.SourceVideoWidth, session.SourceVideoHeight);
            Source.ApplyStreamDecision(
                session.StreamDecision ?? session.Source?.StreamDecision,
                SelectedQuality?.IsOriginal ?? true);

            Play();
            AudioTrackChanged?.Invoke(SelectedAudioTrack);
            SubtitleTrackChanged?.Invoke(SelectedSubtitleTrack);
            QualityChanged?.Invoke(SelectedQuality);
        }
        catch (OperationCanceledException) when (generation != _playGeneration)
        {
        }
        catch (HttpRequestException ex) when (generation == _playGeneration
            && ex.StatusCode == System.Net.HttpStatusCode.UnsupportedMediaType)
        {
            await AbortPlaybackStartAsync("VideoTranscodingDisabled", CancellationToken.None);
        }
        catch (Exception) when (generation == _playGeneration)
        {
            await HideAsync();
            throw;
        }
    }

    public void SetSubtitleTracks(IEnumerable<SubtitleFileTrackDto>? tracks)
    {
        _subtitleTracks = tracks?
            .OrderByDescending(t => t.IsDefault)
            .ThenBy(t => t.Index)
            .ToList() ?? [];
        SelectedSubtitleTrack = null;
        SubtitleTracksChanged?.Invoke();
    }

    public Task ChangeAudioTrackAsync(AudioFileTrackDto track, CancellationToken cancellationToken = default)
    {
        if (_baseManifestUrl is null || Source is null)
            return Task.CompletedTask;

        var matched = _audioTracks.FirstOrDefault(t => t.Index == track.Index);
        if (matched is null)
            return Task.CompletedTask;

        SelectedAudioTrack = matched;
        AudioTrackChanged?.Invoke(matched);
        PersistLastTrackSelection();

        if (!StreamingSourceKind.IsHls(Source.MimeType, _baseManifestUrl))
        {
            SwitchAudioTrackRequested?.Invoke($"audio-{matched.Index}");
            return Task.CompletedTask;
        }

        // Every AUDIO rendition is already in the master. hls.js switches with
        // audioTrack and keeps the video buffer. Replacing the source blacks the picture.
        _baseManifestUrl = BuildManifestUrlWithAudioTrack(_baseManifestUrl, matched.Index);
        _baseManifestUrl = BuildManifestUrlWithQuality(_baseManifestUrl, SelectedQuality);
        _baseManifestUrl = BuildManifestUrlWithSubtitleSettings(_baseManifestUrl, SelectedSubtitleTrack);
        SwitchAudioTrackRequested?.Invoke($"audio-{matched.Index}");
        return Task.CompletedTask;
    }

    public Task ChangeSubtitleTrackAsync(SubtitleFileTrackDto? track, CancellationToken cancellationToken = default)
    {
        if (_baseManifestUrl is null)
            return Task.CompletedTask;

        SelectedSubtitleTrack = track;
        SubtitleTrackChanged?.Invoke(track);
        PersistLastTrackSelection();

        if (!RequiresManifestReloadForSubtitleChange(track))
        {
            var slug = track is not null ? BuildSubtitleTrackSlug(track) : null;
            SwitchSubtitleTrackRequested?.Invoke(slug);
            return Task.CompletedTask;
        }

        var seekTime = CaptureResumeTime();
        var newUrl = BuildManifestUrlWithSubtitleSettings(_baseManifestUrl, track);
        newUrl = BuildManifestUrlWithQuality(newUrl, SelectedQuality);
        if (SelectedAudioTrack is not null)
            newUrl = BuildManifestUrlWithAudioTrack(newUrl, SelectedAudioTrack.Index);
        _baseManifestUrl = newUrl;

        var current = Source;
        if (current is null)
            return Task.CompletedTask;

        Source = new PlayerSource
        {
            MediaId = current.MediaId,
            StreamSessionId = current.StreamSessionId,
            IndexedFileId = current.IndexedFileId,
            OriginalLanguage = current.OriginalLanguage ?? _originalLanguage,
            Url = BuildManifestUrlWithStartPosition(newUrl, seekTime),
            MimeType = current.MimeType ?? "application/vnd.apple.mpegurl",
            ThumbnailsUrl = current.ThumbnailsUrl,
            Chapters = current.Chapters,
            Title = current.Title,
            CoverUrl = current.CoverUrl,
            PendingSeekTime = seekTime > 0 ? seekTime : null
        };
        Source.CopyVideoTimingFrom(current);
        Source.ApplyStreamDecision(current.StreamDecision, SelectedQuality?.IsOriginal ?? true);

        return Task.CompletedTask;
    }

    private void PersistLastTrackSelection()
    {
        if (Source?.MediaId is not Guid mediaId)
            return;

        var selection = LastVideoTrackSelectionDto.FromTracks(SelectedAudioTrack, SelectedSubtitleTrack);
        _ = PersistLastTrackSelectionSafeAsync(mediaId, selection);
    }

    private async Task PersistLastTrackSelectionSafeAsync(Guid mediaId, LastVideoTrackSelectionDto selection)
    {
        try
        {
            await userPreferencesService.UpsertLastVideoTrackSelectionAsync(mediaId, selection);
        }
        catch
        {
            // Best-effort: track memory must not interrupt playback.
        }
    }

    /// <summary>
    /// Switches quality inside the current multi-variant master when the player
    /// already has every rung. The source is rebuilt only when that lock is unavailable.
    /// </summary>
    public Task ChangeQualityAsync(VideoQualityOption? quality, CancellationToken cancellationToken = default)
    {
        if (_baseManifestUrl is null)
            return Task.CompletedTask;

        if (quality is { IsOriginal: false }
            && !StreamingSourceKind.IsHls(Source?.MimeType, _baseManifestUrl)
            && !TryPromoteDirectToHls())
        {
            return Task.CompletedTask;
        }

        if (TryLockRendition(quality))
            return Task.CompletedTask;

        SelectedQuality = quality;
        QualityChanged?.Invoke(quality);

        var seekTime = CaptureResumeTime();
        var current = Source;
        if (current is null)
            return Task.CompletedTask;
        var newUrl = HlsManifestUrl.WithLadderIfHls(
            BuildManifestUrlWithQuality(_baseManifestUrl, quality),
            "application/vnd.apple.mpegurl");
        newUrl = BuildManifestUrlWithSubtitleSettings(newUrl, SelectedSubtitleTrack);
        if (SelectedAudioTrack is not null)
            newUrl = BuildManifestUrlWithAudioTrack(newUrl, SelectedAudioTrack.Index);
        _baseManifestUrl = newUrl;

        Source = new PlayerSource
        {
            MediaId = current.MediaId,
            StreamSessionId = current.StreamSessionId,
            IndexedFileId = current.IndexedFileId,
            OriginalLanguage = current.OriginalLanguage ?? _originalLanguage,
            Url = BuildManifestUrlWithStartPosition(newUrl, seekTime),
            MimeType = current.MimeType ?? "application/vnd.apple.mpegurl",
            ThumbnailsUrl = current.ThumbnailsUrl,
            Chapters = current.Chapters,
            Title = current.Title,
            CoverUrl = current.CoverUrl,
            PendingSeekTime = seekTime > 0 ? seekTime : null
        };
        Source.CopyVideoTimingFrom(current);
        Source.ApplyStreamDecision(current.StreamDecision, SelectedQuality?.IsOriginal ?? true);

        return Task.CompletedTask;
    }

    public Task ShowAsync()
    {
        IsVisible = true;
        IsVisibleChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task HideAsync()
    {
        if (PlaybackState is PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Buffering or PlaybackState.Ended)
        {
            PlaybackState = PlaybackState.Idle;
        }

        ScreenSleepAllowed = false;
        IsVisible = false;
        IsVisibleChanged?.Invoke();
        return Task.CompletedTask;
    }

    public void OnBackPressed() => BackPressed?.Invoke();

    public void Play() => PlayRequested?.Invoke();
    public void Pause() => PauseRequested?.Invoke();

    public void Seek(double time)
    {
        if (NativeVideoPlaybackEnd.IsSeekToMediaEnd(time, Duration))
        {
            if (Duration > 0)
                CurrentTime = Duration;
            Pause();
            PlaybackState = PlaybackState.Ended;
            return;
        }

        SeekRequested?.Invoke(time);
    }
    public void Mute() => MuteRequested?.Invoke();
    public void Unmute() => UnmuteRequest?.Invoke();
    public void SetVolume(double volume) => VolumeChangeRequested?.Invoke(volume);
    public void SetPlaybackRate(double rate)
    {
        PlaybackRate = rate;
        _ = PlaybackRateChangeRequested?.Invoke(rate);
    }
    public void Stop() => StopRequested?.Invoke();
    public void EnterFullScreen() => EnterFullScreenRequested?.Invoke();
    public void ExitFullScreen() => ExitFullScreenRequested?.Invoke();

    public void SetAspectRatioMode(AspectRatioMode mode)
    {
        AspectRatio = mode;
        AspectRatioModeChanged?.Invoke(mode);
        AspectRatioModeChangeRequested?.Invoke(mode);
    }

    private bool TryLockRendition(VideoQualityOption? quality)
    {
        if (!_hlsLadderReady
            || _baseManifestUrl is null
            || !HlsManifestUrl.HasLadderAll(_baseManifestUrl)
            || !StreamingSourceKind.IsHls(Source?.MimeType, _baseManifestUrl))
        {
            return false;
        }

        SelectedQuality = quality;
        _baseManifestUrl = HlsManifestUrl.WithLadderIfHls(
            BuildManifestUrlWithQuality(_baseManifestUrl, quality),
            Source?.MimeType);
        QualityChanged?.Invoke(quality);
        RenditionLockRequested?.Invoke(quality);
        return true;
    }

    private double CaptureResumeTime()
    {
        if (CurrentTime > 1)
            return CurrentTime;
        if (_lastKnownPlaybackTime > 1)
            return _lastKnownPlaybackTime;
        return Source?.PendingSeekTime is double pending && pending > 1 ? pending : 0;
    }

    public double GetResumePosition() => CaptureResumeTime();

    private bool TryPromoteDirectToHls()
    {
        if (!StreamingSourceKind.TryBuildHlsManifestUrl(
                _baseManifestUrl,
                Source?.StreamSessionId,
                out var hlsUrl,
                videoJsCompatible: true))
        {
            return false;
        }

        _baseManifestUrl = HlsManifestUrl.WithLadderIfHls(hlsUrl, "application/vnd.apple.mpegurl");
        if (Source is not null)
            Source.MimeType = "application/vnd.apple.mpegurl";
        return true;
    }

    private static string BuildSubtitleTrackSlug(SubtitleFileTrackDto track) => $"sub-{track.Index}";

    private bool RequiresManifestReloadForSubtitleChange(SubtitleFileTrackDto? track)
    {
        if (IsSubtitleBurnInActive())
            return true;

        if (RendersOnClient(track))
            return false;

        return track is { IsTextBased: false };
    }

    private bool RendersOnClient(SubtitleFileTrackDto? track) =>
        _clientRendersPgs && ClientBitmapSubtitles.IsPgs(track);

    private bool IsSubtitleBurnInActive() =>
        Source?.Url?.Contains("SubtitleBurnInStreamIndex=", StringComparison.OrdinalIgnoreCase) == true
        || _baseManifestUrl?.Contains("SubtitleBurnInStreamIndex=", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Appends or replaces subtitle query parameters on the manifest URL.
    /// Text tracks use HLS sidecar subtitles; PGS is drawn by the player from the .sup
    /// sidecar; other bitmap tracks use server-side burn-in.
    /// </summary>
    private string BuildManifestUrlWithSubtitleSettings(string baseUrl, SubtitleFileTrackDto? track)
    {
        var url = baseUrl;
        url = System.Text.RegularExpressions.Regex.Replace(url, @"[&?]DefaultSubtitleTrackIndex=[^&]*", "");
        url = System.Text.RegularExpressions.Regex.Replace(url, @"[&?]SubtitleBurnInStreamIndex=[^&]*", "");

        if (track is null || RendersOnClient(track))
            return url;

        var separator = url.Contains('?') ? "&" : "?";
        if (track.IsTextBased)
            return $"{url}{separator}DefaultSubtitleTrackIndex={track.Index}";

        return $"{url}{separator}SubtitleBurnInStreamIndex={track.Index}";
    }

    private async Task<VideoPlayerSettingsDto?> SettingsForPlaybackAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await userPreferencesService.GetEffectiveVideoPlayerSettingsAsync(cancellationToken);
            if (settings is not null)
                _videoPlayerUxSettings = settings;
        }
        catch (Exception)
        {
        }

        return _videoPlayerUxSettings;
    }

    private async Task<bool> CanTranscodeAsync()
    {
        // A value pushed by the signed-in circuit wins. Asking from a new scope on
        // web sees an anonymous user and would ignore the saved quality.
        if (_transcodeAllowed is bool known)
            return known;

        try
        {
            return await featureAccessService.HasCapabilityAsync(Capability.CanTranscode);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task<VideoQualityOption?> SelectInitialQualityAsync(
        IReadOnlyList<VideoQualityOption> options,
        CancellationToken cancellationToken)
    {
        var settings = await SettingsForPlaybackAsync(cancellationToken);
        var canTranscode = await CanTranscodeAsync();
        var preference = PlaybackQualitySelector.Effective(
            settings,
            connectivityService.IsCellular,
            canTranscode);
        return PlaybackQualitySelector.Select(options, preference);
    }

    private static string BuildManifestUrlWithAudioTrack(string baseUrl, int audioTrackIndex)
    {
        var url = System.Text.RegularExpressions.Regex.Replace(
            baseUrl, @"[&?]DefaultAudioTrackIndex=[^&]*", "");
        var separator = url.Contains('?') ? "&" : "?";
        return $"{url}{separator}DefaultAudioTrackIndex={audioTrackIndex}";
    }

    /// <summary>
    /// Appends or replaces the Quality query parameter on the manifest URL.
    /// </summary>
    private static string BuildManifestUrlWithQuality(string baseUrl, VideoQualityOption? quality)
    {
        var url = baseUrl;
        var qualityValue = quality is null || quality.IsOriginal || quality.IsAuto ? (string?)null : quality.Label;

        // Strip existing Quality param
        url = System.Text.RegularExpressions.Regex.Replace(url, @"[&?]Quality=[^&]*", "");

        if (!string.IsNullOrEmpty(qualityValue))
        {
            var separator = url.Contains('?') ? "&" : "?";
            url += $"{separator}Quality={Uri.EscapeDataString(qualityValue)}";
        }

        return url;
    }

    /// <summary>
    /// Appends startSeconds so the HLS playlist can emit #EXT-X-START and avoid buffering from segment 0.
    /// </summary>
    private static string BuildManifestUrlWithStartPosition(string baseUrl, double? startPosition)
    {
        var url = System.Text.RegularExpressions.Regex.Replace(baseUrl, @"[&?]startSeconds=[^&]*", "");
        url = url.TrimEnd('?', '&');

        if (startPosition is not > 0)
            return url;

        var separator = url.Contains('?') ? "&" : "?";
        return $"{url}{separator}startSeconds={startPosition.Value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    private static double? ResolveKnownDurationSeconds(
        double? durationSeconds,
        IReadOnlyList<ChapterMarkerDto>? chapters)
    {
        if (durationSeconds is double known && known > 1)
            return known;

        if (chapters is null || chapters.Count == 0)
            return null;

        var end = chapters.Max(c => c.EndSeconds ?? c.StartSeconds);
        return end > 1 ? end : null;
    }

    public async Task<bool> TryRecoverHlsAudioRemuxAsync(string? errorMessage, CancellationToken cancellationToken = default)
    {
        if (_hlsAudioRemuxFallbackAttempted
            || !HlsAudioRemuxRecovery.IsRemuxAudioAppendFailure(errorMessage))
        {
            return false;
        }

        if (!IsVisible
            || Source?.StreamSessionId is null
            || SelectedAudioTrack is null
            || SelectedQuality?.IsOriginal == false
            || !StreamingSourceKind.IsHls(Source.MimeType, Source.Url))
        {
            return false;
        }

        await _playbackStartRecoveryLock.WaitAsync(cancellationToken);
        try
        {
            if (_hlsAudioRemuxFallbackAttempted)
                return false;

            _hlsAudioRemuxFallbackAttempted = true;
            _baseManifestUrl = HlsManifestUrl.WithAudioTrackTranscodings(
                _baseManifestUrl!,
                new Dictionary<int, string> { [SelectedAudioTrack.Index] = "aac" });

            var seekTime = CaptureResumeTime();
            var current = Source;
            var newUrl = BuildManifestUrlWithQuality(_baseManifestUrl, SelectedQuality);
            newUrl = BuildManifestUrlWithSubtitleSettings(newUrl, SelectedSubtitleTrack);
            newUrl = BuildManifestUrlWithAudioTrack(newUrl, SelectedAudioTrack.Index);

            Source = new PlayerSource
            {
                MediaId = current.MediaId,
                StreamSessionId = current.StreamSessionId,
                IndexedFileId = current.IndexedFileId,
                OriginalLanguage = current.OriginalLanguage ?? _originalLanguage,
                Url = BuildManifestUrlWithStartPosition(newUrl, seekTime),
                MimeType = current.MimeType ?? "application/vnd.apple.mpegurl",
                ThumbnailsUrl = current.ThumbnailsUrl,
                Chapters = current.Chapters,
                Title = current.Title,
                CoverUrl = current.CoverUrl,
                PendingSeekTime = seekTime > 0 ? seekTime : null
            };
            Source.CopyVideoTimingFrom(current);
            Source.ApplyStreamDecision(current.StreamDecision, SelectedQuality?.IsOriginal ?? true);

            return true;
        }
        finally
        {
            _playbackStartRecoveryLock.Release();
        }
    }

    public async Task<bool> TryRecoverPlaybackStartAsync(bool allowQualityLadder = false, CancellationToken cancellationToken = default)
    {
        if (!IsVisible || string.IsNullOrEmpty(Source?.Url) || _baseManifestUrl is null)
            return false;

        await _playbackStartRecoveryLock.WaitAsync(cancellationToken);
        try
        {
            if (PlaybackState is PlaybackState.Playing && CurrentTime > 0)
                return true;

            if (!allowQualityLadder)
                return false;

            // Transcoded rungs that already have media are still starting; do not step again.
            if (SelectedQuality is { IsOriginal: false }
                && (BufferedTime > 0 || CurrentTime > 0 || PlaybackState is PlaybackState.Playing))
            {
                return true;
            }

            var isHls = StreamingSourceKind.IsHls(Source?.MimeType, Source?.Url);
            var now = DateTime.UtcNow;
            if (PlaybackStartRecoveryPolicy.ShouldStayOnRemux(
                    SelectedQuality?.IsOriginal != false,
                    isHls,
                    _remuxReloadsDone,
                    _lastRemuxRetryUtc,
                    now))
            {
                if (_lastRemuxRetryUtc == DateTime.MinValue)
                    _lastRemuxRetryUtc = now;

                return true;
            }

            // Every step below is an encode.
            if (!_videoTranscodingAllowed)
                return false;

            if (_playbackStartRecoveryAttempts >= MaxPlaybackStartRecoveryAttempts)
                return false;

            _playbackStartRecoveryAttempts++;

            if (SelectedQuality?.IsOriginal != false)
            {
                var fallbackQuality = _availableQualities.FirstOrDefault(q => !q.IsOriginal && !q.IsAuto)
                    ?? EnsureFallbackTranscodedQuality();
                await ChangeQualityAsync(fallbackQuality, cancellationToken);
                return true;
            }

            var nextQuality = GetNextLowerTranscodedQuality();
            if (nextQuality is not null)
            {
                await ChangeQualityAsync(nextQuality, cancellationToken);
                return true;
            }

            return false;
        }
        finally
        {
            _playbackStartRecoveryLock.Release();
        }
    }

    private void RestrictQualitiesTo(IndexedFileStreamUri source)
    {
        _videoTranscodingAllowed = source.VideoTranscodingAllowed;
        if (_videoTranscodingAllowed)
            return;

        _availableQualities = VideoQualityOption.OriginalOnly(_availableQualities).ToList();
        SelectedQuality = _availableQualities.FirstOrDefault();
    }

    private VideoQualityOption EnsureFallbackTranscodedQuality()
    {
        var fallback = new VideoQualityOption { Label = "720p", Height = 720 };
        _availableQualities.Add(fallback);
        return fallback;
    }

    private VideoQualityOption? GetNextLowerTranscodedQuality()
    {
        if (SelectedQuality is null || SelectedQuality.IsOriginal)
            return null;

        var transcodedQualities = _availableQualities.Where(q => !q.IsOriginal && !q.IsAuto).ToList();
        var currentIndex = transcodedQualities.FindIndex(q => q.Height == SelectedQuality.Height);
        if (currentIndex < 0 || currentIndex >= transcodedQualities.Count - 1)
            return null;

        return transcodedQualities[currentIndex + 1];
    }

    public async Task AbortPlaybackStartAsync(string? messageKey = null, CancellationToken cancellationToken = default)
    {
        if (!IsVisible)
            return;

        PlaybackStartFailureMessageKey = messageKey
            ?? (Source?.StreamSessionId is not null ? "StreamPlaybackTimedOut" : "StreamNotReady");

        Stop();
        await HideAsync();
        PlaybackStartFailed?.Invoke();
    }
}
