using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Retrospectives;

namespace K7.Server.Application.Features.Retrospectives.Commands.RevokeRetrospectiveLink;

/// <summary>
/// Closes a public retrospective link for good. A user closes their own, an administrator any.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record RevokeRetrospectiveLinkCommand(Guid LinkId) : IRequest;

public class RevokeRetrospectiveLinkCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    TimeProvider timeProvider)
    : IRequestHandler<RevokeRetrospectiveLinkCommand>
{
    public async Task Handle(RevokeRetrospectiveLinkCommand request, CancellationToken cancellationToken)
    {
        // No feature check: a link must stay closable after retrospectives were turned off.
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is not { } id || string.IsNullOrEmpty(currentUser.IdentityId))
            throw new UnauthorizedAccessException();

        var isAdmin = currentUser.IsInRole(Roles.Administrator)
            || await identityService.IsInRoleAsync(currentUser.IdentityId, Roles.Administrator);

        var link = await context.RetrospectiveLinks
            .FirstOrDefaultAsync(l => l.Id == request.LinkId, cancellationToken);

        if (link is null || (!isAdmin && link.UserId != id))
            throw new NotFoundException(request.LinkId.ToString(), nameof(RetrospectiveLink));

        link.RevokedAt ??= timeProvider.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken);
    }
}
