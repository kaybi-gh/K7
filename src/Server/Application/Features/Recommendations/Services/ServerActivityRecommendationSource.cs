using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Uses what the other users of the server played. As a recommendation source it proposes the
/// movies and series finished by the users who finished the same titles as the current user. It
/// also ranks what the server played most lately, for the "Popular on this server" row.
/// Only counts leave this class: never who played what.
/// </summary>
public sealed class ServerActivityRecommendationSource(
    IApplicationDbContext context,
    RecommendationSeedProvider seedProvider,
    ServerActivityPrivacy privacy) : IRecommendationSource
{
    private const int MaxSimilarUsers = 50;
    private const int MaxCandidates = 300;
    private const int PopularWindowDays = 30;

    public string Name => "server";

    public double Weight => 1;

    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var seeds = await seedProvider.GetSeedsAsync(userId, cancellationToken);
        if (seeds.Count == 0)
            return [];

        var seedWeights = seeds.ToDictionary(s => s.MediaId, s => s.Weight);
        var seedIds = seedWeights.Keys.ToList();
        var optedOut = await privacy.GetOptedOutUserIdsAsync(cancellationToken);

        // Who else finished the titles this user finished, and how many of them.
        var overlaps = await context.UserMediaStates
            .AsNoTracking()
            .Where(s => s.UserId != userId && s.IsCompleted)
            .Where(s => seedIds.Contains(s.MediaId)
                || (s.Media is SerieEpisode && seedIds.Contains(((SerieEpisode)s.Media).SerieId)))
            .Select(s => new { s.UserId, MediaId = (Guid?)((SerieEpisode)s.Media).SerieId ?? s.MediaId })
            .Distinct()
            .ToListAsync(cancellationToken);

        var similarityByUserId = overlaps
            .Where(o => !optedOut.Contains(o.UserId))
            .GroupBy(o => o.UserId)
            .Select(g => new { UserId = g.Key, Similarity = g.Sum(o => seedWeights.GetValueOrDefault(o.MediaId)) })
            .Where(x => x.Similarity > 0)
            .OrderByDescending(x => x.Similarity)
            .ThenBy(x => x.UserId)
            .Take(MaxSimilarUsers)
            .ToDictionary(x => x.UserId, x => x.Similarity);

        if (similarityByUserId.Count < ServerActivityPrivacy.MinSupportingUsers)
            return [];

        var similarUserIds = similarityByUserId.Keys.ToList();
        var finished = await context.UserMediaStates
            .AsNoTracking()
            .Where(s => similarUserIds.Contains(s.UserId) && s.IsCompleted)
            .Where(s => s.Media is Movie || s.Media is SerieEpisode)
            .Select(s => new { s.UserId, MediaId = (Guid?)((SerieEpisode)s.Media).SerieId ?? s.MediaId })
            .Distinct()
            .ToListAsync(cancellationToken);

        return finished
            .Where(f => !seedWeights.ContainsKey(f.MediaId))
            .GroupBy(f => f.MediaId)
            .Where(g => g.Count() >= ServerActivityPrivacy.MinSupportingUsers)
            .Select(g => new RecommendationCandidate(g.Key, g.Sum(f => similarityByUserId[f.UserId])))
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.MediaId)
            .Take(MaxCandidates)
            .ToList();
    }

    /// <summary>
    /// Returns the movies, series and albums the most users played to the end in the last 30
    /// days, most played first. A title played by a single user is left out.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> GetPopularMediaIdsAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-PopularWindowDays);
        var optedOut = await privacy.GetOptedOutUserIdsAsync(cancellationToken);

        var plays = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.CompletedAt != null && s.CompletedAt >= cutoff)
            .Where(s => s.Media is Movie || s.Media is SerieEpisode || s.Media is MusicTrack)
            .Select(s => new
            {
                s.UserId,
                MediaId = (Guid?)((SerieEpisode)s.Media).SerieId ?? (Guid?)((MusicTrack)s.Media).AlbumId ?? s.MediaId
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        return plays
            .Where(p => !optedOut.Contains(p.UserId))
            .GroupBy(p => p.MediaId)
            .Select(g => new { MediaId = g.Key, Users = g.Count() })
            .Where(x => x.Users >= ServerActivityPrivacy.MinSupportingUsers)
            .OrderByDescending(x => x.Users)
            .ThenBy(x => x.MediaId)
            .Select(x => x.MediaId)
            .ToList();
    }
}
