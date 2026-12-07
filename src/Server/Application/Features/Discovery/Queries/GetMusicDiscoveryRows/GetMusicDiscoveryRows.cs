using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetMusicDiscoveryRows;

/// <summary>
/// The music carousels of the Discover page of the signed-in account. They are asked apart
/// from the others: their sources are slower, and the page shows the movies and the series
/// without waiting for them.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMusicDiscoveryRowsQuery : IRequest<IReadOnlyList<DiscoveryRowDto>>;

public class GetMusicDiscoveryRowsQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    MusicDiscoveryRowsService rowsService,
    DiscoveryPreferencesService preferencesService)
    : IRequestHandler<GetMusicDiscoveryRowsQuery, IReadOnlyList<DiscoveryRowDto>>
{
    public async Task<IReadOnlyList<DiscoveryRowDto>> Handle(GetMusicDiscoveryRowsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanDiscover(MediaType.MusicAlbum))
            throw new ForbiddenAccessException();

        var preferences = await preferencesService.GetEffectiveAsync(userId, cancellationToken);
        return await rowsService.GetRowsAsync(
            userId, currentUser.SharedProfileId, access.AgeGate, preferences, cancellationToken);
    }
}
