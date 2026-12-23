using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Appearance.Commands.UpdateAppearancePreferences;
using K7.Server.Application.Features.CardPages.Commands.DeleteUserCardPageLayout;
using K7.Server.Application.Features.CustomNav.Commands.DeleteUserCustomNavLayout;
using K7.Server.Application.Features.GeneralPreferences.Commands.DeleteUserGeneralPreferences;
using K7.Server.Application.Features.Home.Commands.DeleteUserHomeLayout;
using K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;
using K7.Server.Domain.Settings;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Server.Application.Features.UserSettings.Commands.ReleaseInterfaceSettings;

/// <summary>
/// Gives interface settings of the account back to the server. Their values are saved by the
/// endpoints of each page: a patch with values is refused.
/// </summary>
[Authorize]
public record ReleaseInterfaceSettingsCommand : IRequest
{
    public required SettingsPatchDto Patch { get; init; }
}

public class ReleaseInterfaceSettingsCommandHandler(
    IUserSettingsService userSettings,
    IUser currentUser,
    ISender sender)
    : IRequestHandler<ReleaseInterfaceSettingsCommand>
{
    public async Task Handle(ReleaseInterfaceSettingsCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        var names = request.Patch.FollowServer.Distinct().ToList();

        if (names.Contains(InterfaceSettingNames.Language))
            await userSettings.RemoveAsync(userId, UserSettingKeys.Language, cancellationToken);

        if (names.Contains(InterfaceSettingNames.Navigation))
            await sender.Send(new DeleteUserCustomNavLayoutCommand(), cancellationToken);

        if (names.Contains(InterfaceSettingNames.Home))
            await sender.Send(new DeleteUserHomeLayoutCommand(), cancellationToken);
        if (names.Contains(InterfaceSettingNames.Explore))
        {
            await sender.Send(new DeleteUserCardPageLayoutCommand(CardPage.Explore), cancellationToken);
            await sender.Send(new DeleteUserGeneralPreferencesCommand(), cancellationToken);
        }

        if (names.Contains(InterfaceSettingNames.MySpace))
            await sender.Send(new DeleteUserCardPageLayoutCommand(CardPage.MySpace), cancellationToken);

        var stored = await userSettings.GetAsync(userId, UserSettingKeys.Appearance, cancellationToken);
        if (InterfaceChoicesReader.Parse(stored) is not { } preferences)
            return;

        // All of them in one save: each one is sent to the other devices of the account.
        if (names.Count(name => AppearanceChoices.Release(preferences, name)) > 0)
            await sender.Send(new UpdateAppearancePreferencesCommand { Preferences = preferences }, cancellationToken);
    }
}
