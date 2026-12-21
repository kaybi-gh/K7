using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.LastVideoTrackSelection;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.VideoPlayerSettings.Queries.GetEffectiveVideoPlayerSettings;

public record GetEffectiveVideoPlayerSettingsQuery : IRequest<VideoPlayerSettingsDto>;

public class GetEffectiveVideoPlayerSettingsQueryHandler(
    IApplicationDbContext context,
    IInheritedSettingsService inheritedSettings,
    IUser currentUser)
    : IRequestHandler<GetEffectiveVideoPlayerSettingsQuery, VideoPlayerSettingsDto>
{
    public async Task<VideoPlayerSettingsDto> Handle(GetEffectiveVideoPlayerSettingsQuery request, CancellationToken cancellationToken)
    {
        var settings = await inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.VideoPlayer, new SettingsScope(currentUser.Id), cancellationToken);

        // Shared-profile track memory follows the host's RememberTrackSelection toggle.
        if (await currentUser.GetSharedProfileIdAsync(cancellationToken) is not null)
        {
            settings.RememberTrackSelection = await LastVideoTrackSelectionScope.IsRememberEnabledAsync(
                context, inheritedSettings, currentUser, cancellationToken);
        }

        return settings;
    }
}
