using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Where each season of a series stands: what the provider lists, what the catalog can play,
/// what an open request already asks. Season 0, the specials, is left out: Sonarr and the
/// providers number it apart and nobody asks for it on its own.
/// A season with one playable episode is on the server, partly or fully: it is never asked for
/// again, and a request is fulfilled when each of its seasons has one.
/// </summary>
public sealed class SerieSeasonService(IApplicationDbContext context)
{
    /// <summary>
    /// The playable episodes of each season of the catalog series known under
    /// <paramref name="externalId"/> at <paramref name="providerName"/>, by season number.
    /// </summary>
    public async Task<Dictionary<int, int>> ReadCatalogSeasonsAsync(
        string providerName, string externalId, CancellationToken cancellationToken = default)
    {
        var episodes = await context.Medias
            .OfType<SerieEpisode>()
            .AsNoTracking()
            .Where(e => e.Serie.ExternalIds.Any(x => x.ProviderName == providerName && x.Value == externalId))
            .Where(e => e.IndexedFiles.Any() || e.RemoteIndexedFiles.Any())
            .Select(e => new { e.Season.SeasonNumber, e.EpisodeNumber })
            .ToListAsync(cancellationToken);

        return episodes
            .GroupBy(e => e.SeasonNumber)
            .ToDictionary(g => g.Key, g => g.Select(e => e.EpisodeNumber).Distinct().Count());
    }

    /// <summary>The requests of a series that still ask for something: pending, approved or failed.</summary>
    public Task<List<MediaRequest>> ReadOpenRequestsAsync(
        string providerName, string externalId, CancellationToken cancellationToken = default) =>
        context.MediaRequests
            .AsNoTracking()
            .Where(r => r.ProviderName == providerName && r.MediaType == MediaType.Serie && r.ExternalId == externalId)
            .Where(r => r.Status == MediaRequestStatus.Pending
                || r.Status == MediaRequestStatus.Approved
                || r.Status == MediaRequestStatus.Failed)
            .ToListAsync(cancellationToken);

    /// <summary>The seasons of the series an administrator refused: a follow does not ask for them again.</summary>
    public async Task<HashSet<int>> ReadDeclinedSeasonsAsync(
        string providerName, string externalId, CancellationToken cancellationToken = default)
    {
        var declined = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.ProviderName == providerName && r.MediaType == MediaType.Serie && r.ExternalId == externalId)
            .Where(r => r.Status == MediaRequestStatus.Declined)
            .Select(r => r.Seasons)
            .ToListAsync(cancellationToken);

        return declined.SelectMany(MediaRequest.ParseSeasons).ToHashSet();
    }

    /// <summary>Every season of the series at the provider, specials aside, with where it stands.</summary>
    public async Task<IReadOnlyList<ExternalSeasonDto>> GetSeasonsAsync(
        string providerName, ExternalTitleDetails details, CancellationToken cancellationToken = default)
    {
        if (details.Seasons is not { Count: > 0 } seasons)
            return [];

        var externalId = details.Title.ExternalId;
        var catalog = await ReadCatalogSeasonsAsync(providerName, externalId, cancellationToken);
        var open = await ReadOpenRequestsAsync(providerName, externalId, cancellationToken);
        return Build(seasons, catalog, open);
    }

    /// <summary>
    /// Where each season stands. A request made before seasons could be chosen asks for the
    /// whole series: every season it does not have reads as requested.
    /// </summary>
    public static IReadOnlyList<ExternalSeasonDto> Build(
        IReadOnlyList<ExternalSeason> seasons,
        IReadOnlyDictionary<int, int> catalog,
        IEnumerable<MediaRequest> openRequests)
    {
        var requested = new HashSet<int>();
        var wholeSeries = false;
        foreach (var request in openRequests)
        {
            var numbers = request.SeasonNumbers;
            if (numbers.Count == 0)
                wholeSeries = true;
            requested.UnionWith(numbers);
        }

        return seasons
            .Where(s => s.Number >= SerieSeasonRules.MinSeason)
            .DistinctBy(s => s.Number)
            .OrderBy(s => s.Number)
            .Select(s =>
            {
                var available = catalog.GetValueOrDefault(s.Number);
                var state = available > 0
                    ? (available >= s.EpisodeCount ? ExternalSeasonState.Present : ExternalSeasonState.Partial)
                    : wholeSeries || requested.Contains(s.Number)
                        ? ExternalSeasonState.Requested
                        : ExternalSeasonState.Absent;
                return new ExternalSeasonDto
                {
                    Number = s.Number,
                    Name = s.Name,
                    EpisodeCount = s.EpisodeCount,
                    AvailableEpisodeCount = available,
                    Year = s.AirDate?.Year,
                    PosterUrl = s.PosterUrl,
                    State = state
                };
            })
            .ToList();
    }
}
