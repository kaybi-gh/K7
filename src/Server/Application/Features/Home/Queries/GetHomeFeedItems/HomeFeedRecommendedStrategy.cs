using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Shared.Dtos.Home;

namespace K7.Server.Application.Features.Home.Queries.GetHomeFeedItems;

internal enum HomeFeedRecommendationKind
{
    RecommendedForYou,
    BecauseYouWatched,
    BecauseYouLike,
    PopularOnServer,
    TrendingWorldwide
}

/// <summary>
/// Serves the rows whose content comes from the recommendation service: the ids arrive already
/// ranked, filtered and paged, and this only loads and maps them in that order.
/// </summary>
internal sealed class HomeFeedRecommendedStrategy(
    IApplicationDbContext context,
    IHomeRecommendationService homeRecommendationService)
{
    public async Task<PaginatedList<HomeFeedItemDto>> HandleAsync(
        HomeFeedRecommendationKind kind,
        GetHomeFeedItemsQuery request,
        Guid? userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return new PaginatedList<HomeFeedItemDto>([], 0, request.PageNumber, request.PageSize);

        var recommendedIds = kind switch
        {
            HomeFeedRecommendationKind.BecauseYouWatched => await homeRecommendationService.GetBecauseYouWatchedMediaIdsAsync(
                userId.Value, request.LibraryIds, request.MediaTypes, request.PageNumber, request.PageSize, cancellationToken),
            HomeFeedRecommendationKind.BecauseYouLike => await homeRecommendationService.GetBecauseYouLikeMediaIdsAsync(
                userId.Value, request.LibraryIds, request.MediaTypes, request.PageNumber, request.PageSize, cancellationToken),
            HomeFeedRecommendationKind.PopularOnServer => await homeRecommendationService.GetPopularOnServerMediaIdsAsync(
                userId.Value, request.LibraryIds, request.MediaTypes, request.PageNumber, request.PageSize, cancellationToken),
            HomeFeedRecommendationKind.TrendingWorldwide => await homeRecommendationService.GetTrendingWorldwideMediaIdsAsync(
                userId.Value, request.LibraryIds, request.MediaTypes, request.PageNumber, request.PageSize, cancellationToken),
            _ => await homeRecommendationService.GetRecommendedMediaIdsAsync(
                userId.Value, request.LibraryIds, request.MediaTypes, request.PageNumber, request.PageSize, cancellationToken)
        };

        if (recommendedIds.Count == 0)
            return new PaginatedList<HomeFeedItemDto>([], 0, request.PageNumber, request.PageSize);

        var itemsQuery = MediaAccessFilter.ExcludeUnavailablePeers(
            context,
            context.Medias.AsNoTracking().Where(m => recommendedIds.Contains(m.Id)));

        var items = await itemsQuery
            .Include(x => x.Pictures)
            .Include(x => x.Ratings)
            .Include(x => x.MetadataTags).ThenInclude(mt => mt.MetadataTag)
            .Include(x => ((MusicAlbum)x).Artist)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        await HomeFeedUserWatchState.ApplyAsync(context, items, userId.Value, sharedProfileId, cancellationToken);

        var itemsById = items.ToDictionary(i => i.Id);
        var orderedItems = recommendedIds
            .Select(id => itemsById.GetValueOrDefault(id))
            .Where(i => i is not null)
            .Cast<BaseMedia>()
            .ToList();

        var pictureSizes = await HomeFeedQueryFilters.GetPictureSizesAsync(context, orderedItems, cancellationToken);
        var feedItems = orderedItems.Select(i => HomeFeedItemMapper.MapTopLevelItem(i, request.Detailed == true, pictureSizes)).ToList();
        await HomeFeedSerieWatchState.ApplyAsync(context, feedItems, userId.Value, sharedProfileId, cancellationToken);
        return new PaginatedList<HomeFeedItemDto>(feedItems, feedItems.Count, request.PageNumber, request.PageSize);
    }
}
