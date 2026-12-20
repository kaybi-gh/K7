using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequests;

/// <summary>
/// The requests of the user, latest first: the ones it made and the ones it added its voice to,
/// each read as its own. A request for an artist shows as one line, with how
/// many of its albums arrived: the albums it brought are not listed. Nothing is listed while
/// requests are switched off: they are kept, and come back when requests are on again.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyMediaRequestsQuery : IRequest<IReadOnlyList<MediaRequestDto>>;

public class GetMyMediaRequestsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    ExternalTitleStateResolver stateResolver,
    IDiscoverySettingsService settingsService,
    AccountNameResolver accountNames)
    : IRequestHandler<GetMyMediaRequestsQuery, IReadOnlyList<MediaRequestDto>>
{
    private const int MaxItems = 500;

    public async Task<IReadOnlyList<MediaRequestDto>> Handle(GetMyMediaRequestsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return [];

        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            return [];

        var requests = await context.MediaRequests
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.DestinationLibrary)
            .Include(r => r.Participants)
            .Include(r => r.PosterPicture)
            .Where(r => (r.UserId == userId || r.Participants.Any(p => p.UserId == userId)) && r.ParentRequestId == null)
            .OrderByDescending(r => r.RequestedAt)
            .Take(MaxItems)
            .ToListAsync(cancellationToken);
        var albums = await context.CountAlbumsAsync(
            requests.Where(r => r.MediaType == MediaType.MusicArtist).Select(r => r.Id).ToList(), cancellationToken);
        var names = await accountNames.ResolveAsync(requests.SelectMany(AccountNameResolver.AccountsOf), cancellationToken);

        var result = new List<MediaRequestDto>(requests.Count);
        foreach (var group in requests.GroupBy(r => r.ProviderName))
        {
            var keys = group.Select(r => new ExternalTitleKey(r.MediaType, r.ExternalId)).ToList();
            var states = await stateResolver.ResolveAsync(group.Key, keys, userId, currentUser.SharedProfileId, cancellationToken);
            foreach (var mediaRequest in group)
            {
                var key = new ExternalTitleKey(mediaRequest.MediaType, mediaRequest.ExternalId);
                // The answer of the service is for the page of the administrators.
                result.Add(mediaRequest
                    .ToDto(
                        names,
                        states.GetAccessibleMediaId(key),
                        states.IsInCatalog(key),
                        albums: albums.GetValueOrDefault(mediaRequest.Id))
                    .WithoutFailureDetail()
                    .ForViewer(userId, isAdministrator: false));
            }
        }

        return result.OrderByDescending(r => r.Created).ToList();
    }
}
