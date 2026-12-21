using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.TrackSelectionPreferences.Queries.GetEffectiveTrackSelectionPreferences;

public record GetEffectiveTrackSelectionPreferencesQuery : IRequest<TrackSelectionPreferencesDto>
{
    public Guid? LibraryId { get; init; }
}

public class GetEffectiveTrackSelectionPreferencesQueryHandler(IInheritedSettingsService inheritedSettings, IUser currentUser)
    : IRequestHandler<GetEffectiveTrackSelectionPreferencesQuery, TrackSelectionPreferencesDto>
{
    public Task<TrackSelectionPreferencesDto> Handle(GetEffectiveTrackSelectionPreferencesQuery request, CancellationToken cancellationToken) =>
        inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.TrackSelection,
            new SettingsScope(currentUser.Id, LibraryId: request.LibraryId),
            cancellationToken);
}
