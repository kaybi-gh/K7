using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Devices;
using Microsoft.AspNetCore.Http;
using OpenIddict.Abstractions;

namespace K7.Server.Infrastructure.Database.Context.Oidc;

public class DeviceSessionBinder : IDeviceSessionBinder
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IOpenIddictAuthorizationManager _authorizations;

    public DeviceSessionBinder(
        IHttpContextAccessor httpContextAccessor,
        IOpenIddictAuthorizationManager authorizations)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizations = authorizations;
    }

    public async Task<string?> GetBindableAuthorizationIdAsync(CancellationToken cancellationToken = default)
    {
        var authorizationId = _httpContextAccessor.HttpContext?.User.GetAuthorizationId();
        if (string.IsNullOrEmpty(authorizationId))
            return null;

        var authorization = await _authorizations.FindByIdAsync(authorizationId, cancellationToken);
        if (authorization is null)
            return null;

        var properties = await _authorizations.GetPropertiesAsync(authorization, cancellationToken);
        if (!properties.TryGetValue(DeviceSessionProperties.Marker, out var marker))
            return null;

        if (marker.ValueKind == JsonValueKind.True)
            return authorizationId;

        if (marker.ValueKind == JsonValueKind.String
            && bool.TryParse(marker.GetString(), out var parsed)
            && parsed)
            return authorizationId;

        return null;
    }
}
