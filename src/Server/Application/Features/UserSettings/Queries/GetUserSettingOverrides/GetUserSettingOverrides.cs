using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.UserSettings.Queries.GetUserSettingOverrides;

/// <summary>
/// The settings another account chose for itself, for an administrator who helps it.
/// Read only: accounts stay in charge of their settings.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetUserSettingOverridesQuery(Guid UserId) : IRequest<IReadOnlyList<SettingOverrideDto>>;

public class GetUserSettingOverridesQueryHandler(
    IInheritedSettingsService inheritedSettings,
    IUserSettingsService userSettings,
    IServerSettingsService serverSettings,
    IApplicationDbContext context)
    : IRequestHandler<GetUserSettingOverridesQuery, IReadOnlyList<SettingOverrideDto>>
{
    public async Task<IReadOnlyList<SettingOverrideDto>> Handle(
        GetUserSettingOverridesQuery request,
        CancellationToken cancellationToken)
    {
        var exists = await context.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == request.UserId, cancellationToken);
        if (!exists)
            throw new NotFoundException(request.UserId.ToString(), "User");

        return await SettingOverridesReader.ReadAsync(
            inheritedSettings, userSettings, serverSettings, context, new SettingsScope(request.UserId), false, cancellationToken);
    }
}
