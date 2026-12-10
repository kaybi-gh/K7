using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Reads where the requests of a library go (<see cref="LibraryRequestDestination"/>), finds the
/// service in the settings, and pairs it with the driver of its kind. Adding a kind of service
/// is a driver and an entry in <see cref="MediaServiceKinds"/>.
/// </summary>
public sealed class ConfiguredFulfillerSource(
    IDiscoverySettingsService settingsService,
    IApplicationDbContext context,
    IEnumerable<IMediaServiceDriver> drivers)
    : IMediaRequestFulfillerSource
{
    public async Task<IMediaRequestFulfiller?> FindForAsync(
        MediaType mediaType, Guid? libraryId = null, int? qualityProfileId = null, CancellationToken cancellationToken = default)
    {
        if (RequestDestinationService.LibraryTypeOf(mediaType) is not { } libraryType)
            return null;

        var candidates = await context.LibraryRequestDestinations
            .AsNoTracking()
            .Where(d => d.MediaType == libraryType && (d.IsDefault || d.LibraryId == libraryId))
            .ToListAsync(cancellationToken);
        var asked = libraryId is null ? null : candidates.FirstOrDefault(d => d.LibraryId == libraryId);
        var destination = asked ?? candidates.FirstOrDefault(d => d.IsDefault);
        if (destination is null)
            return null;

        var settings = await settingsService.GetAsync(cancellationToken);
        var service = settings.Services.FirstOrDefault(s => s.Id == destination.ServiceId);
        if (service is null || !MediaServiceKinds.Supports(service.Kind, mediaType))
            return null;

        // A profile chosen for another library belongs to its service: the default library keeps its own.
        var route = RouteOf(destination, asked is not null ? qualityProfileId : null);
        var driver = drivers.FirstOrDefault(d => d.Kind == service.Kind);
        return driver is not null && driver.IsReady(service, route)
            ? new ConfiguredFulfiller(driver, service, route, destination.LibraryId)
            : null;
    }

    public async Task<IMediaRequestFulfiller?> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var service = settings.Services.FirstOrDefault(s => s.Id == name);
        var driver = service is null ? null : drivers.FirstOrDefault(d => d.Kind == service.Kind);
        if (service is null || driver is null)
            return null;

        // Reading a progress needs the connection only.
        return new ConfiguredFulfiller(driver, service, new MediaServiceRouteDto { ServiceId = service.Id }, null);
    }

    /// <summary>What the driver is given to add a title to the library of <paramref name="destination"/>.</summary>
    public static MediaServiceRouteDto RouteOf(LibraryRequestDestination destination, int? qualityProfileId = null) => new()
    {
        ServiceId = destination.ServiceId,
        QualityProfileId = qualityProfileId is > 0 ? qualityProfileId.Value : destination.QualityProfileId,
        RootFolderPath = destination.RootFolderPath,
        MetadataProfileId = destination.MetadataProfileId ?? 0,
        SeriesType = destination.SeriesType
    };

    private sealed class ConfiguredFulfiller(IMediaServiceDriver driver, MediaServiceDto service, MediaServiceRouteDto route, Guid? libraryId)
        : IMediaRequestFulfiller
    {
        public string Name => service.Id;

        public Guid? LibraryId => libraryId;

        public bool Supports(MediaType mediaType) => MediaServiceKinds.Supports(service.Kind, mediaType);

        public Task<string> SubmitAsync(FulfillmentTarget target, CancellationToken cancellationToken = default) =>
            driver.SubmitAsync(service, route, target, cancellationToken);

        public Task<FulfillmentProgress?> GetProgressAsync(string reference, CancellationToken cancellationToken = default) =>
            driver.GetProgressAsync(service, reference, cancellationToken);
    }
}
