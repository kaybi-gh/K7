using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryRows;

/// <summary>
/// The carousels of the Discover page of the signed-in account, for one tab: movies
/// (<see cref="MediaType.Movie"/>) or series (<see cref="MediaType.Serie"/>).
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetDiscoveryRowsQuery(MediaType MediaType) : IRequest<IReadOnlyList<DiscoveryRowDto>>;

public class GetDiscoveryRowsQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    DiscoveryRowsService rowsService,
    DiscoveryPreferencesService preferencesService)
    : IRequestHandler<GetDiscoveryRowsQuery, IReadOnlyList<DiscoveryRowDto>>
{
    public async Task<IReadOnlyList<DiscoveryRowDto>> Handle(GetDiscoveryRowsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanDiscover(request.MediaType))
            throw new ForbiddenAccessException();

        var preferences = await preferencesService.GetEffectiveAsync(userId, cancellationToken);
        return await rowsService.GetRowsAsync(
            userId, currentUser.SharedProfileId, access.AgeGate, request.MediaType, preferences, cancellationToken);
    }
}
