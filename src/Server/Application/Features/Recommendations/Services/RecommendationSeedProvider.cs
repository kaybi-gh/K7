using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>A movie or serie the user finished, and how much it counts as a starting point.</summary>
public readonly record struct RecommendationSeed(Guid MediaId, double Weight);

/// <summary>Picks the titles a user recently finished, from which recommendations start.</summary>
public sealed class RecommendationSeedProvider(IApplicationDbContext context)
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

    /// <summary>
    /// Returns the movies and series the user most recently completed, most recent first. An
    /// episode counts for its serie, because recommendations are stored on the serie. Music is
    /// left out: it has no recommendation data and would otherwise fill the seed window.
    /// </summary>
    public async Task<IReadOnlyList<RecommendationSeed>> GetSeedsAsync(Guid userId, CancellationToken cancellationToken = default)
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

        var seeds = new List<RecommendationSeed>(seedIds.Count);
        foreach (var seedId in seedIds)
        {
            if (!ratingByMediaId.TryGetValue(seedId, out var rating))
            {
                seeds.Add(new RecommendationSeed(seedId, 1));
                continue;
            }

            if (rating < DislikedRatingThreshold)
                continue;

            seeds.Add(new RecommendationSeed(seedId, rating >= LikedRatingThreshold ? LikedSeedBoost : 1));
        }

        return seeds;
    }
}
