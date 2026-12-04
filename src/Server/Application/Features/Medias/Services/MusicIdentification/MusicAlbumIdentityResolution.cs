using System.Text.Json;
using K7.Server.Application.Common;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// One candidate kept for the review queue.
/// </summary>
public sealed record MusicAlbumCandidateSummary
{
    public required string ExternalId { get; init; }
    public string? ReleaseId { get; init; }
    public string? Title { get; init; }
    public string? ArtistName { get; init; }
    public int? Year { get; init; }
    public int? TrackCount { get; init; }
    public double Score { get; init; }
    public MusicIdentificationSource Source { get; init; }
}

/// <summary>
/// Outcome of the album identification cascade.
/// </summary>
public sealed record MusicAlbumIdentityResolution
{
    /// <summary>Provider identity to store. Null when nothing is trusted enough to be applied.</summary>
    public MusicAlbumIdentityMatch? Match { get; init; }

    /// <summary>
    /// Confidence zone. Null when the provider cannot list candidates (legacy single-hit search):
    /// the album is then handled as before the cascade existed.
    /// </summary>
    public MusicIdentificationConfidence? Confidence { get; init; }

    public MusicIdentificationSource Source { get; init; }
    public double? Score { get; init; }
    public MusicIdentificationReviewReason? ReviewReason { get; init; }
    public IReadOnlyList<MusicAlbumCandidateSummary> Candidates { get; init; } = [];

    /// <summary>
    /// True when a provider call failed during the search. A poor result is then no evidence
    /// against what the album already holds.
    /// </summary>
    public bool ProviderFailed { get; init; }
}

/// <summary>
/// Provider ids that make a metadata refresh rewrite a music album.
/// </summary>
public static class MusicAlbumProviderIdentity
{
    private static readonly string[] _names = [MetadataProviderNames.MusicBrainz, "musicbrainz-release"];

    /// <summary>
    /// Removes the provider identity of an album and returns the removed ids, so the caller can
    /// delete them from the store.
    /// </summary>
    public static IReadOnlyList<ExternalId> Remove(MusicAlbum album)
    {
        var removed = album.ExternalIds
            .Where(e => _names.Contains(e.ProviderName, StringComparer.OrdinalIgnoreCase))
            .ToList();
        foreach (var externalId in removed)
            album.ExternalIds.Remove(externalId);

        return removed;
    }
}

/// <summary>
/// JSON storage of the review candidates on the album row.
/// </summary>
public static class MusicAlbumCandidateSummarySerializer
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    public static string? Serialize(IReadOnlyList<MusicAlbumCandidateSummary> candidates) =>
        candidates.Count == 0 ? null : JsonSerializer.Serialize(candidates, _options);

    public static IReadOnlyList<MusicAlbumCandidateSummary> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<MusicAlbumCandidateSummary>>(json, _options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
