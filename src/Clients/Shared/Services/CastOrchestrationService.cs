using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using K7.Shared.QueryBuilders;

namespace K7.Clients.Shared.Services;

public class CastOrchestrationService : ICastOrchestrationService
{
    private readonly ICastService _castService;
    private readonly IPlayerService _playerService;
    private readonly IAudioPlayerService _audioPlayerService;
    private readonly IStreamingService _streamingService;
    private readonly IK7ServerService _k7ServerService;
    private readonly IDeviceStorageService _deviceStorageService;
    private readonly IRemoteControlService _remoteControlService;
    private readonly IUserPreferencesService _userPreferencesService;

    private Guid? _activeStreamSessionId;
    private ActiveCast? _activeCast;
    private CancellationTokenSource? _subtitleWait;
    private CastProgress? _progress;

    public CastOrchestrationService(
        ICastService castService,
        IPlayerService playerService,
        IAudioPlayerService audioPlayerService,
        IStreamingService streamingService,
        IK7ServerService k7ServerService,
        IDeviceStorageService deviceStorageService,
        IRemoteControlService remoteControlService,
        IUserPreferencesService userPreferencesService)
    {
        _castService = castService;
        _playerService = playerService;
        _audioPlayerService = audioPlayerService;
        _streamingService = streamingService;
        _k7ServerService = k7ServerService;
        _deviceStorageService = deviceStorageService;
        _remoteControlService = remoteControlService;
        _userPreferencesService = userPreferencesService;

        _remoteControlService.CastAudioTrackRequested += ChangeAudioTrackAsync;
        _remoteControlService.CastSubtitleTrackRequested += ChangeSubtitleTrackAsync;
        _castService.MediaStatusUpdated += OnMediaStatusUpdated;
        _castService.StateChanged += OnCastStateChanged;
    }

    public async Task<bool> CastCurrentVideoAsync(CastDeviceInfo device, CancellationToken cancellationToken = default)
    {
        var source = _playerService.Source;
        if (source is null) return false;

        var duration = _playerService.Duration;
        var startPosition = _playerService.CurrentTime;
        if (source.IndexedFileId is Guid indexedFileId)
        {
            // A session of its own: the player URL carries a start offset and is relative on web.
            return await CastMediaCoreAsync(device, new CastMediaItem
            {
                IndexedFileId = indexedFileId,
                MediaId = source.MediaId,
                IsAudio = false,
                Title = source.Title,
                CoverUrl = source.CoverUrl,
                ThumbnailsUrl = source.ThumbnailsUrl,
                Chapters = source.Chapters,
                Duration = duration,
                StartPosition = startPosition,
                AudioTrackIndex = _playerService.SelectedAudioTrack?.Index,
                SubtitleTrackIndex = _playerService.SelectedSubtitleTrack is { IsTextBased: true } subtitle ? subtitle.Index : null
            }, StopLocalVideo, cancellationToken);
        }

        return await CastPlayerSourceAsync(device, source, duration, startPosition, cancellationToken);
    }

    public async Task<bool> CastCurrentAudioAsync(CastDeviceInfo device, CancellationToken cancellationToken = default)
    {
        var track = _audioPlayerService.CurrentTrack;
        if (track is null) return false;

        var item = new CastMediaItem
        {
            IndexedFileId = track.IndexedFileId,
            IsAudio = true,
            Title = track.Title,
            Artist = track.Artist,
            AlbumTitle = track.AlbumTitle,
            CoverUrl = track.CoverUrl,
            Duration = _audioPlayerService.Duration,
            StartPosition = _audioPlayerService.CurrentTime
        };

        return await CastMediaCoreAsync(device, item, _audioPlayerService.Pause, cancellationToken);
    }

    public Task<bool> CastMediaAsync(CastDeviceInfo device, CastMediaItem item, CancellationToken cancellationToken = default) =>
        CastMediaCoreAsync(device, item, stopLocalPlayback: null, cancellationToken);

    /// <param name="stopLocalPlayback">Runs once the receiver has the media, before the remote
    /// control replaces the local player on screen.</param>
    private async Task<bool> CastMediaCoreAsync(CastDeviceInfo device, CastMediaItem item, Action? stopLocalPlayback, CancellationToken cancellationToken)
    {
        if (item.IndexedFileId == Guid.Empty) return false;
        if (!CastServerAddress.IsReachableByReceiver(_k7ServerService)) return false;

        var storedDeviceId = _deviceStorageService.Get(PreferenceKeys.DEVICE_ID);
        if (!Guid.TryParse(storedDeviceId, out var deviceId)) return false;

        // Always a server session: a downloaded or cached copy is a local file the receiver cannot reach.
        var session = await _streamingService.CreateStreamSessionAsync(new CreateStreamSessionRequest
        {
            IndexedFileId = item.IndexedFileId,
            DeviceId = deviceId,
            AudioTrackIndex = item.AudioTrackIndex
        }, cancellationToken);
        var streamUri = _k7ServerService.GetAbsoluteUri(session?.Source?.Uri.OriginalString);
        if (session is null || streamUri is null || !IsHttpUri(streamUri)) return false;

        var token = await _streamingService.GenerateEphemeralTokenAsync(session.Id, cancellationToken);
        if (token is null) return false;

        // Image subtitles (PGS, VobSub) cannot be sent as WebVTT: only text tracks are offered.
        var textSubtitles = item.IsAudio
            ? []
            : session.SubtitleTracks.Where(t => t.IsTextBased).ToList();

        var duration = item.Duration ?? 0;
        var startPosition = item.StartPosition ?? 0;
        var textStyle = textSubtitles.Count > 0 ? await LoadTextStyleAsync(cancellationToken) : null;
        var cast = await _castService.CastAsync(new CastMediaRequest
        {
            StreamUrl = AppendEphemeralToken(streamUri.OriginalString, token),
            ContentType = session.Source?.MimeType ?? (item.IsAudio ? "audio/mpeg" : "application/x-mpegURL"),
            DeviceId = ResolveDeviceId(device),
            Title = item.Title,
            Subtitle = item.Artist,
            ThumbnailUrl = ToAbsoluteUrl(item.CoverUrl),
            Duration = item.Duration,
            StartPosition = startPosition,
            TextTracks = BuildTextTracks(item.IndexedFileId, textSubtitles, token),
            TextStyle = textStyle
        });
        if (!cast)
        {
            await _streamingService.RevokeEphemeralTokenAsync(session.Id, cancellationToken);
            return false;
        }

        stopLocalPlayback?.Invoke();

        var previousSessionId = _activeStreamSessionId;
        _activeStreamSessionId = session.Id;
        if (previousSessionId is Guid previous && previous != session.Id)
            await RevokeQuietlyAsync(previous, cancellationToken);

        // Same pick as the local player: the caller's tracks, or else the ones the server chose
        // from the tracks remembered for this title or series and the language preferences.
        PlaybackSessionTrackSelection.Apply(
            session.AudioTracks,
            session.SubtitleTracks,
            session.PlaybackSettings,
            item.AudioTrackIndex,
            item.SubtitleTrackIndex,
            out var selectedAudio,
            out var selectedSubtitle);
        var audioTrackIndex = selectedAudio?.Index ?? item.AudioTrackIndex ?? session.StreamDecision?.SelectedAudioTrackIndex;
        int? subtitleTrackIndex = selectedSubtitle is { IsTextBased: true } ? selectedSubtitle.Index : null;
        _activeCast = new ActiveCast(device, item with { AudioTrackIndex = audioTrackIndex }, textSubtitles.Select(t => t.Index).ToHashSet());
        StartProgress(item, startPosition, duration);

        var tracks = item.IsAudio
            ? null
            : new CastSessionTracks(
                session.AudioTracks.Select(t => t.ToRemoteTrackInfo()).ToList(),
                textSubtitles.Select(t => t.ToRemoteTrackInfo()).ToList(),
                audioTrackIndex,
                subtitleTrackIndex);
        var media = item.IsAudio
            ? null
            : new CastSessionMedia(item.MediaId, item.IndexedFileId, item.ThumbnailsUrl, item.Chapters);
        _remoteControlService.StartCastSession(device.Name, item.IsAudio, item.Title, item.Artist, item.AlbumTitle, item.CoverUrl, duration, startPosition, tracks, media);

        // The new media starts without subtitles: show the chosen one again.
        if (subtitleTrackIndex is int subtitle)
            _ = ChangeSubtitleTrackAsync(subtitle);
        return true;
    }

    public async Task StopCastingAsync(CancellationToken cancellationToken = default)
    {
        CancelSubtitleWait();
        await EndProgressAsync();
        _activeCast = null;
        await _castService.StopCastingAsync();

        if (_activeStreamSessionId is not null)
        {
            await _streamingService.RevokeEphemeralTokenAsync(_activeStreamSessionId.Value, cancellationToken);
            _activeStreamSessionId = null;
        }
    }

    /// <summary>
    /// The receiver plays one audio track per stream: reload the title with the new track
    /// at the current position, in the same Cast session.
    /// </summary>
    private async Task<bool> ChangeAudioTrackAsync(int audioTrackIndex)
    {
        if (_activeCast is not { Item.IsAudio: false } active)
            return false;

        CancelSubtitleWait();
        var item = active.Item with
        {
            AudioTrackIndex = audioTrackIndex,
            StartPosition = _remoteControlService.Position,
            SubtitleTrackIndex = _remoteControlService.SelectedSubtitleTrackIndex
        };
        return await CastMediaAsync(active.Device, item);
    }

    /// <summary>
    /// Shows a text subtitle on the receiver. The server extracts a track on its first request,
    /// which can take minutes on a large file: wait until the whole WebVTT is served, because
    /// the receiver reads it once and does not retry.
    /// </summary>
    private async Task<bool> ChangeSubtitleTrackAsync(int? subtitleTrackIndex)
    {
        CancelSubtitleWait();
        if (subtitleTrackIndex is not int index)
            return await _castService.SetActiveTextTrackAsync(null);

        if (_activeCast is not { } active || !active.TextSubtitleIndexes.Contains(index))
            return false;

        var wait = new CancellationTokenSource();
        _subtitleWait = wait;
        try
        {
            if (!await WaitForSubtitleAsync(active.Item.IndexedFileId, index, wait.Token))
                return false;

            return await _castService.SetActiveTextTrackAsync(ToCastTrackId(index));
        }
        catch (OperationCanceledException)
        {
            // Another pick, or the end of the cast, replaced this one.
            return false;
        }
        finally
        {
            if (ReferenceEquals(_subtitleWait, wait))
                _subtitleWait = null;
            wait.Dispose();
        }
    }

    private async Task<bool> WaitForSubtitleAsync(Guid indexedFileId, int subtitleTrackIndex, CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        for (var attempt = 0; ; attempt++)
        {
            var availability = await _streamingService.GetSubtitleVttAvailabilityAsync(indexedFileId, subtitleTrackIndex, cancellationToken);
            if (availability == SubtitleVttAvailability.Ready)
                return true;
            if (availability == SubtitleVttAvailability.Unavailable || SubtitleVttRetryPolicy.ShouldGiveUp(DateTime.UtcNow - started))
                return false;

            await Task.Delay(SubtitleVttRetryPolicy.DelayBeforeRetry(attempt), cancellationToken);
        }
    }

    private void CancelSubtitleWait()
    {
        _subtitleWait?.Cancel();
        _subtitleWait = null;
    }

    private List<CastTextTrack> BuildTextTracks(Guid indexedFileId, IReadOnlyList<SubtitleFileTrackDto> subtitles, string token)
    {
        var tracks = new List<CastTextTrack>(subtitles.Count);
        foreach (var subtitle in subtitles)
        {
            var vttUri = _k7ServerService.GetAbsoluteUri(GetIndexedFileSubtitleVttQueryUriBuilder.Build(indexedFileId, subtitle.Index));
            if (vttUri is null)
                continue;

            tracks.Add(new CastTextTrack(
                ToCastTrackId(subtitle.Index),
                AppendEphemeralToken(vttUri.OriginalString, token),
                subtitle.Language,
                subtitle.Name ?? subtitle.Language));
        }

        return tracks;
    }

    /// <summary>A stream without an indexed file (federated): cast the player session itself.</summary>
    private async Task<bool> CastPlayerSourceAsync(CastDeviceInfo device, PlayerSource source, double duration, double startPosition, CancellationToken cancellationToken)
    {
        if (!CastServerAddress.IsReachableByReceiver(_k7ServerService)) return false;
        if (source.StreamSessionId is not Guid streamSessionId) return false;

        var streamUri = _k7ServerService.GetAbsoluteUri(source.Url);
        if (streamUri is null || !IsHttpUri(streamUri)) return false;

        var token = await _streamingService.GenerateEphemeralTokenAsync(streamSessionId, cancellationToken);
        if (token is null) return false;

        var cast = await _castService.CastAsync(new CastMediaRequest
        {
            StreamUrl = AppendEphemeralToken(streamUri.OriginalString, token),
            ContentType = source.MimeType ?? "application/x-mpegURL",
            DeviceId = ResolveDeviceId(device),
            Title = source.Title,
            ThumbnailUrl = ToAbsoluteUrl(source.CoverUrl),
            Duration = duration,
            StartPosition = startPosition
        });
        if (!cast)
        {
            await _streamingService.RevokeEphemeralTokenAsync(streamSessionId, cancellationToken);
            return false;
        }

        StopLocalVideo();
        _activeStreamSessionId = streamSessionId;
        _activeCast = null;
        _progress = null;
        _remoteControlService.StartCastSession(device.Name, false, source.Title, null, null, source.CoverUrl, duration, startPosition,
            media: new CastSessionMedia(source.MediaId, null, source.ThumbnailsUrl, source.Chapters));
        return true;
    }

    /// <summary>
    /// Keeps the progress of a movie or an episode while it plays on the receiver, like the
    /// local player does: resume and Continue watching then pick up where the TV stopped.
    /// A reload for another audio track keeps the same progress.
    /// </summary>
    private void StartProgress(CastMediaItem item, double startPosition, double duration)
    {
        if (item.IsAudio || item.MediaId is not Guid mediaId)
        {
            _progress = null;
            return;
        }

        if (_progress is { } current && current.MediaId == mediaId)
            return;

        _progress = new CastProgress(mediaId, item.IndexedFileId, Guid.NewGuid())
        {
            Position = startPosition,
            Duration = duration
        };
    }

    private void OnMediaStatusUpdated(CastMediaStatus status)
    {
        if (_progress is not { } progress)
            return;

        if (status.Duration > 0)
            progress.Duration = status.Duration;

        var state = status.State switch
        {
            "playing" => PlaybackState.Playing,
            "paused" => PlaybackState.Paused,
            "idle" => PlaybackState.Idle,
            _ => PlaybackState.Buffering
        };
        // Buffering often reports 0 while the receiver seeks: keep the last real position.
        if (state is not PlaybackState.Buffering && status.Position > 0)
            progress.Position = status.Position;

        if (state is PlaybackState.Buffering)
            return;

        if (state is PlaybackState.Idle)
        {
            _ = EndProgressAsync();
            return;
        }

        var now = DateTime.UtcNow;
        if (state == progress.LastState && now - progress.LastReportUtc < CastProgress.ReportInterval)
            return;

        progress.LastState = state;
        progress.LastReportUtc = now;
        _ = ReportProgressAsync(progress, state);
    }

    /// <summary>The cast ended outside K7 (TV, browser Cast menu): save where it stopped.</summary>
    private void OnCastStateChanged()
    {
        if (!_castService.IsCasting && _progress is not null)
            _ = EndProgressAsync();
    }

    private async Task EndProgressAsync()
    {
        if (_progress is not { } progress)
            return;

        _progress = null;
        await ReportProgressAsync(progress, PlaybackState.Idle);
    }

    private async Task ReportProgressAsync(CastProgress progress, PlaybackState state)
    {
        if (progress.Duration <= 0 || _activeStreamSessionId is not Guid streamSessionId)
            return;

        try
        {
            Guid? deviceId = Guid.TryParse(_deviceStorageService.Get(PreferenceKeys.DEVICE_ID), out var parsed) ? parsed : null;
            await _streamingService.ReportPlaybackProgressAsync(
                progress.MediaId,
                streamSessionId,
                progress.ReferenceId,
                progress.Position,
                progress.Duration,
                (int)state,
                deviceId,
                audioTrackIndex: _remoteControlService.SelectedAudioTrackIndex,
                subtitleTrackIndex: _remoteControlService.SelectedSubtitleTrackIndex,
                indexedFileId: progress.IndexedFileId);
        }
        catch (HttpRequestException)
        {
            // The next report carries the position again.
        }
    }

    private async Task RevokeQuietlyAsync(Guid streamSessionId, CancellationToken cancellationToken)
    {
        try
        {
            await _streamingService.RevokeEphemeralTokenAsync(streamSessionId, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // The token expires on its own; the new stream is already playing.
        }
    }

    /// <summary>
    /// Stop rather than pause: the local player saves its position now, and cannot later
    /// overwrite the progress the receiver reports with this older one.
    /// <summary>The user's subtitle look, so the TV matches the K7 player. The receiver's own
    /// default when the settings cannot be read: subtitles still show.</summary>
    private async Task<CastTextStyle?> LoadTextStyleAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _userPreferencesService.GetEffectiveVideoPlayerSettingsAsync(cancellationToken);
            return CastTextStyleMapping.FromSettings(settings);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    /// </summary>
    private void StopLocalVideo() => _playerService.Stop();

    /// <summary>Cast track ids must be positive; file track indexes start at 0.</summary>
    private static int ToCastTrackId(int subtitleTrackIndex) => subtitleTrackIndex + 1;

    /// <summary>The browser picker row carries no receiver id: let the platform choose.</summary>
    private string? ResolveDeviceId(CastDeviceInfo device) =>
        _castService.ListsDevices ? device.Id : null;

    private string? ToAbsoluteUrl(string? url) =>
        url is not null ? _k7ServerService.GetAbsoluteUri(url)?.ToString() : null;

    private static bool IsHttpUri(Uri uri) =>
        uri.IsAbsoluteUri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static string AppendEphemeralToken(string url, string token)
    {
        var separator = url.Contains('?') ? "&" : "?";
        return $"{url}{separator}ephemeral_token={Uri.EscapeDataString(token)}";
    }

    private sealed record ActiveCast(CastDeviceInfo Device, CastMediaItem Item, IReadOnlySet<int> TextSubtitleIndexes);

    private sealed class CastProgress(Guid mediaId, Guid indexedFileId, Guid referenceId)
    {
        /// <summary>Same pace as the local player while the state does not change.</summary>
        public static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(10);

        public Guid MediaId { get; } = mediaId;
        public Guid IndexedFileId { get; } = indexedFileId;
        public Guid ReferenceId { get; } = referenceId;
        public double Position { get; set; }
        public double Duration { get; set; }
        public PlaybackState? LastState { get; set; }
        public DateTime LastReportUtc { get; set; }
    }
}
