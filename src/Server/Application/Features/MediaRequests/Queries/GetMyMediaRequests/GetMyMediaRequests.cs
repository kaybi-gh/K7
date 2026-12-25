using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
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
    IUser currentUser,
    IDiscoverySettingsService settingsService,
    MediaRequestReader requestReader)
    : IRequestHandler<GetMyMediaRequestsQuery, IReadOnlyList<MediaRequestDto>>
{
    private const int MaxItems = 500;

    public async Task<IReadOnlyList<MediaRequestDto>> Handle(GetMyMediaRequestsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return [];

        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            return [];

        var requests = await requestReader.Listed()
            .Where(r => r.UserId == userId || r.Participants.Any(p => p.UserId == userId))
            .OrderByDescending(r => r.RequestedAt)
            .Take(MaxItems)
            .ToListAsync(cancellationToken);
        var result = await requestReader.ToOwnDtosAsync(requests, userId, currentUser.SharedProfileId, cancellationToken);

        return result.OrderByDescending(r => r.Created).ToList();
    }
}
