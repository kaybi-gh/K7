using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryRows;

/// <summary>The carousels of the Discover page of the signed-in account.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetDiscoveryRowsQuery : IRequest<IReadOnlyList<DiscoveryRowDto>>;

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
        var movies = access.CanDiscover(MediaType.Movie);
        var series = access.CanDiscover(MediaType.Serie);
        if (!movies && !series)
            throw new ForbiddenAccessException();

        var preferences = await preferencesService.GetEffectiveAsync(userId, cancellationToken);
        var rows = await rowsService.GetRowsAsync(
            userId, currentUser.SharedProfileId, access.AgeGate, preferences, cancellationToken);
        if (movies && series)
            return rows;

        // One of the two kinds is switched off: its titles leave the rows, and a row left empty goes.
        return rows
            .Select(row => row with { Items = [.. row.Items.Where(item => access.CanDiscover(item.MediaType))] })
            .Where(row => row.Items.Count > 0)
            .ToList();
    }
}
