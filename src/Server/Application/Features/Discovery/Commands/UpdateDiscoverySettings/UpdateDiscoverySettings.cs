using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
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

public class UpdateDiscoverySettingsCommandHandler(
    IDiscoverySettingsService settingsService,
    IApplicationDbContext context,
    RequestDestinationService defaults,
    MediaServiceLibraryIndex libraryIndex)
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

        // The auto-approval right is written from now on; the former switch only says it covers every kind.
        var autoApproval = request.Settings.DefaultAutoApproval();
        var settings = request.Settings with
        {
            Services = services,
            AutoApproveRequests = autoApproval.Count == MediaRequestRights.AutoApproval.Count,
            DefaultRequestRights = new MediaRequestRightsDto
            {
                Movies = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Movies, MediaRequestRights.Movies),
                Music = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Music, MediaRequestRights.Music),
                Series = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Series, MediaRequestRights.Series),
                Advanced = MediaRequestRights.Normalize(request.Settings.DefaultRequestRights.Advanced, MediaRequestRights.Advanced),
                AutoApproval = autoApproval
            }
        };

        await settingsService.SetAsync(settings, cancellationToken);

        // A service removed takes along the destinations that named it (the page asked first):
        // those libraries are no longer offered until linked again.
        var ids = services.Select(s => s.Id).ToList();
        await context.LibraryRequestDestinations.Where(d => !ids.Contains(d.ServiceId)).ExecuteDeleteAsync(cancellationToken);
        await defaults.RepairAsync(cancellationToken);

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
}
