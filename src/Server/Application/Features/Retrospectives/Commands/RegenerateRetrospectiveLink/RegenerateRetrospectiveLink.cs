using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Commands.RegenerateRetrospectiveLink;

/// <summary>
/// Gives a public retrospective link a new token: the address handed out before stops
/// working. The server only keeps a hash, so this is how a lost link is read again.
/// A user renews their own, an administrator any.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record RegenerateRetrospectiveLinkCommand(Guid LinkId) : IRequest<RetrospectiveLinkCreatedDto>;

public class RegenerateRetrospectiveLinkCommandHandler(
    IApplicationDbContext context,
    IRetrospectivePolicy policy)
    : IRequestHandler<RegenerateRetrospectiveLinkCommand, RetrospectiveLinkCreatedDto>
{
    public async Task<RetrospectiveLinkCreatedDto> Handle(
        RegenerateRetrospectiveLinkCommand request,
        CancellationToken cancellationToken)
    {
        var actor = await policy.RequireActorAsync(cancellationToken);
        if (!await policy.ArePublicLinksEnabledAsync(cancellationToken))
            throw new UnprocessableEntityException("Public retrospective links are disabled on this server.");

        var link = await context.RetrospectiveLinks
            .FirstOrDefaultAsync(l => l.Id == request.LinkId, cancellationToken);

        if (link is null || (!actor.IsAdmin && link.UserId != actor.UserId))
            throw new NotFoundException(request.LinkId.ToString(), nameof(RetrospectiveLink));

        if (link.RevokedAt is not null)
            throw new UnprocessableEntityException("A revoked link cannot be renewed.");

        var token = ShareTokenHelper.Generate();
        link.TokenHash = ShareTokenHelper.Hash(token);
        await context.SaveChangesAsync(cancellationToken);

        return new RetrospectiveLinkCreatedDto { Id = link.Id, Token = token };
    }
}
