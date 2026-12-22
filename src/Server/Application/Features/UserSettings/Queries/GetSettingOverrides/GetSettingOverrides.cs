using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>
/// The settings the account chose for itself. While a shared profile is active, the
/// sections it replaces list the choices of the profile.
/// </summary>
[Authorize]
public record GetSettingOverridesQuery : IRequest<IReadOnlyList<SettingOverrideDto>>;

public class GetSettingOverridesQueryHandler(
    IInheritedSettingsService inheritedSettings,
    IUserSettingsService userSettings,
    IServerSettingsService serverSettings,
    IApplicationDbContext context,
    IUser currentUser)
    : IRequestHandler<GetSettingOverridesQuery, IReadOnlyList<SettingOverrideDto>>
{
    public async Task<IReadOnlyList<SettingOverrideDto>> Handle(
        GetSettingOverridesQuery request,
        CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);

        return await SettingOverridesReader.ReadAsync(
            inheritedSettings, userSettings, serverSettings, context, new SettingsScope(userId, sharedProfileId), true, cancellationToken);
    }
}
