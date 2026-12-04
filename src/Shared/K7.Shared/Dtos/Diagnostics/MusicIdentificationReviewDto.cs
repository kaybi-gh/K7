using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Diagnostics;

/// <summary>
/// Identification of a music album that waits for an administrator review.
/// </summary>
public sealed record MusicIdentificationReviewDto
{
    public required MusicIdentificationReviewReason Reason { get; init; }
    public MusicIdentificationConfidence? Confidence { get; init; }
    /// <summary>Score of the retained candidate, from 0 to 1.</summary>
    public double? Score { get; init; }
    public MusicIdentificationSource? Source { get; init; }
    public IReadOnlyList<MusicIdentificationCandidateDto> Candidates { get; init; } = [];
}

/// <summary>
/// One provider candidate the administrator can pick for the album.
/// </summary>
public sealed record MusicIdentificationCandidateDto
{
    /// <summary>MusicBrainz release-group id.</summary>
    public required string ExternalId { get; init; }
    public string? ReleaseId { get; init; }
    public string? Title { get; init; }
    public string? ArtistName { get; init; }
    public int? Year { get; init; }
    public int? TrackCount { get; init; }
    /// <summary>Candidate score, from 0 to 1.</summary>
    public double Score { get; init; }
    public MusicIdentificationSource Source { get; init; }
}
