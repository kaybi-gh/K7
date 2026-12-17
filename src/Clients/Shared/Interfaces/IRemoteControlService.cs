using K7.Clients.Shared.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files;

namespace K7.Clients.Shared.Interfaces;

public interface IRemoteControlService
{
    bool IsControlling { get; }
    bool IsAudio { get; }
    bool IsCastSession { get; }
    Guid? TargetDeviceId { get; }
    string? TargetDeviceName { get; }

    RemotePlaybackState PlaybackState { get; }
    double Position { get; }
    double Duration { get; }
    double Volume { get; }
    double PlaybackRate { get; }
    AspectRatioMode AspectRatio { get; }
    int? SelectedAudioTrackIndex { get; }
    int? SelectedSubtitleTrackIndex { get; }
    IReadOnlyList<RemoteTrackInfoDto> AudioTracks { get; }
    IReadOnlyList<RemoteTrackInfoDto> SubtitleTracks { get; }
    IReadOnlyList<ChapterMarkerDto> Chapters { get; }

    string? Title { get; }
    string? Artist { get; }
    string? AlbumTitle { get; }
    string? CoverUrl { get; }
    string? ThumbnailsUrl { get; }
    Guid? MediaId { get; }
    Guid? IndexedFileId { get; }

    event Action? SessionChanged;
    event Action? StateChanged;

    /// <summary>Cast session only: the user picked an audio track. Returns false when it could not be applied.</summary>
    event Func<int, Task<bool>>? CastAudioTrackRequested;

    /// <summary>Cast session only: the user picked a subtitle track, or none (null).
    /// Returns false when it could not be applied.</summary>
    event Func<int?, Task<bool>>? CastSubtitleTrackRequested;

    void StartSession(Guid targetDeviceId, string targetDeviceName, RemotePlaybackRequestDto request);
    void StartCastSession(string deviceName, bool isAudio, string? title, string? artist, string? albumTitle, string? coverUrl, double duration, double startPosition, CastSessionTracks? tracks = null, CastSessionMedia? media = null);
    void EndSession();

    Task SendPlayAsync();
    Task SendPauseAsync();
    Task SendStopAsync();
    Task ReleaseControlAsync();
    Task SendSeekAsync(double position);
    Task SendVolumeAsync(double volume);
    Task SendAudioTrackAsync(int trackIndex);
    Task SendSubtitleTrackAsync(int trackIndex);
    Task SendPlaybackRateAsync(double rate);
    Task SendAspectRatioAsync(AspectRatioMode mode);
}

/// <summary>The title on the Cast receiver: what the seek bar and Resume here need.</summary>
public sealed record CastSessionMedia(
    Guid? MediaId,
    Guid? IndexedFileId,
    string? ThumbnailsUrl,
    IReadOnlyList<ChapterMarkerDto>? Chapters);

/// <summary>Tracks a Cast receiver can switch between, and the ones playing.</summary>
public sealed record CastSessionTracks(
    IReadOnlyList<RemoteTrackInfoDto> AudioTracks,
    IReadOnlyList<RemoteTrackInfoDto> SubtitleTracks,
    int? SelectedAudioTrackIndex,
    int? SelectedSubtitleTrackIndex);
