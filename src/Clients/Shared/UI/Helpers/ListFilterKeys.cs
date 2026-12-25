namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Where the lists read on scroll remember their filters on the device. A new one also goes in
/// <see cref="K7.Clients.Shared.UI.Components.Dialogs.DeviceSettingsDialog"/>.
/// </summary>
public static class ListFilterKeys
{
    public const string AdminDevices = "admin.devices";
    public const string AdminLibraries = "admin.libraries";
    public const string AdminLibraryGroups = "admin.library-groups";
    public const string AdminNotifications = "admin.notifications";
    public const string AdminReports = "admin.reports";
    public const string AdminRequests = "admin.requests";
    public const string AdminRestrictions = "admin.restrictions";
    public const string AdminRetrospectives = "admin.retrospectives";
    public const string AdminShares = "admin.shares";
    public const string AdminUsers = "admin.users";
    public const string MyRequests = "my.requests";
    public const string MyShares = "my-space.shares";
    public const string Scrobbling = "settings.scrobbling";

    public static IReadOnlyList<string> All { get; } =
    [
        AdminDevices, AdminLibraries, AdminLibraryGroups, AdminNotifications, AdminReports, AdminRequests,
        AdminRestrictions, AdminRetrospectives, AdminShares, AdminUsers, MyRequests, MyShares, Scrobbling
    ];
}
