using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Discovery.Commands.DeleteDiscoveryPreferences;

/// <summary>Forgets the choice of the signed-in account, which follows the default of the server again.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record DeleteDiscoveryPreferencesCommand : IRequest;

public class DeleteDiscoveryPreferencesCommandHandler(IUser currentUser, DiscoveryPreferencesService preferencesService)
    : IRequestHandler<DeleteDiscoveryPreferencesCommand>
{
    public async Task Handle(DeleteDiscoveryPreferencesCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        await preferencesService.RemoveAsync(userId, cancellationToken);
    }
}
