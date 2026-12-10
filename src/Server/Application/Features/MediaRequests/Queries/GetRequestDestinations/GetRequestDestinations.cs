using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetRequestDestinations;

/// <summary>
/// Every library of the server with where its requests go, and the services without their
/// keys, for the destination settings of the administrator.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetRequestDestinationsQuery : IRequest<AdminRequestDestinationsDto>;

public class GetRequestDestinationsQueryHandler(IApplicationDbContext context, IDiscoverySettingsService settingsService)
    : IRequestHandler<GetRequestDestinationsQuery, AdminRequestDestinationsDto>
{
    public async Task<AdminRequestDestinationsDto> Handle(GetRequestDestinationsQuery request, CancellationToken cancellationToken)
    {
        var libraries = await context.Libraries
            .AsNoTracking()
            .OrderBy(l => l.Title)
            .Select(l => new { l.Id, l.Title, l.MediaType, l.PeerServerId })
            .ToListAsync(cancellationToken);
        var destinations = (await context.LibraryRequestDestinations.AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(d => d.LibraryId);
        var settings = DiscoverySettingsService.WithoutKeys(await settingsService.GetAsync(cancellationToken));

        return new AdminRequestDestinationsDto
        {
            Libraries = libraries
                .Select(l => new AdminDestinationLibraryDto
                {
                    LibraryId = l.Id,
                    Title = l.Title,
                    MediaType = l.MediaType,
                    IsFederated = l.PeerServerId is not null,
                    Destination = destinations.TryGetValue(l.Id, out var destination) ? destination.ToDto() : null
                })
                .ToList(),
            Services = settings.Services
        };
    }
}
