using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Devices;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Users.Commands.RevokeUserSessions;

public record RevokeUserSessionsCommand : IRequest
{
    public required Guid UserId { get; init; }
    public Guid? KeepDeviceId { get; init; }
}

public class RevokeUserSessionsCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    IDeviceSessionBinder sessionBinder,
    IUserSessionService sessions) : IRequestHandler<RevokeUserSessionsCommand>
{
    public async Task Handle(RevokeUserSessionsCommand request, CancellationToken cancellationToken)
    {
        var callerId = await currentUser.GetIdAsync(cancellationToken);
        var isSelf = callerId == request.UserId;
        if (!isSelf && !await DeviceCallerAccess.CallerIsAdministratorAsync(currentUser, identityService, cancellationToken))
            throw new ForbiddenAccessException();

        var user = await context.Users
            .FirstOrDefaultAsync(candidate => candidate.Id == request.UserId, cancellationToken);

        Guard.Against.NotFound(request.UserId, user);

        if (user.IdentityUserId is null)
            return;

        var keepAuthorizationId = isSelf
            ? await sessionBinder.GetBindableAuthorizationIdAsync(cancellationToken)
            : null;

        await sessions.RevokeUserSessionsAsync(
            user.IdentityUserId,
            keepAuthorizationId,
            refreshCallerCookie: isSelf,
            cancellationToken);

        var devices = await context.Devices
            .Include(device => device.Users)
            .Where(device => device.Users.Any(owner => owner.Id == user.Id))
            .ToListAsync(cancellationToken);

        foreach (var device in devices)
        {
            if (isSelf && request.KeepDeviceId == device.Id)
                continue;

            if (isSelf
                && keepAuthorizationId is not null
                && device.AuthorizationId == keepAuthorizationId)
                continue;

            if (device.Users.Count > 1)
            {
                var linked = device.Users.FirstOrDefault(owner => owner.Id == user.Id);
                if (linked is not null)
                    device.Users.Remove(linked);
                device.AuthorizationId = null;
                continue;
            }

            device.AddDomainEvent(new DeviceDeletedEvent(device));
            context.Devices.Remove(device);
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
