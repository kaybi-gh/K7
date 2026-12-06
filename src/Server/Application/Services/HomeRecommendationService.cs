using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Services;

public class HomeRecommendationService(
    IApplicationDbContext context,
    IRecommendationEngine engine,
    RecommendationSeedProvider seedProvider,
    ProviderRecommendationSource providerSource,
    TasteProfileRecommendationSource tasteSource,
    ServerActivityRecommendationSource serverActivitySource,
    ExternalTrendingService externalTrendingService,
    IUser currentUser) : IHomeRecommendationService
{
    public async Task<IReadOnlyList<Guid>> GetRecommendedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = await BuildQueryAsync(userId, libraryIds, mediaTypes, pageNumber, pageSize, cancellationToken);
        return await engine.GetRecommendedMediaIdsAsync(query, cancellationToken);
    }

    public async Task<string?> GetBecauseYouWatchedTitleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var seed = await GetBecauseYouWatchedSeedAsync(userId, cancellationToken);
        return seed?.Title;
    }

    public async Task<IReadOnlyList<Guid>> GetBecauseYouWatchedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var seed = await GetBecauseYouWatchedSeedAsync(userId, cancellationToken);
        if (seed is null)
            return [];

        var candidates = await providerSource.GetCandidatesForSeedsAsync(
            [new RecommendationSeed(seed.Value.MediaId, 1)],
            cancellationToken);

        var query = await BuildQueryAsync(userId, libraryIds, mediaTypes, pageNumber, pageSize, cancellationToken);
        return await engine.FilterAsync([.. candidates.Select(c => c.MediaId)], query, cancellationToken);
    }

    public async Task<string?> GetBecauseYouLikeGenreAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var genre = await tasteSource.GetSignatureGenreAsync(userId, cancellationToken);
        return genre?.DisplayName;
    }

    public async Task<IReadOnlyList<Guid>> GetBecauseYouLikeMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var genre = await tasteSource.GetSignatureGenreAsync(userId, cancellationToken);
        if (genre is null)
            return [];

        var candidates = await tasteSource.GetCandidatesAsync(userId, genre.TagId, cancellationToken);
        var query = await BuildQueryAsync(userId, libraryIds, mediaTypes, pageNumber, pageSize, cancellationToken);
        return await engine.FilterAsync([.. candidates.Select(c => c.MediaId)], query, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetPopularOnServerMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var popularIds = await serverActivitySource.GetPopularMediaIdsAsync(cancellationToken);
        var query = await BuildQueryAsync(userId, libraryIds, mediaTypes, pageNumber, pageSize, cancellationToken);
        return await engine.FilterAsync(popularIds, query with { IncludePlayed = true }, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetTrendingWorldwideMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var trendingIds = await externalTrendingService.GetTrendingMediaIdsAsync(cancellationToken);
        var query = await BuildQueryAsync(userId, libraryIds, mediaTypes, pageNumber, pageSize, cancellationToken);
        return await engine.FilterAsync(trendingIds, query with { IncludePlayed = true }, cancellationToken);
    }

    private async Task<RecommendationQuery> BuildQueryAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        return new RecommendationQuery(userId, sharedProfileId, libraryIds, mediaTypes, pageNumber, pageSize);
    }

    private async Task<(Guid MediaId, string Title)?> GetBecauseYouWatchedSeedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var seeds = await seedProvider.GetSeedsAsync(userId, cancellationToken);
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
}
