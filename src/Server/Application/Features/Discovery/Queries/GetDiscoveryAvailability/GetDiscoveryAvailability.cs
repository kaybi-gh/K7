using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;

/// <summary>What the signed-in account may use. Everything is off for a guest.</summary>
public record GetDiscoveryAvailabilityQuery : IRequest<DiscoveryAvailabilityDto>;

public class GetDiscoveryAvailabilityQueryHandler(IDiscoveryAccessService accessService)
    : IRequestHandler<GetDiscoveryAvailabilityQuery, DiscoveryAvailabilityDto>
{
    public async Task<DiscoveryAvailabilityDto> Handle(GetDiscoveryAvailabilityQuery request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(cancellationToken);
        return new DiscoveryAvailabilityDto
        {
            WatchlistEnabled = access.Watchlist,
            DiscoverEnabled = access.Discover,
            RequestsEnabled = access.Requests,
            IssuesEnabled = access.Issues,
            MovieDiscoverEnabled = access.CanDiscover(MediaType.Movie),
            SerieDiscoverEnabled = access.CanDiscover(MediaType.Serie),
            MusicDiscoverEnabled = access.CanDiscover(MediaType.MusicAlbum)
        };
    }
}
