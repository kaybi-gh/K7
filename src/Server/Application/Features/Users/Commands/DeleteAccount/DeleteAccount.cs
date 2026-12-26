using FluentValidation.Results;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.Features.Users.Commands.DeleteAccount;

public record DeleteAccountCommand : IRequest
{
    public string? CurrentPassword { get; init; }
}

public class DeleteAccountCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    IUserSessionService sessions) : IRequestHandler<DeleteAccountCommand>
{
    public async Task Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        Guard.Against.Null(currentUser.Id);
        Guard.Against.NullOrEmpty(currentUser.IdentityId);

        var user = await context.Users
            .FirstOrDefaultAsync(u => u.Id == currentUser.Id, cancellationToken);

        Guard.Against.NotFound(currentUser.Id.Value, user);

        // Block guest account deletion. User.Role is not loaded from the database.
        if (await identityService.IsInRoleAsync(currentUser.IdentityId, Roles.Guest))
            throw new ForbiddenAccessException();

        // Required when the account has one. External sign-in accounts may have none.
        if (user.IdentityUserId is not null && await identityService.HasPasswordAsync(user.IdentityUserId))
        {
            if (string.IsNullOrEmpty(request.CurrentPassword))
                throw new ValidationException([new ValidationFailure("CurrentPassword", "Current password is required.")]);

            if (!await identityService.VerifyPasswordAsync(user.IdentityUserId, request.CurrentPassword))
                throw new ValidationException([new ValidationFailure("CurrentPassword", "Current password is incorrect.")]);
        }

        user.DeletedAt = DateTimeOffset.UtcNow;
        user.IsActive = false;

        await context.SaveChangesAsync(cancellationToken);

        if (user.IdentityUserId is not null)
        {
            await sessions.RevokeUserSessionsAsync(
                user.IdentityUserId,
                keepAuthorizationId: null,
                refreshCallerCookie: false,
                cancellationToken);
        }
    }
}
