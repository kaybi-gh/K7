using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Discovery.Commands.DeleteDiscoveryVisibility;

/// <summary>Forgets what the signed-in account chose to see of Discover: it sees what it is given again.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record DeleteDiscoveryVisibilityCommand : IRequest;

public class DeleteDiscoveryVisibilityCommandHandler(IUser currentUser, DiscoveryPreferencesService preferencesService)
    : IRequestHandler<DeleteDiscoveryVisibilityCommand>
{
    public async Task Handle(DeleteDiscoveryVisibilityCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        await preferencesService.RemoveVisibilityAsync(userId, cancellationToken);
    }
}
