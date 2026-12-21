using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.SharedProfiles;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.SharedProfiles.Queries.GetSharedProfileVideoPlaybackPolicy;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetSharedProfileVideoPlaybackPolicyQuery(Guid SharedProfileId) : IRequest<VideoPlaybackPolicySettingsDto>;

public class GetSharedProfileVideoPlaybackPolicyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IInheritedSettingsService inheritedSettings)
    : IRequestHandler<GetSharedProfileVideoPlaybackPolicyQuery, VideoPlaybackPolicySettingsDto>
{
    public async Task<VideoPlaybackPolicySettingsDto> Handle(
        GetSharedProfileVideoPlaybackPolicyQuery request,
        CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await SharedProfileMemberValidator.GetGroupForMemberAsync(
            context, request.SharedProfileId, userId, cancellationToken);

        return await inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.VideoPlaybackPolicy,
            new SettingsScope(userId, request.SharedProfileId),
            cancellationToken);
    }
}
