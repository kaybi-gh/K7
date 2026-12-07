using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Reads in the settings which service takes a kind of title, and pairs it with the driver of
/// its kind. Adding a kind of service is a driver and an entry in <see cref="MediaServiceKinds"/>.
/// </summary>
public sealed class ConfiguredFulfillerSource(IDiscoverySettingsService settingsService, IEnumerable<IMediaServiceDriver> drivers)
    : IMediaRequestFulfillerSource
{
    public async Task<IMediaRequestFulfiller?> FindForAsync(MediaType mediaType, CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        if (RouteOf(settings, mediaType) is not { ServiceId: { Length: > 0 } serviceId } route)
            return null;

        var service = settings.Services.FirstOrDefault(s => s.Id == serviceId);
        if (service is null || !MediaServiceKinds.Supports(service.Kind, mediaType))
            return null;

        var driver = drivers.FirstOrDefault(d => d.Kind == service.Kind);
        return driver is not null && driver.IsReady(service, route) ? new ConfiguredFulfiller(driver, service, route) : null;
    }

    public async Task<IMediaRequestFulfiller?> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var service = settings.Services.FirstOrDefault(s => s.Id == name);
        var driver = service is null ? null : drivers.FirstOrDefault(d => d.Kind == service.Kind);
        if (service is null || driver is null)
            return null;

        // Reading a progress needs the connection only: the route of the service, if it still has one, comes along.
        var route = new[] { settings.MovieRoute, settings.SerieRoute, settings.MusicRoute }.FirstOrDefault(r => r.ServiceId == service.Id)
            ?? new MediaServiceRouteDto();
        return new ConfiguredFulfiller(driver, service, route);
    }

    private static MediaServiceRouteDto? RouteOf(DiscoverySettingsDto settings, MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => settings.MovieRoute,
        MediaType.Serie => settings.SerieRoute,
        MediaType.MusicAlbum or MediaType.MusicArtist => settings.MusicRoute,
        _ => null
    };

    private sealed class ConfiguredFulfiller(IMediaServiceDriver driver, MediaServiceDto service, MediaServiceRouteDto route)
        : IMediaRequestFulfiller
    {
        public string Name => service.Id;

        public bool Supports(MediaType mediaType) => MediaServiceKinds.Supports(service.Kind, mediaType);

        public Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(driver.IsReady(service, route));

        public Task<string> SubmitAsync(FulfillmentTarget target, CancellationToken cancellationToken = default) =>
            driver.SubmitAsync(service, route, target, cancellationToken);

        public Task<FulfillmentProgress?> GetProgressAsync(string reference, CancellationToken cancellationToken = default) =>
            driver.GetProgressAsync(service, reference, cancellationToken);
    }
}
