using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.SharedProfiles;
using K7.Server.Application.Features.UserSettings.Commands.ReleaseInterfaceSettings;
using K7.Server.Application.Features.VideoPlayerSettings.Queries.GetEffectiveVideoPlayerSettings;
using K7.Shared.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.UserSettings.Commands.PatchUserSettings;

/// <summary>
/// Records the settings the account just chose, or the ones it hands back to the server, without
/// touching the others.
/// </summary>
[Authorize]
public record PatchUserSettingsCommand : IRequest
{
    /// <summary>One of <see cref="K7.Shared.Constants.InheritedSettingsSectionNames"/>.</summary>
    public required string Section { get; init; }

    public Guid? LibraryId { get; init; }

    public required SettingsPatchDto Patch { get; init; }
}

public class PatchUserSettingsCommandHandler(
    IInheritedSettingsService inheritedSettings,
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser currentUser,
    ISender sender,
    IUserVideoPlayerSettingsNotifier settingsNotifier)
    : IRequestHandler<PatchUserSettingsCommand>
{
    public async Task Handle(PatchUserSettingsCommand request, CancellationToken cancellationToken)
    {
        if (request.Section == InheritedSettingsSectionNames.Interface)
        {
            await sender.Send(new ReleaseInterfaceSettingsCommand { Patch = request.Patch }, cancellationToken);
            return;
        }

        var userId = Guard.Against.Null(currentUser.Id);
        var section = InheritedSettingsSections.Find(request.Section);
        Guard.Against.NotFound(request.Section, section);

        Guid? sharedProfileId = null;
        if (section.FollowsSharedProfile)
        {
            sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
            if (sharedProfileId is { } profileId)
            {
                await SharedProfileMemberValidator.GetGroupForHostAsync(
                    context, identityService, profileId, userId, currentUser.IdentityId, cancellationToken);
            }
        }

        await inheritedSettings.PatchAsync(
            section,
            new SettingsScope(userId, sharedProfileId, request.LibraryId),
            request.Patch,
            cancellationToken);

        if (section == InheritedSettingsSections.VideoPlayer && currentUser.IdentityId is { } identityId)
        {
            var effective = await sender.Send(new GetEffectiveVideoPlayerSettingsQuery(), cancellationToken);
            await settingsNotifier.NotifyVideoPlayerSettingsUpdatedAsync(identityId, effective, cancellationToken);
        }
    }
}
