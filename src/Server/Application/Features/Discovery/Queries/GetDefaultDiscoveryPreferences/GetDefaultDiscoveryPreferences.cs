using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDefaultDiscoveryPreferences;

/// <summary>The rows of the Discover page an account sees when it chose nothing.</summary>
[Authorize(Roles = Roles.Administrator)]
public record GetDefaultDiscoveryPreferencesQuery : IRequest<DiscoveryPreferencesDto>;

public class GetDefaultDiscoveryPreferencesQueryHandler(DiscoveryPreferencesService preferencesService)
    : IRequestHandler<GetDefaultDiscoveryPreferencesQuery, DiscoveryPreferencesDto>
{
    public async Task<DiscoveryPreferencesDto> Handle(GetDefaultDiscoveryPreferencesQuery request, CancellationToken cancellationToken)
    {
        return await preferencesService.GetDefaultAsync(cancellationToken);
    }
}
