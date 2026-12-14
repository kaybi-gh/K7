using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;

/// <summary>
/// What the signed-in account may use, and where it stands against its quotas (the reminder of
/// the Discover page). Everything is off for a guest.
/// </summary>
public record GetDiscoveryAvailabilityQuery : IRequest<DiscoveryAvailabilityDto>;

public class GetDiscoveryAvailabilityQueryHandler(
    IDiscoveryAccessService accessService,
    IUser currentUser,
    MediaRequestPolicyService policyService,
    MediaRequestQuotaService quotaService)
    : IRequestHandler<GetDiscoveryAvailabilityQuery, DiscoveryAvailabilityDto>
{
    private static readonly MediaType[] _quotaKinds = [MediaType.Movie, MediaType.Serie, MediaType.MusicAlbum, MediaType.MusicArtist];

    public async Task<DiscoveryAvailabilityDto> Handle(GetDiscoveryAvailabilityQuery request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(cancellationToken);
        return new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = access.Discover,
            DiscoverAllowed = access.DiscoverAllowed,
            AllowedDiscoverKinds = access.AllowedDiscoverRights,
            DefaultDiscoverKinds = access.DefaultDiscoverRights,
            Visibility = access.Visibility,
            RequestsEnabled = access.Requests,
            IssuesEnabled = access.Issues,
            MovieDiscoverEnabled = access.CanDiscover(MediaType.Movie),
            SerieDiscoverEnabled = access.CanDiscover(MediaType.Serie),
            MusicDiscoverEnabled = access.CanDiscover(MediaType.MusicAlbum),
            Quotas = await QuotasAsync(access, cancellationToken)
        };
    }

    // Only the kinds the account may ask for from Discover, with a right that uses them: an
    // administrator has no limit, and nothing is asked with requests off.
    private async Task<IReadOnlyList<MediaRequestQuotaStatusDto>> QuotasAsync(DiscoveryAccess access, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId || access.IsAdministrator || !access.Requests)
            return [];

        var kinds = new List<MediaType>();
        foreach (var kind in _quotaKinds.Where(access.CanStartRequest))
        {
            if (MediaRequestRights.AllowsAny(kind, await policyService.GetRightsAsync(userId, kind, access, cancellationToken)))
                kinds.Add(kind);
        }

        return kinds.Count == 0 ? [] : await quotaService.GetStatusesAsync(userId, kinds, access, cancellationToken);
    }
}
