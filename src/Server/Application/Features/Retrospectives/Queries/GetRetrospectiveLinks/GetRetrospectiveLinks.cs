using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveLinks;

/// <summary>
/// The public retrospective links of the signed-in user, or of every user for an administrator
/// (<see cref="AllUsers"/>). Listed even while retrospectives are off, so that they can be closed.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetRetrospectiveLinksQuery(bool AllUsers = false) : IRequest<IReadOnlyList<RetrospectiveLinkDto>>;

public class GetRetrospectiveLinksQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    TimeProvider timeProvider)
    : IRequestHandler<GetRetrospectiveLinksQuery, IReadOnlyList<RetrospectiveLinkDto>>
{
    public async Task<IReadOnlyList<RetrospectiveLinkDto>> Handle(
        GetRetrospectiveLinksQuery request,
        CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is not { } id || string.IsNullOrEmpty(currentUser.IdentityId))
            throw new UnauthorizedAccessException();

        if (request.AllUsers
            && !currentUser.IsInRole(Roles.Administrator)
            && !await identityService.IsInRoleAsync(currentUser.IdentityId, Roles.Administrator))
            throw new ForbiddenAccessException();

        var links = await context.RetrospectiveLinks
            .AsNoTracking()
            .Where(l => request.AllUsers || l.UserId == id)
            .Select(l => new
            {
                Link = l,
                OwnerDisplayName = l.User.DisplayName
            })
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        return links
            .OrderByDescending(x => x.Link.Created)
            .Select(x => new RetrospectiveLinkDto
            {
                Id = x.Link.Id,
                From = x.Link.PeriodFrom,
                To = x.Link.PeriodTo,
                TimeZoneId = x.Link.TimeZoneId,
                Created = x.Link.Created,
                ExpiresAt = x.Link.ExpiresAt,
                Status = x.Link.GetStatus(now),
                AccessCount = x.Link.AccessCount,
                LastAccessedAt = x.Link.LastAccessedAt,
                OwnerId = request.AllUsers ? x.Link.UserId : null,
                OwnerDisplayName = request.AllUsers ? x.OwnerDisplayName : null
            })
            .ToList();
    }
}
