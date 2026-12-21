using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.SharedProfiles;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.SharedProfiles.Queries.GetSharedProfileAudioPlaybackPolicy;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetSharedProfileAudioPlaybackPolicyQuery(Guid SharedProfileId) : IRequest<AudioPlaybackPolicySettingsDto>;

public class GetSharedProfileAudioPlaybackPolicyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IInheritedSettingsService inheritedSettings)
    : IRequestHandler<GetSharedProfileAudioPlaybackPolicyQuery, AudioPlaybackPolicySettingsDto>
{
    public async Task<AudioPlaybackPolicySettingsDto> Handle(
        GetSharedProfileAudioPlaybackPolicyQuery request,
        CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await SharedProfileMemberValidator.GetGroupForMemberAsync(
            context, request.SharedProfileId, userId, cancellationToken);

        return await inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.AudioPlaybackPolicy,
            new SettingsScope(userId, request.SharedProfileId),
            cancellationToken);
    }
}
