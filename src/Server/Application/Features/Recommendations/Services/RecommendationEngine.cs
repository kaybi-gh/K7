using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Home.Queries.GetHomeFeedItems;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Medias;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Merges the recommendation sources by rank. A title is ranked by where each source places it,
/// not by the raw scores, which are not comparable from one source to the other: a title that
/// several sources place high comes first.
/// </summary>
public sealed class RecommendationEngine(
    IApplicationDbContext context,
    IEnumerable<IRecommendationSource> sources,
    ITasteProfileService tasteProfileService,
    MediaAccessFilter mediaAccessFilter,
    ILogger<RecommendationEngine> logger) : IRecommendationEngine
{
    // Reciprocal rank fusion constant: the higher, the less the very first ranks dominate.
    private const double RankSmoothing = 20;
    private const int QueryChunkSize = 500;

    public async Task<IReadOnlyList<Guid>> GetRecommendedMediaIdsAsync(
        RecommendationQuery query,
        CancellationToken cancellationToken = default)
    {
        var fused = new Dictionary<Guid, double>();
        foreach (var source in sources)
        {
            IReadOnlyList<RecommendationCandidate> candidates;
            try
            {
                candidates = await source.GetCandidatesAsync(query.UserId, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One failing source (an external service that is down) must not empty the row.
                logger.LogWarning(ex, "Recommendation source {Source} failed", source.Name);
                continue;
            }

            for (var rank = 0; rank < candidates.Count; rank++)
            {
                var mediaId = candidates[rank].MediaId;
                fused[mediaId] = fused.GetValueOrDefault(mediaId) + (source.Weight / (RankSmoothing + rank + 1));
            }
        }

        if (fused.Count == 0)
            return [];

        var ordered = fused
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key)
            .Select(x => x.Key)
            .ToList();

        return await FilterAsync(ordered, query, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> FilterAsync(
        IReadOnlyList<Guid> orderedMediaIds,
        RecommendationQuery query,
        CancellationToken cancellationToken = default)
    {
        if (orderedMediaIds.Count == 0)
            return [];

        var candidateIds = orderedMediaIds.ToList();
        if (!query.IncludePlayed)
        {
            var profile = await tasteProfileService.GetAsync(query.UserId, cancellationToken);
            candidateIds = candidateIds.Where(id => !profile.ConsumedMediaIds.Contains(id)).ToList();
        }

        var allowedIds = new HashSet<Guid>();
        foreach (var chunk in candidateIds.Chunk(QueryChunkSize))
        {
            var medias = context.Medias
                .AsNoTracking()
                .Where(m => chunk.Contains(m.Id))
                .Where(m => m is Movie || m is Serie || m is MusicAlbum);

            medias = CatalogMediaAvailabilityHelper.WhereHasPlayableFiles(medias);
            medias = HomeFeedQueryFilters.ApplyFamilyFilter(medias, query.MediaTypes);
            if (query.LibraryIds is { Length: > 0 })
                medias = medias.WhereAvailableInLibraries(context, query.LibraryIds);

            medias = await mediaAccessFilter.ApplyAllAsync(medias, query.UserId, query.SharedProfileId, cancellationToken);
            allowedIds.UnionWith(await medias.Select(m => m.Id).ToListAsync(cancellationToken));
        }

        return candidateIds
            .Where(allowedIds.Contains)
            .Skip((query.PageNumber - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();
    }
}
