using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryVisibility;

/// <summary>
/// Keeps what the signed-in account chose to see of Discover: the page itself and its kinds.
/// It only narrows what the account may see, so any account may set it.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record UpdateDiscoveryVisibilityCommand : IRequest
{
    public required DiscoveryVisibilityDto Visibility { get; init; }
}

public class UpdateDiscoveryVisibilityCommandHandler(IUser currentUser, DiscoveryPreferencesService preferencesService)
    : IRequestHandler<UpdateDiscoveryVisibilityCommand>
{
    public async Task Handle(UpdateDiscoveryVisibilityCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        await preferencesService.SetVisibilityAsync(userId, request.Visibility, cancellationToken);
    }
}
