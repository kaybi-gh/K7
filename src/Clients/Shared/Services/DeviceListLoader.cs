using K7.Clients.Shared.Helpers;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Services;

/// <summary>The devices of one query. See <see cref="PagedListLoader{TItem}"/>.</summary>
public sealed class DeviceListLoader(
    IDeviceApiService api,
    GetDevicesQuery query,
    Func<Task<IReadOnlyDictionary<Guid, string>>> getUserNames)
    : PagedListLoader<DeviceDto>(
        (number, size) => api.GetDevicesAsync(query with { PageNumber = number, PageSize = size, Compact = true }),
        device => device.Id.ToString("N"),
        DeviceListFilter.NeedsRecentServer(query) ? devices => FilterAsync(devices, query, getUserNames) : null)
{
    private static async Task<IReadOnlyList<DeviceDto>> FilterAsync(
        IReadOnlyList<DeviceDto> devices,
        GetDevicesQuery query,
        Func<Task<IReadOnlyDictionary<Guid, string>>> getUserNames)
    {
        var names = await getUserNames();
        return devices
            .Where(d => DeviceListFilter.Matches(d, query, id => names.GetValueOrDefault(id)))
            .ToList();
    }
}
