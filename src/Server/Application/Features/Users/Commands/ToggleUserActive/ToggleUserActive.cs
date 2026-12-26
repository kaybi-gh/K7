using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.Features.Users.Commands.ToggleUserActive;

[Authorize(Roles = Roles.Administrator)]
public record ToggleUserActiveCommand : IRequest
{
    public required Guid Id { get; init; }
    public required bool IsActive { get; init; }
}

public class ToggleUserActiveCommandHandler : IRequestHandler<ToggleUserActiveCommand>
{
    private readonly IApplicationDbContext _context;
    private readonly IUser _user;
    private readonly IUserSessionService _sessions;

    public ToggleUserActiveCommandHandler(
        IApplicationDbContext context,
        IUser user,
        IUserSessionService sessions)
    {
        _context = context;
        _user = user;
        _sessions = sessions;
    }

    public async Task Handle(ToggleUserActiveCommand request, CancellationToken cancellationToken)
    {
        var domainUser = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken);

        Guard.Against.NotFound(request.Id, domainUser);

        if (domainUser.IdentityUserId == _user.IdentityId)
            throw new ValidationException(
            [
                new ValidationFailure("Id", "Cannot deactivate your own account.")
            ]);

        domainUser.IsActive = request.IsActive;

        // Also reopens an account its owner closed: the administration has no other switch for it.
        if (request.IsActive)
            domainUser.DeletedAt = null;

        await _context.SaveChangesAsync(cancellationToken);

        if (!request.IsActive && domainUser.IdentityUserId is not null)
        {
            await _sessions.RevokeUserSessionsAsync(
                domainUser.IdentityUserId,
                keepAuthorizationId: null,
                refreshCallerCookie: false,
                cancellationToken);
        }
    }
}
