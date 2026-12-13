using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Devices;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.Devices.Commands.EnsureOpenSubsonicDevice;

namespace K7.Server.Application.Features.Devices.Commands.AttachDeviceToCurrentUser;

public record AttachDeviceToCurrentUserCommand : IRequest<HttpContentResult>
{
    public required Guid DeviceId { get; init; }
}

public class AttachDeviceToCurrentUserCommandHandler : IRequestHandler<AttachDeviceToCurrentUserCommand, HttpContentResult>
{
    private readonly IApplicationDbContext _context;
    private readonly IUser _user;
    private readonly IDeviceSessionBinder _sessionBinder;

    public AttachDeviceToCurrentUserCommandHandler(
        IApplicationDbContext context,
        IUser user,
        IDeviceSessionBinder sessionBinder)
    {
        _context = context;
        _user = user;
        _sessionBinder = sessionBinder;
    }

    public async Task<HttpContentResult> Handle(AttachDeviceToCurrentUserCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_user.IdentityId))
        {
            return new EmptyHttpContentResult(401);
        }

        var device = await _context.Devices
            .Include(d => d.Users)
            .SingleOrDefaultAsync(d => d.Id == request.DeviceId, cancellationToken);

        if (device is null)
        {
            return new EmptyHttpContentResult(404);
        }

        var domainUser = await _context.Users.SingleOrDefaultAsync(u => u.IdentityUserId == _user.IdentityId, cancellationToken);

        if (domainUser is null)
        {
            return new EmptyHttpContentResult(404);
        }

        var alreadyAttached = device.Users.Any(u => u.Id == domainUser.Id);

        // An OpenSubsonic device id can be derived from public data, so knowing it proves nothing.
        if (!alreadyAttached && EnsureOpenSubsonicDeviceCommandHandler.IsOpenSubsonicUniqueId(device.DeviceUniqueId))
        {
            return new EmptyHttpContentResult(404);
        }

        var bound = await DeviceSessionStamp.TryBindAsync(
            _context,
            device,
            await _sessionBinder.GetBindableAuthorizationIdAsync(cancellationToken),
            cancellationToken);

        if (alreadyAttached)
        {
            if (bound)
                await _context.SaveChangesAsync(cancellationToken);

            return new EmptyHttpContentResult(204);
        }

        device.Users.Add(domainUser);
        await _context.SaveChangesAsync(cancellationToken);

        return new EmptyHttpContentResult(204);
    }
}
