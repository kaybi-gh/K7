using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Home;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Home.Queries.GetEffectiveHomeLayout;

public record GetEffectiveHomeLayoutQuery : IRequest<HomeLayoutDto>;

public class GetEffectiveHomeLayoutQueryHandler(
    IUserSettingsService userSettingsService,
    ISharedProfileSettingsService sharedProfileSettingsService,
    IServerSettingsService serverSettingsService,
    IApplicationDbContext context,
    IHomeLayoutMaintenanceService homeLayoutMaintenanceService,
    IHomeRecommendationService homeRecommendationService,
    IUser currentUser)
    : IRequestHandler<GetEffectiveHomeLayoutQuery, HomeLayoutDto>
{
    public async Task<HomeLayoutDto> Handle(GetEffectiveHomeLayoutQuery request, CancellationToken cancellationToken)
    {
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);

        if (sharedProfileId is { } profileId)
        {
            var profileJson = await sharedProfileSettingsService.GetAsync(
                profileId, UserSettingKeys.HomeLayout, cancellationToken);
            if (profileJson is not null)
            {
                var layout = JsonSerializer.Deserialize<HomeLayoutDto>(profileJson);
                if (layout is not null)
                    return await homeLayoutMaintenanceService.SanitizeAsync(layout, cancellationToken);
            }
        }
        else if (currentUser.Id is { } userId)
        {
            var userJson = await userSettingsService.GetAsync(userId, UserSettingKeys.HomeLayout, cancellationToken);
            if (userJson is not null)
            {
                var layout = JsonSerializer.Deserialize<HomeLayoutDto>(userJson);
                if (layout is not null)
                    return await homeLayoutMaintenanceService.SanitizeAsync(layout, cancellationToken);
            }
        }

        var serverJson = await serverSettingsService.GetAsync(ServerSettingKeys.HomeLayout, cancellationToken);
        if (serverJson is not null)
        {
            var layout = JsonSerializer.Deserialize<HomeLayoutDto>(serverJson);
            if (layout is not null)
                return await homeLayoutMaintenanceService.SanitizeAsync(layout, cancellationToken);
        }

        return await BuildDynamicDefaultAsync(
            sharedProfileId.HasValue ? null : currentUser.Id,
            cancellationToken);
    }

    private async Task<HomeLayoutDto> BuildDynamicDefaultAsync(Guid? userId, CancellationToken cancellationToken)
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

        if (userId.HasValue)
        {
            var becauseYouWatchedTitle = await homeRecommendationService.GetBecauseYouWatchedTitleAsync(userId.Value, cancellationToken);
            if (becauseYouWatchedTitle is not null)
            {
                rows.Add(new HomeRowConfigDto
                {
                    Id = new Guid("00000000-0000-0000-0000-000000000003"),
                    Title = HomeLayoutRowTitles.BecauseYouWatched(becauseYouWatchedTitle),
                    DisplayType = HomeRowDisplayType.Carousel,
                    ContinueWatching = false,
                    OrderBy = [MediaOrderingOption.BecauseYouWatched],
                    PageSize = PagingDefaults.DefaultPageSize,
                    IsVisible = true,
                    Order = order++
                });
            }

            var becauseYouLikeGenre = await homeRecommendationService.GetBecauseYouLikeGenreAsync(userId.Value, cancellationToken);
            if (becauseYouLikeGenre is not null)
            {
                rows.Add(new HomeRowConfigDto
                {
                    Id = new Guid("00000000-0000-0000-0000-000000000004"),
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
