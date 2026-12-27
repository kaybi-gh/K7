using K7.Clients.Shared.Interfaces;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Where the pages remember their filters on the device. The one of a list read on scroll also goes in
/// <see cref="K7.Clients.Shared.UI.Components.Dialogs.DeviceSettingsDialog"/>.
/// </summary>
public static class ListFilterKeys
{
    public const string AdminBackgroundTasks = "admin.background-tasks";
    public const string AdminDevices = "admin.devices";
    public const string AdminDiagnosticsDetails = "admin.diagnostics.details";
    public const string AdminLibraries = "admin.libraries";
    public const string AdminLibraryGroups = "admin.library-groups";
    public const string AdminNotifications = "admin.notifications";
    public const string AdminPlaybackHistory = "admin.playback-history";
    public const string AdminReports = "admin.reports";
    public const string AdminRequests = "admin.requests";
    public const string AdminRestrictions = "admin.restrictions";
    public const string AdminRetrospectives = "admin.retrospectives";
    public const string AdminShares = "admin.shares";
    public const string AdminStats = "admin.stats";
    public const string AdminUsers = "admin.users";
    public const string MyCollections = "my-space-collections";
    public const string MyHistory = "my-space.history";
    public const string MyPlaylists = "my-space-playlists";
    public const string MyRequests = "my.requests";
    public const string MyReviews = "my-space-reviews";
    public const string MyShares = "my-space.shares";
    public const string MyStats = "my-space.stats";
    public const string Scrobbling = "settings.scrobbling";
    public const string UserProfile = "user-profile";

    /// <summary>All but the library groups, which have a key each.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        AdminBackgroundTasks, AdminDevices, AdminDiagnosticsDetails, AdminLibraries, AdminLibraryGroups,
        AdminNotifications, AdminPlaybackHistory, AdminReports, AdminRequests, AdminRestrictions,
        AdminRetrospectives, AdminShares, AdminStats, AdminUsers, MyCollections, MyHistory, MyPlaylists,
        MyRequests, MyReviews, MyShares, MyStats, Scrobbling, UserProfile
    ];

    public static string LibraryGroup(string id) => $"library-group.{id}";

    /// <summary>Forgets the filters of every page.</summary>
    public static async Task ClearAllAsync(
        IPageFilterStorage storage, ILibraryService libraries, CancellationToken cancellationToken = default)
    {
        foreach (var key in All)
            await storage.ClearAsync(key, cancellationToken);

        try
        {
            foreach (var group in await libraries.GetLibraryGroupsAsync(cancellationToken))
                await storage.ClearAsync(LibraryGroup(group.Id.ToString()), cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Without the server the groups are not known. The rest of the device is still cleared.
        }
    }
}
