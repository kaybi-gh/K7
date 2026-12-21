using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.SharedProfiles;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.SharedProfiles.Commands.UpdateSharedProfileVideoPlaybackPolicy;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record UpdateSharedProfileVideoPlaybackPolicyCommand : IRequest
{
    public required Guid SharedProfileId { get; init; }
    public required VideoPlaybackPolicySettingsDto Settings { get; init; }
}

public class UpdateSharedProfileVideoPlaybackPolicyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    IInheritedSettingsService inheritedSettings)
    : IRequestHandler<UpdateSharedProfileVideoPlaybackPolicyCommand>
{
    public async Task Handle(UpdateSharedProfileVideoPlaybackPolicyCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await SharedProfileMemberValidator.GetGroupForHostAsync(
            context, identityService, request.SharedProfileId, userId, currentUser.IdentityId, cancellationToken);

        await inheritedSettings.ReplaceAsync(
            InheritedSettingsSections.VideoPlaybackPolicy,
            new SettingsScope(userId, request.SharedProfileId),
            request.Settings,
            cancellationToken);
    }
}
