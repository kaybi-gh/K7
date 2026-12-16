using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;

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

    private Guid? _activeStreamSessionId;

    public CastOrchestrationService(
        ICastService castService,
        IPlayerService playerService,
        IAudioPlayerService audioPlayerService,
        IStreamingService streamingService,
        IK7ServerService k7ServerService,
        IDeviceStorageService deviceStorageService,
        IRemoteControlService remoteControlService)
    {
        _castService = castService;
        _playerService = playerService;
        _audioPlayerService = audioPlayerService;
        _streamingService = streamingService;
        _k7ServerService = k7ServerService;
        _deviceStorageService = deviceStorageService;
        _remoteControlService = remoteControlService;
    }

    public async Task<bool> CastCurrentVideoAsync(CastDeviceInfo device, CancellationToken cancellationToken = default)
    {
        if (!CastServerAddress.IsReachableByReceiver(_k7ServerService)) return false;

        var source = _playerService.Source;
        if (source?.StreamSessionId is null || source.Url is null) return false;

        var token = await _streamingService.GenerateEphemeralTokenAsync(source.StreamSessionId.Value, cancellationToken);
        if (token is null) return false;

        var duration = _playerService.Duration;
        var startPosition = _playerService.CurrentTime;
        var cast = await _castService.CastAsync(new CastMediaRequest
        {
            StreamUrl = AppendEphemeralToken(source.Url, token),
            ContentType = source.MimeType ?? "application/x-mpegURL",
            DeviceId = ResolveDeviceId(device),
            Title = source.Title,
            ThumbnailUrl = ToAbsoluteUrl(source.CoverUrl),
            Duration = duration,
            StartPosition = startPosition
        });
        if (!cast)
            return false;

        _activeStreamSessionId = source.StreamSessionId.Value;
        _playerService.Pause();
        _remoteControlService.StartCastSession(device.Name, false, source.Title, null, null, source.CoverUrl, duration, startPosition);
        return true;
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

        if (!await CastMediaAsync(device, item, cancellationToken))
            return false;

        _audioPlayerService.Pause();
        return true;
    }

    public async Task<bool> CastMediaAsync(CastDeviceInfo device, CastMediaItem item, CancellationToken cancellationToken = default)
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
            StartSeconds = item.StartPosition is > 1 ? item.StartPosition : null
        }, cancellationToken);
        var streamUri = _k7ServerService.GetAbsoluteUri(session?.Source?.Uri.OriginalString);
        if (session is null || streamUri is null || !IsHttpUri(streamUri)) return false;

        var token = await _streamingService.GenerateEphemeralTokenAsync(session.Id, cancellationToken);
        if (token is null) return false;

        var duration = item.Duration ?? 0;
        var startPosition = item.StartPosition ?? 0;
        var cast = await _castService.CastAsync(new CastMediaRequest
        {
            StreamUrl = AppendEphemeralToken(streamUri.OriginalString, token),
            ContentType = session.Source?.MimeType ?? (item.IsAudio ? "audio/mpeg" : "application/x-mpegURL"),
            DeviceId = ResolveDeviceId(device),
            Title = item.Title,
            Subtitle = item.Artist,
            ThumbnailUrl = ToAbsoluteUrl(item.CoverUrl),
            Duration = item.Duration,
            StartPosition = startPosition
        });
        if (!cast)
        {
            await _streamingService.RevokeEphemeralTokenAsync(session.Id, cancellationToken);
            return false;
        }

        _activeStreamSessionId = session.Id;
        _remoteControlService.StartCastSession(device.Name, item.IsAudio, item.Title, item.Artist, item.AlbumTitle, item.CoverUrl, duration, startPosition);
        return true;
    }

    public async Task StopCastingAsync(CancellationToken cancellationToken = default)
    {
        await _castService.StopCastingAsync();

        if (_activeStreamSessionId is not null)
        {
            await _streamingService.RevokeEphemeralTokenAsync(_activeStreamSessionId.Value, cancellationToken);
            _activeStreamSessionId = null;
        }
    }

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
}
