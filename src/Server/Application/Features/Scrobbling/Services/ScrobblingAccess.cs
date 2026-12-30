using System.Text.Json;
using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Scrobbling;

namespace K7.Server.Application.Features.Scrobbling.Services;

/// <summary>What the settings of the server let an account do with scrobbling.</summary>
public class ScrobblingAccess(
    IApplicationDbContext context,
    IIdentityService identityService,
    IServerSettingsService settings)
{
    public const string DisabledCode = "ScrobblingDisabled";

    /// <summary>Refuses when scrobbling is off for the server or for the account.</summary>
    public async Task EnsureEnabledAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var config = await LoadSettingsAsync(cancellationToken);
        if (!config.Enabled
            || !await UserCapabilityEvaluator.HasAsync(
                context, identityService, userId, Capability.CanScrobble, cancellationToken))
        {
            throw new ForbiddenAccessException(DisabledCode);
        }
    }

    private async Task<ScrobblingSettingsDto> LoadSettingsAsync(CancellationToken cancellationToken)
    {
        var json = await settings.GetAsync(ServerSettingKeys.Scrobbling, cancellationToken);
        return string.IsNullOrEmpty(json)
            ? new ScrobblingSettingsDto()
            : JsonSerializer.Deserialize<ScrobblingSettingsDto>(json) ?? new ScrobblingSettingsDto();
    }
}
