using K7.Server.Domain.Models;

namespace K7.Server.Domain.Interfaces;

/// <summary>
/// Provider able to list several album candidates so the caller can score them
/// against the local files instead of trusting the first search hit.
/// </summary>
public interface IMusicAlbumCandidateProvider
{
    string ProviderName { get; }

    /// <summary>Album search. Candidates come without tracklist.</summary>
    Task<IReadOnlyList<MusicAlbumCandidate>> SearchAlbumCandidatesAsync(
        MusicAlbumSearchQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>Releases that contain a recording with this title (and artist when known).</summary>
    Task<IReadOnlyList<MusicAlbumCandidate>> SearchAlbumCandidatesByTrackAsync(
        string trackTitle,
        string? artist,
        CancellationToken cancellationToken = default);

    /// <summary>Tracklist of one release, empty when it cannot be fetched.</summary>
    Task<IReadOnlyList<MusicAlbumCandidateTrack>> GetCandidateTracksAsync(
        string releaseId,
        CancellationToken cancellationToken = default);
}
