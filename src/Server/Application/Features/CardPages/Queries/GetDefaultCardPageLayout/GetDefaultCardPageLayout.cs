using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Queries.GetDefaultCardPageLayout;

/// <summary>The arrangement of the server, or null while an administrator set none.</summary>
[Authorize(Roles = Roles.Administrator)]
public record GetDefaultCardPageLayoutQuery(CardPage Page) : IRequest<CardPageLayoutDto?>;

public class GetDefaultCardPageLayoutQueryHandler(IServerSettingsService serverSettingsService)
    : IRequestHandler<GetDefaultCardPageLayoutQuery, CardPageLayoutDto?>
{
    public async Task<CardPageLayoutDto?> Handle(GetDefaultCardPageLayoutQuery request, CancellationToken cancellationToken) =>
        CardPageLayouts.Parse(await serverSettingsService.GetAsync(CardPageLayouts.ServerKey(request.Page), cancellationToken));
}
