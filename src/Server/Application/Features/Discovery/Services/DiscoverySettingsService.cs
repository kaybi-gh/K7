using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Json;

namespace K7.Server.Application.Features.Discovery.Services;

public interface IDiscoverySettingsService
{
    /// <summary>The settings as the server uses them, with the keys of the services.</summary>
    Task<DiscoverySettingsDto> GetAsync(CancellationToken cancellationToken = default);

    Task SetAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default);
}

/// <summary>
/// Keeps the settings in one server setting. The keys of the services are encrypted in it, and
/// only this class reads them back.
/// </summary>
public class DiscoverySettingsService(IServerSettingsService serverSettings, ISecretProtector protector) : IDiscoverySettingsService
{
    public async Task<DiscoverySettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var json = await serverSettings.GetAsync(ServerSettingKeys.Discovery, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
            return new DiscoverySettingsDto();

        var settings = JsonSerializer.Deserialize<DiscoverySettingsDto>(json, K7JsonSerializerOptions.CreateDefault())
            ?? new DiscoverySettingsDto();
        return settings with
        {
            Services = [.. settings.Services.Select(service => WithKey(service, protector.Unprotect(service.ApiKey)))]
        };
    }

    public async Task SetAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var stored = settings with
        {
            Services = [.. settings.Services.Select(service => WithKey(service, protector.Protect(service.ApiKey)))]
        };
        var json = JsonSerializer.Serialize(stored, K7JsonSerializerOptions.CreateDefault());
        await serverSettings.SetAsync(ServerSettingKeys.Discovery, json, cancellationToken);
    }

    /// <summary>
    /// The settings as an administrator reads them: no key leaves the server. Each service
    /// says whether one is kept.
    /// </summary>
    public static DiscoverySettingsDto WithoutKeys(DiscoverySettingsDto settings) =>
        settings with
        {
            Services = [.. settings.Services.Select(service => service with { ApiKey = string.Empty, HasApiKey = !string.IsNullOrEmpty(service.ApiKey) })]
        };

    /// <summary>
    /// Gives a service that comes back without a key the one the server keeps for it. A key
    /// belongs to an address: when the address changed, the kept key is not handed to the new
    /// one, and the service comes out without a key.
    /// </summary>
    public static MediaServiceDto WithKeptKey(MediaServiceDto service, IEnumerable<MediaServiceDto> kept)
    {
        if (!string.IsNullOrWhiteSpace(service.ApiKey))
            return service with { HasApiKey = true };

        var former = kept.FirstOrDefault(k => string.Equals(k.Id, service.Id, StringComparison.Ordinal));
        var sameAddress = former is not null && string.Equals(Address(former.BaseUrl), Address(service.BaseUrl), StringComparison.OrdinalIgnoreCase);
        return WithKey(service, sameAddress ? former!.ApiKey : string.Empty);
    }

    private static MediaServiceDto WithKey(MediaServiceDto service, string key) =>
        service with { ApiKey = key, HasApiKey = !string.IsNullOrEmpty(key) };

    private static string Address(string? baseUrl) => (baseUrl ?? string.Empty).Trim().TrimEnd('/');
}
