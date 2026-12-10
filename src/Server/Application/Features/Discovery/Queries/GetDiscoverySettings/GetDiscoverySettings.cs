using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoverySettings;

/// <summary>
/// The settings, for the page of an administrator. The keys of the services stay on the
/// server: a page has no use for them, and what a browser holds can leak.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetDiscoverySettingsQuery : IRequest<DiscoverySettingsDto>;

public class GetDiscoverySettingsQueryHandler(IDiscoverySettingsService settingsService)
    : IRequestHandler<GetDiscoverySettingsQuery, DiscoverySettingsDto>
{
    public async Task<DiscoverySettingsDto> Handle(GetDiscoverySettingsQuery request, CancellationToken cancellationToken)
    {
        var settings = DiscoverySettingsService.WithoutKeys(await settingsService.GetAsync(cancellationToken));

        // The page edits the auto-approval right: a server that saved only the former switch reads it as that right.
        return settings with
        {
            DefaultRequestRights = settings.DefaultRequestRights with { AutoApproval = settings.DefaultAutoApproval() }
        };
    }
}
