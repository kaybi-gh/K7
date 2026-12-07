using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryPreferences;

/// <summary>The rows of the Discover page the signed-in account sees: its own choice, or the default of the server.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetDiscoveryPreferencesQuery : IRequest<DiscoveryPreferencesDto>;

public class GetDiscoveryPreferencesQueryHandler(IUser currentUser, DiscoveryPreferencesService preferencesService)
    : IRequestHandler<GetDiscoveryPreferencesQuery, DiscoveryPreferencesDto>
{
    public async Task<DiscoveryPreferencesDto> Handle(GetDiscoveryPreferencesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        return await preferencesService.GetEffectiveAsync(userId, cancellationToken);
    }
}
