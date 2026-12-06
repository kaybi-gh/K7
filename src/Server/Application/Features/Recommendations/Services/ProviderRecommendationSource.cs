using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Proposes the titles the metadata provider lists as recommendations of what the user finished.
/// Only titles present in the catalog come out.
/// </summary>
public sealed class ProviderRecommendationSource(
    IApplicationDbContext context,
    RecommendationSeedProvider seedProvider) : IRecommendationSource
{
    // Genre overlap only boosts candidates already surfaced by the provider-based recommendation
    // signal; it never introduces new candidates on its own.
    private const double GenreBoostFactor = 0.5;

    public string Name => "provider";

    public double Weight => 1;

    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var seeds = await seedProvider.GetSeedsAsync(userId, cancellationToken);
        return await GetCandidatesForSeedsAsync(seeds, cancellationToken);
    }

    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesForSeedsAsync(
        IReadOnlyList<RecommendationSeed> seeds,
        CancellationToken cancellationToken = default)
    {
        if (seeds.Count == 0)
            return [];

        var seedMediaIds = seeds.Select(s => s.MediaId).ToList();
        var recommendations = await context.MediaRecommendations
            .AsNoTracking()
            .Where(r => seedMediaIds.Contains(r.MediaId))
            .ToListAsync(cancellationToken);

        if (recommendations.Count == 0)
            return [];

        var seedGenresByMediaId = await context.Medias
            .AsNoTracking()
            .Where(m => seedMediaIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                Genres = m.MetadataTags
                    .Where(mt => mt.MetadataTag.Kind == MetadataTagKind.Genre)
                    .Select(mt => mt.MetadataTag.NormalizedKey)
                    .ToList()
            })
            .ToDictionaryAsync(x => x.Id, x => x.Genres, cancellationToken);

        var scoreByExternalKey = new Dictionary<(string Provider, string ExternalId), double>();
        var genreWeightByKey = new Dictionary<string, double>();
        for (var i = 0; i < seeds.Count; i++)
        {
            var seedId = seeds[i].MediaId;
            var seedWeight = (seeds.Count - i) * seeds[i].Weight;

            foreach (var rec in recommendations.Where(r => r.MediaId == seedId))
            {
                foreach (var externalId in rec.RecommendedIds)
                {
                    var key = (rec.ProviderName, externalId);
                    scoreByExternalKey[key] = scoreByExternalKey.GetValueOrDefault(key) + seedWeight;
                }
            }

            if (seedGenresByMediaId.TryGetValue(seedId, out var genres))
            {
                foreach (var genre in genres)
                    genreWeightByKey[genre] = genreWeightByKey.GetValueOrDefault(genre) + seedWeight;
            }
        }

        if (scoreByExternalKey.Count == 0)
            return [];

        var externalIdValues = scoreByExternalKey.Keys.Select(k => k.ExternalId).Distinct().ToList();
        var scored = new Dictionary<Guid, (double Score, DateTimeOffset Created)>();
        foreach (var externalIdBatch in externalIdValues.Chunk(500))
        {
            var candidates = await context.Medias
                .AsNoTracking()
                .Where(m => !seedMediaIds.Contains(m.Id))
                .Where(m => m.ExternalIds.Any(e => externalIdBatch.Contains(e.Value)))
                .Select(m => new
                {
                    m.Id,
                    ExternalIds = m.ExternalIds.Select(e => new { e.ProviderName, e.Value }).ToList(),
                    Genres = m.MetadataTags
                        .Where(mt => mt.MetadataTag.Kind == MetadataTagKind.Genre)
                        .Select(mt => mt.MetadataTag.NormalizedKey)
                        .ToList(),
                    m.Created
                })
                .ToListAsync(cancellationToken);

            foreach (var candidate in candidates)
            {
                var externalScore = candidate.ExternalIds
                    .Sum(e => scoreByExternalKey.GetValueOrDefault((e.ProviderName, e.Value)));
                if (externalScore <= 0)
                    continue;

                var genreScore = candidate.Genres.Sum(g => genreWeightByKey.GetValueOrDefault(g));
                scored.TryAdd(candidate.Id, (externalScore + (GenreBoostFactor * genreScore), candidate.Created));
            }
        }

        return scored
            .OrderByDescending(x => x.Value.Score)
            .ThenByDescending(x => x.Value.Created)
            .Select(x => new RecommendationCandidate(x.Key, x.Value.Score))
            .ToList();
    }
}
