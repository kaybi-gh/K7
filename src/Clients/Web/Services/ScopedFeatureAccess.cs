using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;

namespace K7.Clients.Web.Services;

/// <summary>
/// PlayerService is a singleton. Capability checks stay on the scoped feature service.
/// </summary>
internal sealed class ScopedFeatureAccess(IServiceScopeFactory scopes) : IFeatureAccessService
{
    public async Task<bool> HasCapabilityAsync(Capability capability)
    {
        await using var scope = scopes.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IFeatureAccessService>();
        return await access.HasCapabilityAsync(capability);
    }

    public async Task<string?> GetRoleAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IFeatureAccessService>();
        return await access.GetRoleAsync();
    }
}
