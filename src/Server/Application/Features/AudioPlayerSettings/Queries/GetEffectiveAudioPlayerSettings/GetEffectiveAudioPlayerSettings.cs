using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.AudioPlayerSettings.Queries.GetEffectiveAudioPlayerSettings;

public record GetEffectiveAudioPlayerSettingsQuery : IRequest<AudioPlayerSettingsDto>;

public class GetEffectiveAudioPlayerSettingsQueryHandler(IInheritedSettingsService inheritedSettings, IUser currentUser)
    : IRequestHandler<GetEffectiveAudioPlayerSettingsQuery, AudioPlayerSettingsDto>
{
    public Task<AudioPlayerSettingsDto> Handle(GetEffectiveAudioPlayerSettingsQuery request, CancellationToken cancellationToken) =>
        inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.AudioPlayer, new SettingsScope(currentUser.Id), cancellationToken);
}
