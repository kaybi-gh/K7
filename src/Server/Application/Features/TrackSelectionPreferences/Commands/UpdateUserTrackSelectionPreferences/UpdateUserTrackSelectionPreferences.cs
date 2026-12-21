using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.TrackSelectionPreferences.Commands.UpdateUserTrackSelectionPreferences;

[Authorize]
public record UpdateUserTrackSelectionPreferencesCommand : IRequest
{
    public required TrackSelectionPreferencesDto Settings { get; init; }
    public Guid? LibraryId { get; init; }
}

public class UpdateUserTrackSelectionPreferencesCommandHandler(IInheritedSettingsService inheritedSettings, IUser currentUser)
    : IRequestHandler<UpdateUserTrackSelectionPreferencesCommand>
{
    public async Task Handle(UpdateUserTrackSelectionPreferencesCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await inheritedSettings.ReplaceAsync(
            InheritedSettingsSections.TrackSelection,
            new SettingsScope(userId, LibraryId: request.LibraryId),
            request.Settings,
            cancellationToken);
    }
}
