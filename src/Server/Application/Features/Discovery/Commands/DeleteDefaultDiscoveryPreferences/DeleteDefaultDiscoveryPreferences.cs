using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Discovery.Commands.DeleteDefaultDiscoveryPreferences;

/// <summary>Goes back to the built-in rows for the accounts that chose nothing.</summary>
[Authorize(Roles = Roles.Administrator)]
public record DeleteDefaultDiscoveryPreferencesCommand : IRequest;

public class DeleteDefaultDiscoveryPreferencesCommandHandler(DiscoveryPreferencesService preferencesService)
    : IRequestHandler<DeleteDefaultDiscoveryPreferencesCommand>
{
    public async Task Handle(DeleteDefaultDiscoveryPreferencesCommand request, CancellationToken cancellationToken)
    {
        await preferencesService.RemoveDefaultAsync(cancellationToken);
    }
}
