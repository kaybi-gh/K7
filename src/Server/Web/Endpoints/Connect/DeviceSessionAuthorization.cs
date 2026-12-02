using System.Security.Claims;
using System.Text.Json;
using K7.Server.Application.Features.Devices;
using OpenIddict.Abstractions;

namespace K7.Server.Web.Endpoints.Connect;

internal static class DeviceSessionAuthorization
{
    public static async Task CreateAsync(
        IOpenIddictAuthorizationManager manager,
        ClaimsIdentity identity,
        string subject,
        string? client,
        string type,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(client))
            return;

        var authorization = await manager.CreateAsync(
            identity,
            subject,
            client,
            type,
            identity.GetScopes());

        var descriptor = new OpenIddictAuthorizationDescriptor();
        await manager.PopulateAsync(descriptor, authorization, cancellationToken);
        descriptor.Properties[DeviceSessionProperties.Marker] = JsonSerializer.SerializeToElement(true);
        await manager.UpdateAsync(authorization, descriptor, cancellationToken);

        var id = await manager.GetIdAsync(authorization, cancellationToken);
        if (!string.IsNullOrEmpty(id))
            identity.SetAuthorizationId(id);
    }
}
