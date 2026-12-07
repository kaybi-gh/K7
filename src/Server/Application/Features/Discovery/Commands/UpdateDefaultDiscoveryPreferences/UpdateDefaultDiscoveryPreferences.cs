using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDefaultDiscoveryPreferences;

/// <summary>Sets the rows of the Discover page for the accounts that chose nothing.</summary>
[Authorize(Roles = Roles.Administrator)]
public record UpdateDefaultDiscoveryPreferencesCommand : IRequest
{
    public required DiscoveryPreferencesDto Preferences { get; init; }
}

public class UpdateDefaultDiscoveryPreferencesCommandHandler(DiscoveryPreferencesService preferencesService)
    : IRequestHandler<UpdateDefaultDiscoveryPreferencesCommand>
{
    public async Task Handle(UpdateDefaultDiscoveryPreferencesCommand request, CancellationToken cancellationToken)
    {
        await preferencesService.SetDefaultAsync(request.Preferences, cancellationToken);
    }
}
