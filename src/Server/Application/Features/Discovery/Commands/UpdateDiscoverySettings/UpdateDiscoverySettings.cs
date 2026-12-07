using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;

[Authorize(Roles = Roles.Administrator)]
public record UpdateDiscoverySettingsCommand(DiscoverySettingsDto Settings) : IRequest;

public class UpdateDiscoverySettingsCommandHandler(IDiscoverySettingsService settingsService)
    : IRequestHandler<UpdateDiscoverySettingsCommand>
{
    public Task Handle(UpdateDiscoverySettingsCommand request, CancellationToken cancellationToken)
    {
        var settings = request.Settings with
        {
            Services = [.. request.Settings.Services.Select(Normalize)],
            MovieRoute = Normalize(request.Settings.MovieRoute),
            SerieRoute = Normalize(request.Settings.SerieRoute),
            MusicRoute = Normalize(request.Settings.MusicRoute)
        };

        return settingsService.SetAsync(settings, cancellationToken);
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
