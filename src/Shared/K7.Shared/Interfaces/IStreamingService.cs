using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;

namespace K7.Shared.Interfaces;

public interface IStreamingService
{
    Task<IndexedFileStreamUri?> GetIndexedFileStreamUriAsync(GetIndexedFileStreamsUriQuery query, CancellationToken cancellationToken = default);
    Task<StreamingSessionDto?> CreateStreamSessionAsync(CreateStreamSessionRequest request, CancellationToken cancellationToken = default);
    Task<StreamingSessionDto?> CreateRemoteStreamSessionAsync(CreateRemoteStreamSessionRequest request, CancellationToken cancellationToken = default);
    Task ReportPlaybackProgressAsync(Guid mediaId, Guid sessionId, Guid referenceId, double position, double duration, int state, Guid? deviceId = null, Guid? playlistId = null, Guid? sharedProfileId = null, Guid? syncPlayGroupId = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, Guid? indexedFileId = null, CancellationToken cancellationToken = default);
    Task<string?> GenerateEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default);
    Task RevokeEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default);

    /// <summary>Whether the whole WebVTT of a text subtitle track can be served now.</summary>
    Task<SubtitleVttAvailability> GetSubtitleVttAvailabilityAsync(Guid indexedFileId, int subtitleTrackIndex, CancellationToken cancellationToken = default);
}

public enum SubtitleVttAvailability
{
    /// <summary>The complete track is served.</summary>
    Ready,
    /// <summary>The server is still extracting the track: ask again later.</summary>
    Extracting,
    /// <summary>The track cannot be served as WebVTT.</summary>
    Unavailable
}
