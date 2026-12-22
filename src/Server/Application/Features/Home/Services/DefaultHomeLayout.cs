using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Home;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Home.Services;

/// <summary>The home of the accounts that set up none, on a server that has none either.</summary>
internal static class DefaultHomeLayout
{
    public static readonly Guid BecauseYouWatchedId = new("00000000-0000-0000-0000-000000000003");
    public static readonly Guid BecauseYouLikeId = new("00000000-0000-0000-0000-000000000004");

    /// <param name="recommendations">Null leaves out the rows that follow what the account watched.</param>
    public static async Task<HomeLayoutDto> BuildAsync(
        IApplicationDbContext context,
        IHomeRecommendationService? recommendations,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var groups = await context.LibraryGroups
            .AsNoTracking()
            .Where(g => g.Libraries.Any(l => !context.UserLibraryExclusions.Any(e =>
                e.LibraryId == l.Id &&
                e.UserId == (userId ?? Guid.Empty) &&
                (e.IsAdminExcluded || e.IsSelfExcluded))))
            .OrderBy(g => g.Title)
            .Select(g => new { g.Id, g.Title, g.MediaType })
            .ToListAsync(cancellationToken);

        // Posters and album covers do not sit well in one row: recommendations come as a video
        // row and a music row, each only when the user has libraries of that kind.
        var hasMusic = groups.Any(g => g.MediaType == LibraryMediaType.Music);
        var hasVideo = groups.Any(g => g.MediaType != LibraryMediaType.Music) || !hasMusic;

        var rows = new List<HomeRowConfigDto>
        {
            new()
            {
                Id = new Guid("00000000-0000-0000-0000-000000000001"),
                Title = HomeLayoutRowTitles.ContinueWatching,
                DisplayType = HomeRowDisplayType.Carousel,
                ContinueWatching = true,
                OrderBy = [MediaOrderingOption.LastInteractedDesc],
                PageSize = PagingDefaults.DefaultPageSize,
                IsVisible = true,
                Order = 0
            }
        };

        var order = 1;

        if (hasVideo)
        {
            rows.Add(new HomeRowConfigDto
            {
                Id = new Guid("00000000-0000-0000-0000-000000000002"),
                Title = HomeLayoutRowTitles.RecommendedVideo,
                DisplayType = HomeRowDisplayType.Carousel,
                ContinueWatching = false,
                MediaTypes = [MediaType.Movie, MediaType.Serie],
                OrderBy = [MediaOrderingOption.RecommendedForYou],
                PageSize = PagingDefaults.DefaultPageSize,
                IsVisible = true,
                Order = order++
            });
        }

        if (hasMusic)
        {
            rows.Add(new HomeRowConfigDto
            {
                Id = new Guid("00000000-0000-0000-0000-000000000007"),
                Title = HomeLayoutRowTitles.RecommendedMusic,
                DisplayType = HomeRowDisplayType.Carousel,
                ContinueWatching = false,
                MediaTypes = [MediaType.MusicAlbum],
                OrderBy = [MediaOrderingOption.RecommendedForYou],
                PageSize = PagingDefaults.DefaultPageSize,
                IsVisible = true,
                Order = order++
            });
        }

        if (userId.HasValue && recommendations is not null)
        {
            var becauseYouWatchedTitle = await recommendations.GetBecauseYouWatchedTitleAsync(userId.Value, cancellationToken);
            if (becauseYouWatchedTitle is not null)
            {
                rows.Add(new HomeRowConfigDto
                {
                    Id = BecauseYouWatchedId,
                    Title = HomeLayoutRowTitles.BecauseYouWatched(becauseYouWatchedTitle),
                    DisplayType = HomeRowDisplayType.Carousel,
                    ContinueWatching = false,
                    OrderBy = [MediaOrderingOption.BecauseYouWatched],
                    PageSize = PagingDefaults.DefaultPageSize,
                    IsVisible = true,
                    Order = order++
                });
            }

            var becauseYouLikeGenre = await recommendations.GetBecauseYouLikeGenreAsync(userId.Value, cancellationToken);
            if (becauseYouLikeGenre is not null)
            {
                rows.Add(new HomeRowConfigDto
                {
                    Id = BecauseYouLikeId,
                    Title = HomeLayoutRowTitles.BecauseYouLike(becauseYouLikeGenre),
                    DisplayType = HomeRowDisplayType.Carousel,
                    ContinueWatching = false,
                    OrderBy = [MediaOrderingOption.BecauseYouLike],
                    PageSize = PagingDefaults.DefaultPageSize,
                    IsVisible = true,
                    Order = order++
                });
            }
        }

        foreach (var group in groups)
        {
            rows.Add(new HomeRowConfigDto
            {
                Id = group.Id,
                Title = HomeLayoutRowTitles.NewlyAddedIn(group.Title),
                DisplayType = HomeRowDisplayType.Carousel,
                ContinueWatching = false,
                LibraryGroupIds = [group.Id],
                OrderBy = [MediaOrderingOption.CreatedDesc],
                PageSize = PagingDefaults.ItemsPageSize,
                IsVisible = true,
                Order = order++
            });
        }

        return new HomeLayoutDto { Rows = rows };
    }
}
