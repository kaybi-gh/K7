using FluentValidation.Results;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;

/// <summary>
/// Saves the settings. A service that comes without a key keeps the one the server has for
/// it; one whose address changed must come with its key again.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record UpdateDiscoverySettingsCommand(DiscoverySettingsDto Settings) : IRequest;

public class UpdateDiscoverySettingsCommandHandler(IDiscoverySettingsService settingsService, MediaServiceLibraryIndex libraryIndex)
    : IRequestHandler<UpdateDiscoverySettingsCommand>
{
    public const string MissingApiKey = "The key of this service must be entered again.";

    public async Task Handle(UpdateDiscoverySettingsCommand request, CancellationToken cancellationToken)
    {
        var kept = (await settingsService.GetAsync(cancellationToken)).Services;
        var services = request.Settings.Services
            .Select(service => DiscoverySettingsService.WithKeptKey(Normalize(service), kept))
            .ToList();

        var missing = services
            .Select((service, index) => (service, index))
            .Where(entry => string.IsNullOrEmpty(entry.service.ApiKey))
            .Select(entry => new ValidationFailure($"Settings.Services[{entry.index}].ApiKey", MissingApiKey))
            .ToList();
        if (missing.Count > 0)
            throw new Common.Exceptions.ValidationException(missing);

        var settings = request.Settings with
        {
            Services = services,
            MovieRoute = Normalize(request.Settings.MovieRoute),
            SerieRoute = Normalize(request.Settings.SerieRoute),
            MusicRoute = Normalize(request.Settings.MusicRoute),
            DefaultRequestRights = new MediaRequestRightsDto
            {
                Movies = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Movies, MediaRequestRights.Movies),
                Music = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Music, MediaRequestRights.Music),
                Series = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Series, MediaRequestRights.Series)
            }
        };

        await settingsService.SetAsync(settings, cancellationToken);

        // A service added, moved or removed: what each one watches for is read again.
        libraryIndex.RequestRefresh();
    }

    private static MediaServiceDto Normalize(MediaServiceDto service) =>
        service with
        {
            Name = string.IsNullOrWhiteSpace(service.Name) ? MediaServiceKinds.DisplayName(service.Kind) : service.Name.Trim(),
            BaseUrl = service.BaseUrl.Trim().TrimEnd('/'),
            ApiKey = service.ApiKey.Trim()
        };

    // A route without a service keeps nothing: what it held belonged to the service it named.
    private static MediaServiceRouteDto Normalize(MediaServiceRouteDto route) =>
        string.IsNullOrWhiteSpace(route.ServiceId)
            ? new MediaServiceRouteDto()
            : route with { ServiceId = route.ServiceId.Trim(), RootFolderPath = route.RootFolderPath.Trim() };
}
