using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetDestinationProfiles;

/// <summary>
/// The quality profiles a requester may choose for a library: the ones the service of its
/// destination lists. Refused (403) without <see cref="MediaRequestRights.ProfileChoice"/> or
/// while requests (or the requests of that kind) are off;
/// 404 for a library that is not linked or that is hidden from the account (an administrator
/// sees every linked library, to change the one of a request when approving it).
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetDestinationProfilesQuery(Guid LibraryId) : IRequest<DestinationProfilesDto>;

public class GetDestinationProfilesQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    IDiscoverySettingsService settingsService,
    MediaRequestPolicyService policyService,
    RequestDestinationService destinations)
    : IRequestHandler<GetDestinationProfilesQuery, DestinationProfilesDto>
{
    public async Task<DestinationProfilesDto> Handle(GetDestinationProfilesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Requests || !await policyService.MayChooseProfileAsync(userId, access, cancellationToken))
            throw new ForbiddenAccessException();

        var destination = await context.LibraryRequestDestinations
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.LibraryId == request.LibraryId, cancellationToken);

        // A kind whose requests are off has nothing to choose.
        if (destination is not null && !access.CanRequest(LibraryDestinationRules.MediaTypeOf(destination.MediaType)))
            throw new ForbiddenAccessException();
        // An administrator deciding on a request is not held by what it hides from itself.
        var hidden = !access.IsAdministrator && await context.UserLibraryExclusions
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.LibraryId == request.LibraryId && (e.IsAdminExcluded || e.IsSelfExcluded), cancellationToken);
        if (destination is null || hidden)
            throw new NotFoundException(request.LibraryId.ToString(), nameof(K7.Server.Domain.Entities.Discovery.LibraryRequestDestination));

        var read = await destinations.ReadProfilesAsync(destination, (await settingsService.GetAsync(cancellationToken)).Services, cancellationToken);
        return new DestinationProfilesDto
        {
            Success = read is not null,
            Profiles = read ?? [],
            DefaultProfileId = destination.QualityProfileId
        };
    }
}
