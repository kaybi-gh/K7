using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Queries.GetEffectiveCardPageLayout;

/// <summary>The arrangement of the account, else the one of the server, else none.</summary>
public record GetEffectiveCardPageLayoutQuery(CardPage Page) : IRequest<CardPageLayoutDto>;

public class GetEffectiveCardPageLayoutQueryHandler(
    IUserSettingsService userSettingsService,
    IServerSettingsService serverSettingsService,
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser currentUser)
    : IRequestHandler<GetEffectiveCardPageLayoutQuery, CardPageLayoutDto>
{
    public async Task<CardPageLayoutDto> Handle(GetEffectiveCardPageLayoutQuery request, CancellationToken cancellationToken)
    {
        var own = currentUser.Id is { } userId
            ? CardPageLayouts.Parse(await userSettingsService.GetAsync(userId, CardPageLayouts.UserKey(request.Page), cancellationToken))
            : null;
        var layout = own
            ?? CardPageLayouts.Parse(await serverSettingsService.GetAsync(CardPageLayouts.ServerKey(request.Page), cancellationToken))
            ?? new CardPageLayoutDto();

        return await CardPageLayouts.SanitizeAsync(context, identityService, layout, currentUser.Id, cancellationToken);
    }
}
