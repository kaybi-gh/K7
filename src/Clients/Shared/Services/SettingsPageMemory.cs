using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Serialization;
using K7.Shared;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.Shared.Services;

/// <summary>
/// Last answers of the server the settings pages lay themselves out with, kept on the device for
/// one account like the snapshots of My space and Explore. Each sub-page is a page of its own and
/// starts over when it opens: starting from the last answer keeps the entries of the index and
/// the rows in place while the server is asked again.
/// </summary>
public sealed class SettingsPageMemory(
    IDeviceStorageService deviceStorage,
    AuthenticationStateProvider authenticationState,
    IDiscoveryService discoveryService)
{
    /// <summary>What the last visit of this account found. Empty when nothing was kept for it.</summary>
    public async Task<Snapshot> LoadAsync() => Read(await ReadUserIdAsync());

    /// <summary>Asks the server again. A failure keeps the last answer.</summary>
    public async Task<bool> RefreshDiscoverAllowedAsync(CancellationToken cancellationToken = default)
    {
        // Read before the call: the answer belongs to the account that asked.
        var userId = await ReadUserIdAsync();
        try
        {
            var allowed = (await discoveryService.GetDiscoveryAvailabilityAsync(cancellationToken)).DiscoverAllowed;
            Save(userId, Read(userId) with { DiscoverAllowed = allowed });
            return allowed;
        }
        catch (HttpRequestException)
        {
            return Read(userId).DiscoverAllowed ?? false;
        }
    }

    public async Task SaveLanguageAsync(SettingsLanguageChoice language)
    {
        var userId = await ReadUserIdAsync();
        Save(userId, Read(userId) with { Language = language });
    }

    private Task<string?> ReadUserIdAsync() => DeviceSnapshotUser.ReadAsync(deviceStorage, authenticationState);

    private Snapshot Read(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
            return new Snapshot();

        try
        {
            var json = deviceStorage.Get(PreferenceKeys.SETTINGS_PAGES_CACHE);
            if (string.IsNullOrWhiteSpace(json))
                return new Snapshot();

            // What another account of this device was shown says nothing about this one.
            var snapshot = JsonSerializer.Deserialize(json, ClientInternalJsonContext.Default.SettingsPagesSnapshot);
            return snapshot is not null && string.Equals(snapshot.UserId, userId, StringComparison.Ordinal)
                ? snapshot
                : new Snapshot();
        }
        catch
        {
            return new Snapshot();
        }
    }

    private void Save(string? userId, Snapshot snapshot)
    {
        if (string.IsNullOrEmpty(userId))
            return;

        try
        {
            deviceStorage.Set(
                PreferenceKeys.SETTINGS_PAGES_CACHE,
                JsonSerializer.Serialize(snapshot with { UserId = userId }, ClientInternalJsonContext.Default.SettingsPagesSnapshot));
        }
        catch
        {
            // A full or private-mode storage must not break the page: it only loses the head start.
        }
    }

    public sealed record Snapshot
    {
        public string UserId { get; init; } = "";

        /// <summary>Whether the account may see Discover. Null until the server answered once.</summary>
        public bool? DiscoverAllowed { get; init; }

        /// <summary>The language of the account and the one of the server. Null until both were read.</summary>
        public SettingsLanguageChoice? Language { get; init; }
    }
}

/// <summary>What the language row of the settings shows.</summary>
public sealed record SettingsLanguageChoice(string ServerDefault, bool IsOwn);
