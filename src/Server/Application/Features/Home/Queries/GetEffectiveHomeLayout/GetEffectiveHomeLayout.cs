using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Home.Services;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Home;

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

        return await DefaultHomeLayout.BuildAsync(
            context,
            homeRecommendationService,
            sharedProfileId.HasValue ? null : currentUser.Id,
            cancellationToken);
    }
}
