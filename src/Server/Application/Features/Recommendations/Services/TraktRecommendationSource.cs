using System.Text.Json;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>What Trakt recommends to an account, best first. Empty when Trakt is not linked.</summary>
public interface ITraktRecommendationReader
{
    Task<IReadOnlyList<TraktRecommendation>> GetUserRecommendationsAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Proposes the titles of the catalog that Trakt recommends to the user. Only used when the
/// administrator configured Trakt and the user linked an account that is enabled: otherwise it
/// returns nothing and no request leaves the server.
/// </summary>
public sealed class TraktRecommendationSource(
    IApplicationDbContext context,
    TraktClient traktClient,
    IScrobbleConfigProtector protector,
    IBoundedMemoryCache cache) : IRecommendationSource, ITraktRecommendationReader
{
    private const int MaxRecommendations = 50;

    // Trakt recomputes its recommendations slowly; one read per user every few hours is enough.
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromHours(6);

    public string Name => "trakt";

    public double Weight => 1;

    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var recommendations = await GetUserRecommendationsAsync(userId, cancellationToken);
        if (recommendations.Count == 0)
            return [];

        var tmdbIds = recommendations.Where(r => r.Tmdb is not null).Select(r => r.Tmdb!).Distinct().ToList();
        var imdbIds = recommendations.Where(r => r.Imdb is not null).Select(r => r.Imdb!).Distinct().ToList();
        var tvdbIds = recommendations.Where(r => r.Tvdb is not null).Select(r => r.Tvdb!).Distinct().ToList();

        var matches = await context.ExternalIds
            .AsNoTracking()
            .Where(e => e.MediaId != null && (e.Media is Movie || e.Media is Serie))
            .Where(e => (e.ProviderName == "tmdb" && tmdbIds.Contains(e.Value))
                || (e.ProviderName == "imdb" && imdbIds.Contains(e.Value))
                || (e.ProviderName == "tvdb" && tvdbIds.Contains(e.Value)))
            .Select(e => new { e.ProviderName, e.Value, MediaId = e.MediaId!.Value, IsShow = e.Media is Serie })
            .ToListAsync(cancellationToken);

        // The same number can be a movie and a show at TMDb: the kind is part of the key.
        var mediaIdByKey = matches
            .GroupBy(m => (m.ProviderName, m.Value, m.IsShow))
            .ToDictionary(g => g.Key, g => g.First().MediaId);

        var candidates = new List<RecommendationCandidate>();
        var seen = new HashSet<Guid>();
        for (var i = 0; i < recommendations.Count; i++)
        {
            var recommendation = recommendations[i];
            var mediaId = Find(mediaIdByKey, "tmdb", recommendation.Tmdb, recommendation.IsShow)
                ?? Find(mediaIdByKey, "imdb", recommendation.Imdb, recommendation.IsShow)
                ?? Find(mediaIdByKey, "tvdb", recommendation.Tvdb, recommendation.IsShow);

            if (mediaId is { } id && seen.Add(id))
                candidates.Add(new RecommendationCandidate(id, recommendations.Count - i));
        }

        return candidates;
    }

    public async Task<IReadOnlyList<TraktRecommendation>> GetUserRecommendationsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"trakt-recommendations|u:{userId}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is IReadOnlyList<TraktRecommendation> cachedList)
            return cachedList;

        var accessToken = await GetAccessTokenAsync(userId, cancellationToken);
        if (accessToken is null)
            return [];

        var recommendations = await traktClient.GetRecommendationsAsync(accessToken, MaxRecommendations, cancellationToken);
        cache.SetWithSize(cacheKey, recommendations, _cacheDuration);
        return recommendations;
    }

    private async Task<string?> GetAccessTokenAsync(Guid userId, CancellationToken cancellationToken)
    {
        var protectedConfig = await context.UserScrobblerAccounts
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.Provider == ScrobblerProvider.Trakt && a.IsEnabled)
            .OrderBy(a => a.Created)
            .Select(a => a.ConfigJson)
            .FirstOrDefaultAsync(cancellationToken);

        if (protectedConfig is null || !await traktClient.IsConfiguredAsync(cancellationToken))
            return null;

        try
        {
            using var config = JsonDocument.Parse(protector.Unprotect(protectedConfig));
            return config.RootElement.TryGetProperty("accessToken", out var token) && !string.IsNullOrWhiteSpace(token.GetString())
                ? token.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Guid? Find(
        Dictionary<(string ProviderName, string Value, bool IsShow), Guid> mediaIdByKey,
        string providerName,
        string? value,
        bool isShow) =>
        value is not null && mediaIdByKey.TryGetValue((providerName, value, isShow), out var mediaId) ? mediaId : null;
}
