using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoverySettings;

[Authorize(Roles = Roles.Administrator)]
public record GetDiscoverySettingsQuery : IRequest<DiscoverySettingsDto>;

public class GetDiscoverySettingsQueryHandler(IDiscoverySettingsService settingsService)
    : IRequestHandler<GetDiscoverySettingsQuery, DiscoverySettingsDto>
{
    public Task<DiscoverySettingsDto> Handle(GetDiscoverySettingsQuery request, CancellationToken cancellationToken) =>
        settingsService.GetAsync(cancellationToken);
}
