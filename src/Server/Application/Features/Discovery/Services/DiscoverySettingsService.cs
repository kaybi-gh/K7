using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Json;

namespace K7.Server.Application.Features.Discovery.Services;

public interface IDiscoverySettingsService
{
    Task<DiscoverySettingsDto> GetAsync(CancellationToken cancellationToken = default);
    Task SetAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default);
}

public class DiscoverySettingsService(IServerSettingsService serverSettings) : IDiscoverySettingsService
{
    public async Task<DiscoverySettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var json = await serverSettings.GetAsync(ServerSettingKeys.Discovery, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
            return new DiscoverySettingsDto();

        var options = K7JsonSerializerOptions.CreateDefault();
        var settings = JsonSerializer.Deserialize<DiscoverySettingsDto>(json, options) ?? new DiscoverySettingsDto();
        return settings.Services.Count > 0
            ? settings
            : Upgrade(settings, JsonSerializer.Deserialize<FormerSettings>(json, options));
    }

    /// <summary>
    /// Settings saved before services were listed had one block for Radarr and one for Sonarr.
    /// Each becomes a service named after its kind, the name its requests already carry, and the
    /// route of its kind of title when it was switched on. The next save writes the new form.
    /// </summary>
    public static DiscoverySettingsDto Upgrade(DiscoverySettingsDto settings, FormerSettings? former)
    {
        if (former is null)
            return settings;

        var services = new List<MediaServiceDto>();
        var movieRoute = Convert(former.Radarr, MediaServiceKinds.Radarr, services) ?? settings.MovieRoute;
        var serieRoute = Convert(former.Sonarr, MediaServiceKinds.Sonarr, services) ?? settings.SerieRoute;
        return services.Count == 0
            ? settings
            : settings with { Services = services, MovieRoute = movieRoute, SerieRoute = serieRoute };
    }

    private static MediaServiceRouteDto? Convert(FormerService? former, string kind, List<MediaServiceDto> services)
    {
        if (former is null || (string.IsNullOrWhiteSpace(former.BaseUrl) && string.IsNullOrWhiteSpace(former.ApiKey)))
            return null;

        services.Add(new MediaServiceDto
        {
            Id = kind,
            Kind = kind,
            Name = MediaServiceKinds.DisplayName(kind),
            BaseUrl = former.BaseUrl ?? "",
            ApiKey = former.ApiKey ?? ""
        });
        return new MediaServiceRouteDto
        {
            ServiceId = former.Enabled ? kind : null,
            QualityProfileId = former.QualityProfileId,
            RootFolderPath = former.RootFolderPath ?? ""
        };
    }

    public async Task SetAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(settings, K7JsonSerializerOptions.CreateDefault());
        await serverSettings.SetAsync(ServerSettingKeys.Discovery, json, cancellationToken);
    }
}

/// <summary>The part of the settings that was saved in another form. Read only to upgrade it.</summary>
public sealed record FormerSettings(FormerService? Radarr, FormerService? Sonarr);

public sealed record FormerService(bool Enabled, string? BaseUrl, string? ApiKey, int QualityProfileId, string? RootFolderPath);
