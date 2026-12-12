using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Helpers;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>A TMDb movie the catalog has as a special of a series, with a file to play.</summary>
public sealed record SpecialMovieCopy(
    string TmdbMovieId,
    Guid EpisodeId,
    Guid SerieId,
    string? SerieTitle,
    int SeasonNumber,
    int EpisodeNumber);

/// <summary>
/// Finds the TMDb movies the catalog has as specials. TheTVDB lists many anime movies among
/// the specials of their series and links each to its TMDb movie: the episode keeps that link
/// apart from its own TMDb number (<see cref="MediaExternalIdRules.TmdbMovieProviderName"/>).
/// Kept apart from <see cref="ExternalCatalogMatcher"/>: a special is not a copy of the movie
/// for the wishes, the arrival of a request or its destination, only for what Discover offers.
/// </summary>
public static class SpecialMovieMatcher
{
    public static CatalogSpecialDto ToDto(this SpecialMovieCopy copy, bool? requesterCanOpen = null) => new()
    {
        EpisodeId = copy.EpisodeId,
        SerieId = copy.SerieId,
        SerieTitle = copy.SerieTitle,
        SeasonNumber = copy.SeasonNumber,
        EpisodeNumber = copy.EpisodeNumber,
        RequesterCanOpen = requesterCanOpen
    };

    public static async Task<List<SpecialMovieCopy>> FindAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<string> tmdbMovieIds,
        CancellationToken cancellationToken = default)
    {
        if (tmdbMovieIds.Count == 0)
            return [];

        var rows = await context.Medias
            .OfType<SerieEpisode>()
            .AsNoTracking()
            .Where(e => e.ExternalIds.Any(x => x.ProviderName == MediaExternalIdRules.TmdbMovieProviderName && tmdbMovieIds.Contains(x.Value)))
            .Where(e => e.IndexedFiles.Any() || e.RemoteIndexedFiles.Any())
            .Select(e => new
            {
                e.Id,
                e.SerieId,
                SerieTitle = e.Serie.Title,
                e.Season.SeasonNumber,
                e.EpisodeNumber,
                Values = e.ExternalIds
                    .Where(x => x.ProviderName == MediaExternalIdRules.TmdbMovieProviderName)
                    .Select(x => x.Value)
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return rows
            .SelectMany(r => r.Values
                .Where(tmdbMovieIds.Contains)
                .Select(v => new SpecialMovieCopy(v, r.Id, r.SerieId, r.SerieTitle, r.SeasonNumber, r.EpisodeNumber)))
            .OrderBy(c => c.EpisodeId)
            .ToList();
    }
}
