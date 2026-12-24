using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Devices.Commands.BulkDeleteDevices;

/// <summary>Signs out and deletes several devices. Ids already gone are skipped.</summary>
[Authorize(Roles = Roles.Administrator)]
public record BulkDeleteDevicesCommand(IReadOnlyList<Guid> Ids) : IRequest;

public class BulkDeleteDevicesCommandHandler(
    IApplicationDbContext context,
    IUserSessionService sessions) : IRequestHandler<BulkDeleteDevicesCommand>
{
    public async Task Handle(BulkDeleteDevicesCommand request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToList();
        var devices = await context.Devices
            .Where(d => ids.Contains(d.Id))
            .ToListAsync(cancellationToken);

        foreach (var device in devices)
        {
            await sessions.RevokeAuthorizationAsync(device.AuthorizationId, cancellationToken);
            context.Devices.Remove(device);
            device.AddDomainEvent(new DeviceDeletedEvent(device));
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
