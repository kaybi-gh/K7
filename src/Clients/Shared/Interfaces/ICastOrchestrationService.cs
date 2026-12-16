using K7.Clients.Shared.Models;

namespace K7.Clients.Shared.Interfaces;

public interface ICastOrchestrationService
{
    /// <summary>Hands the video playing here to a Cast receiver. Local playback pauses only on success.</summary>
    Task<bool> CastCurrentVideoAsync(CastDeviceInfo device, CancellationToken cancellationToken = default);

    /// <summary>Hands the current track to a Cast receiver. Local playback pauses only on success.</summary>
    Task<bool> CastCurrentAudioAsync(CastDeviceInfo device, CancellationToken cancellationToken = default);

    /// <summary>Opens a stream session for a file that is not playing here and casts it.</summary>
    Task<bool> CastMediaAsync(CastDeviceInfo device, CastMediaItem item, CancellationToken cancellationToken = default);

    Task StopCastingAsync(CancellationToken cancellationToken = default);
}

public sealed record CastMediaItem
{
    public required Guid IndexedFileId { get; init; }
    public bool IsAudio { get; init; }
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? AlbumTitle { get; init; }
    public string? CoverUrl { get; init; }
    public double? Duration { get; init; }
    public double? StartPosition { get; init; }
}
