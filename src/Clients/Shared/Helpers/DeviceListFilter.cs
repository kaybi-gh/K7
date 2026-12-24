using K7.Server.Domain.Common;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters a server that predates them ignores, applied to the devices already read. Same rules
/// as <c>GetDevicesQueryHandler</c>: change both together.
/// </summary>
public static class DeviceListFilter
{
    /// <summary>The query uses a filter older servers do not know.</summary>
    public static bool NeedsRecentServer(GetDevicesQuery query) =>
        !string.IsNullOrWhiteSpace(query.Search)
        || query.OutdatedOnly == true
        || query.ExcludeShareVisitors == true
        || query.InstallSources is { Count: > 0 };

    public static bool Matches(DeviceDto device, GetDevicesQuery query, Func<Guid, string?> userName)
    {
        if (query.OutdatedOnly == true && !device.IsOutdated)
            return false;

        if (query.ExcludeShareVisitors == true && IsShareVisitor(device))
            return false;

        if (query.InstallSources is { Count: > 0 } sources
            && !sources.Contains(AppInstallSources.Classify(device.InstallSource)))
        {
            return false;
        }

        var search = query.Search?.Trim();
        return string.IsNullOrEmpty(search)
            || Contains(device.DeviceName)
            || Contains(device.OperatingSystemVersion)
            || Contains(device.AppVersion)
            || Contains(device.NativeDeviceDetails?.RawModel)
            || Contains(device.NativeDeviceDetails?.RawManufacturer)
            || Contains(device.WebDeviceDetails?.RawBrowserName)
            || device.Users.Any(u => Contains(userName(u.Id)));

        bool Contains(string? value) =>
            value is not null && value.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsShareVisitor(DeviceDto device) =>
        device.DeviceName == ShareVisitorDevice.Name && device.Users.Count == 0;
}
