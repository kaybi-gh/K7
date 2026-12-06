using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Services;

public class HomeRecommendationService(
    IApplicationDbContext context,
    MediaAccessFilter mediaAccessFilter,
    IUser currentUser) : IHomeRecommendationService
{
    private const int SeedLimit = 20;
    private const int SeedStateLimit = 10;
    private const int MinSessionSeeds = 5;

    // Several episodes of one serie collapse into a single seed, so more rows than seeds are read.
    private const int SeedSessionScanLimit = 200;
    private const int SeedStateScanLimit = 100;

    // A user rating, normalized to 0..1, below this drops the seed; at or above the liked
    // threshold it weighs more than an unrated seed.
    private const double DislikedRatingThreshold = 0.4;
    private const double LikedRatingThreshold = 0.8;
    private const double LikedSeedBoost = 1.5;

    // Genre overlap only boosts candidates already surfaced by the provider-based recommendation
    // signal; it never introduces new candidates on its own.
    private const double GenreBoostFactor = 0.5;

    public async Task<IReadOnlyList<Guid>> GetRecommendedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var seeds = await GetSeedsAsync(userId, cancellationToken);
        if (seeds.Count == 0)
            return [];

        return await GetRecommendationsForSeedsAsync(userId, seeds, libraryIds, pageNumber, pageSize, cancellationToken);
    }

    public async Task<string?> GetBecauseYouWatchedTitleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var seed = await GetBecauseYouWatchedSeedAsync(userId, cancellationToken);
        return seed?.Title;
    }

    public async Task<IReadOnlyList<Guid>> GetBecauseYouWatchedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var seed = await GetBecauseYouWatchedSeedAsync(userId, cancellationToken);
        if (seed is null)
            return [];

        return await GetRecommendationsForSeedsAsync(userId, [new Seed(seed.Value.MediaId, 1)], libraryIds, pageNumber, pageSize, cancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> GetRecommendationsForSeedsAsync(
        Guid userId,
        IReadOnlyList<Seed> seeds,
        Guid[]? libraryIds,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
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
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        var gates = await mediaAccessFilter.GetContentGatesAsync(userId, sharedProfileId, cancellationToken);
        var scoredCandidates = new Dictionary<Guid, (double Score, DateTimeOffset Created)>();
        foreach (var externalIdBatch in externalIdValues.Chunk(500))
        {
            var query = context.Medias
                .AsNoTracking()
                .Where(m => !seedMediaIds.Contains(m.Id))
                .Where(m => m.ExternalIds.Any(e => externalIdBatch.Contains(e.Value)));

            if (libraryIds is { Length: > 0 })
                query = query.WhereAvailableInLibraries(context, libraryIds);

            query = mediaAccessFilter.ApplyExclusions(query, userId);
            if (gates.RestrictionProfile is not null)
                query = ContentRestrictionEvaluator.ApplyRestriction(query, gates.RestrictionProfile);
            if (gates.AgeGate is not null)
                query = mediaAccessFilter.ApplyAgeRestriction(query, gates.AgeGate);

            var candidates = await query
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
                var totalScore = externalScore + (GenreBoostFactor * genreScore);
                scoredCandidates.TryAdd(candidate.Id, (totalScore, candidate.Created));
            }
        }

        var ranked = scoredCandidates
            .Select(candidate => new { candidate.Key, candidate.Value.Score, candidate.Value.Created })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Created)
            .Select(x => x.Key)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return ranked;
    }

    private async Task<(Guid MediaId, string Title)?> GetBecauseYouWatchedSeedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var seeds = await GetSeedsAsync(userId, cancellationToken);
        if (seeds.Count == 0)
            return null;

        var seedId = seeds[0].MediaId;
        var title = await context.Medias
            .AsNoTracking()
            .Where(m => m.Id == seedId)
            .Select(m => m.Title)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(title) ? null : (seedId, title);
    }

    /// <summary>
    /// Returns the movies and series the user most recently completed, most recent first. An
    /// episode counts for its serie, because recommendations are stored on the serie. Music is
    /// left out: it has no recommendation data and would otherwise fill the seed window.
    /// </summary>
    private async Task<List<Seed>> GetSeedsAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Only sessions that met the playback completion threshold seed recommendations.
        // Brief opens (StoppedAt without CompletedAt) must not pollute the feed.
        var fromSessions = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.CompletedAt != null && (s.Media is Movie || s.Media is SerieEpisode))
            .OrderByDescending(s => s.CompletedAt)
            .Take(SeedSessionScanLimit)
            .Select(s => new { s.MediaId, SerieId = (Guid?)((SerieEpisode)s.Media).SerieId })
            .ToListAsync(cancellationToken);

        var seedIds = fromSessions
            .Select(s => s.SerieId ?? s.MediaId)
            .Distinct()
            .Take(SeedLimit)
            .ToList();

        if (seedIds.Count < MinSessionSeeds)
        {
            var fromStates = await context.UserMediaStates
                .AsNoTracking()
                .Where(s => s.UserId == userId && s.IsCompleted && (s.Media is Movie || s.Media is SerieEpisode))
                .OrderByDescending(s => s.LastInteractedAt)
                .Take(SeedStateScanLimit)
                .Select(s => new { s.MediaId, SerieId = (Guid?)((SerieEpisode)s.Media).SerieId })
                .ToListAsync(cancellationToken);

            seedIds = [.. seedIds.Concat(fromStates.Select(s => s.SerieId ?? s.MediaId).Distinct().Take(SeedStateLimit)).Distinct()];
        }

        if (seedIds.Count == 0)
            return [];

        var ratings = await context.Ratings
            .AsNoTracking()
            .OfType<UserRating>()
            .Where(r => r.UserId == userId && seedIds.Contains(r.MediaId))
            .Select(r => new { r.MediaId, r.Value, r.MinimumValue, r.MaximumValue })
            .ToListAsync(cancellationToken);

        var ratingByMediaId = ratings
            .Where(r => r.MaximumValue > r.MinimumValue)
            .GroupBy(r => r.MediaId)
            .ToDictionary(g => g.Key, g => g.Max(r => (r.Value - r.MinimumValue) / (r.MaximumValue - r.MinimumValue)));

        var seeds = new List<Seed>(seedIds.Count);
        foreach (var seedId in seedIds)
        {
            if (!ratingByMediaId.TryGetValue(seedId, out var rating))
            {
                seeds.Add(new Seed(seedId, 1));
                continue;
            }

            if (rating < DislikedRatingThreshold)
                continue;

            seeds.Add(new Seed(seedId, rating >= LikedRatingThreshold ? LikedSeedBoost : 1));
        }

        return seeds;
    }

    private readonly record struct Seed(Guid MediaId, double Weight);
}
