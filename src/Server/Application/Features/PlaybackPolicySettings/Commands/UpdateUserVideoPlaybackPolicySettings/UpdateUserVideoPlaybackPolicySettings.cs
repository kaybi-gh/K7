using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.SharedProfiles;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.PlaybackPolicySettings.Commands.UpdateUserVideoPlaybackPolicySettings;

[Authorize]
public record UpdateUserVideoPlaybackPolicySettingsCommand : IRequest
{
    public required VideoPlaybackPolicySettingsDto Settings { get; init; }
}

public class UpdateUserVideoPlaybackPolicySettingsCommandHandler(
    IInheritedSettingsService inheritedSettings,
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser currentUser)
    : IRequestHandler<UpdateUserVideoPlaybackPolicySettingsCommand>
{
    public async Task Handle(UpdateUserVideoPlaybackPolicySettingsCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);

        if (sharedProfileId is { } profileId)
        {
            await SharedProfileMemberValidator.GetGroupForHostAsync(
                context, identityService, profileId, userId, currentUser.IdentityId, cancellationToken);
        }

        await inheritedSettings.ReplaceAsync(
            InheritedSettingsSections.VideoPlaybackPolicy,
            new SettingsScope(userId, sharedProfileId),
            request.Settings,
            cancellationToken);
    }
}
