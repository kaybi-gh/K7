using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// The rows of the Discover page an account chose to see. An account that chose nothing follows
/// the default of the server, and a server without a default shows every row. Also what the
/// account chose to see of Discover itself (<see cref="DiscoveryVisibilityDto"/>), which has no
/// default on the server.
/// </summary>
public sealed class DiscoveryPreferencesService(
    IUserSettingsService userSettingsService,
    IServerSettingsService serverSettingsService)
{
    public async Task<DiscoveryPreferencesDto> GetEffectiveAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var own = Read(await userSettingsService.GetAsync(userId, UserSettingKeys.DiscoveryPreferences, cancellationToken));
        return own is not null
            ? DiscoveryPreferencesRules.Normalize(own)
            : await GetDefaultAsync(cancellationToken);
    }

    public async Task<DiscoveryPreferencesDto> GetDefaultAsync(CancellationToken cancellationToken = default) =>
        DiscoveryPreferencesRules.Normalize(
            Read(await serverSettingsService.GetAsync(ServerSettingKeys.DiscoveryPreferences, cancellationToken)));

    public Task SetAsync(Guid userId, DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        userSettingsService.SetAsync(userId, UserSettingKeys.DiscoveryPreferences, Write(preferences), cancellationToken);

    public Task RemoveAsync(Guid userId, CancellationToken cancellationToken = default) =>
        userSettingsService.RemoveAsync(userId, UserSettingKeys.DiscoveryPreferences, cancellationToken);

    public Task SetDefaultAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        serverSettingsService.SetAsync(ServerSettingKeys.DiscoveryPreferences, Write(preferences), cancellationToken);

    public Task RemoveDefaultAsync(CancellationToken cancellationToken = default) =>
        serverSettingsService.RemoveAsync(ServerSettingKeys.DiscoveryPreferences, cancellationToken);

    /// <summary>What the account chose to see of Discover. It has no default on the server.</summary>
    public async Task<DiscoveryVisibilityDto> GetVisibilityAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var json = await userSettingsService.GetAsync(userId, UserSettingKeys.DiscoveryVisibility, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
            return new DiscoveryVisibilityDto();

        try
        {
            return DiscoveryVisibilityDto.Normalize(JsonSerializer.Deserialize<DiscoveryVisibilityDto>(json));
        }
        catch (JsonException)
        {
            // A value this version cannot read counts as no choice.
            return new DiscoveryVisibilityDto();
        }
    }

    /// <summary>Keeps what the account chose to see of Discover. A choice that is the default is removed.</summary>
    public Task SetVisibilityAsync(Guid userId, DiscoveryVisibilityDto visibility, CancellationToken cancellationToken = default)
    {
        var normalized = DiscoveryVisibilityDto.Normalize(visibility);
        return normalized.IsDefault
            ? RemoveVisibilityAsync(userId, cancellationToken)
            : userSettingsService.SetAsync(userId, UserSettingKeys.DiscoveryVisibility, JsonSerializer.Serialize(normalized), cancellationToken);
    }

    public Task RemoveVisibilityAsync(Guid userId, CancellationToken cancellationToken = default) =>
        userSettingsService.RemoveAsync(userId, UserSettingKeys.DiscoveryVisibility, cancellationToken);

    private static string Write(DiscoveryPreferencesDto preferences) =>
        JsonSerializer.Serialize(DiscoveryPreferencesRules.Normalize(preferences));

    private static DiscoveryPreferencesDto? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<DiscoveryPreferencesDto>(json);
        }
        catch (JsonException)
        {
            // A value this version cannot read counts as no choice.
            return null;
        }
    }
}
