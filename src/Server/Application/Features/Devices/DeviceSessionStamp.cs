using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Devices;

namespace K7.Server.Application.Features.Devices;

public static class DeviceSessionStamp
{
    public static async Task<bool> TryBindAsync(
        IApplicationDbContext context,
        Device device,
        string? authorizationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(authorizationId) || !string.IsNullOrEmpty(device.AuthorizationId))
            return false;

        var taken = await context.Devices.AnyAsync(
            other => other.Id != device.Id && other.AuthorizationId == authorizationId,
            cancellationToken);
        if (taken)
            return false;

        device.AuthorizationId = authorizationId;
        return true;
    }
}
