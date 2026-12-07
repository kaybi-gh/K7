using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryPreferences;

/// <summary>Keeps the rows the signed-in account wants on its Discover page.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record UpdateDiscoveryPreferencesCommand : IRequest
{
    public required DiscoveryPreferencesDto Preferences { get; init; }
}

public class UpdateDiscoveryPreferencesCommandHandler(IUser currentUser, DiscoveryPreferencesService preferencesService)
    : IRequestHandler<UpdateDiscoveryPreferencesCommand>
{
    public async Task Handle(UpdateDiscoveryPreferencesCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        await preferencesService.SetAsync(userId, request.Preferences, cancellationToken);
    }
}
