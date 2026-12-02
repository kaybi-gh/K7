using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Users.Commands.UnlockUser;

[Authorize(Roles = Roles.Administrator)]
public record UnlockUserCommand : IRequest
{
    public required Guid UserId { get; init; }
}

public class UnlockUserCommandHandler(IApplicationDbContext context, IIdentityService identityService)
    : IRequestHandler<UnlockUserCommand>
{
    public async Task Handle(UnlockUserCommand request, CancellationToken cancellationToken)
    {
        var user = await context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.UserId, cancellationToken);

        Guard.Against.NotFound(request.UserId, user);

        if (user.IdentityUserId is null)
            throw new InvalidOperationException("User has no identity account.");

        await identityService.UnlockAsync(user.IdentityUserId, cancellationToken);
    }
}
