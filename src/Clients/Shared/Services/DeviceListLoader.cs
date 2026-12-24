using K7.Clients.Shared.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Services;

/// <summary>
/// The devices of one query, read page by page as the list scrolls. A server that ignores the
/// filters of the query is read whole once, then filtered here. One instance per query.
/// </summary>
public sealed class DeviceListLoader(
    IDeviceApiService api,
    GetDevicesQuery query,
    Func<Task<IReadOnlyDictionary<Guid, string>>> getUserNames)
{
    public const int PageSize = 50;
    private const int MaxPageSize = 100;

    private readonly Dictionary<int, Task<PaginatedListDto<DeviceDto>>> _pages = [];
    private Task<List<DeviceDto>>? _whole;

    /// <summary>Results of the query. Known once a range was read.</summary>
    public int TotalCount { get; private set; }

    public async Task<IReadOnlyList<DeviceDto>> GetRangeAsync(int start, int count)
    {
        if (await ReadsWholeListAsync())
        {
            var all = await GetWholeAsync();
            return all.Skip(start).Take(count).ToList();
        }

        var items = new List<DeviceDto>(count);
        var end = Math.Min(start + count, TotalCount);
        for (var page = start / PageSize; page * PageSize < end; page++)
        {
            var devices = (await GetPageAsync(page)).Items ?? [];
            var first = page * PageSize;
            items.AddRange(devices.Skip(start - first).Take(end - Math.Max(start, first)));
        }

        return items;
    }

    /// <summary>Position of a device in the list, or -1 when the list has not read it.</summary>
    public int IndexOf(Guid deviceId)
    {
        if (_whole is { IsCompletedSuccessfully: true } whole)
            return whole.Result.FindIndex(d => d.Id == deviceId);

        foreach (var (index, page) in _pages)
        {
            if (!page.IsCompletedSuccessfully || page.Result.Items is not { } items)
                continue;

            var position = items.ToList().FindIndex(d => d.Id == deviceId);
            if (position >= 0)
                return index * PageSize + position;
        }

        return -1;
    }

    /// <summary>Every device of the query, whether the list showed it or not.</summary>
    public async Task<IReadOnlyList<DeviceDto>> GetAllAsync() =>
        await ReadsWholeListAsync() ? await GetWholeAsync() : await ReadAllAsync();

    private async Task<bool> ReadsWholeListAsync()
    {
        var first = await GetPageAsync(0);
        if (first.FilteredByServer || !DeviceListFilter.NeedsRecentServer(query))
        {
            TotalCount = first.TotalCount ?? first.Items?.Count ?? 0;
            return false;
        }

        TotalCount = (await GetWholeAsync()).Count;
        return true;
    }

    private async Task<PaginatedListDto<DeviceDto>> GetPageAsync(int index)
    {
        if (!_pages.TryGetValue(index, out var page))
            _pages[index] = page = ReadPageAsync(index + 1, PageSize);

        try
        {
            return await page;
        }
        catch
        {
            // The next scroll tries again.
            _pages.Remove(index);
            throw;
        }
    }

    private async Task<List<DeviceDto>> GetWholeAsync()
    {
        var whole = _whole ??= ReadWholeAsync();
        try
        {
            return await whole;
        }
        catch
        {
            _whole = null;
            throw;
        }
    }

    private async Task<List<DeviceDto>> ReadWholeAsync()
    {
        var names = await getUserNames();
        var devices = await ReadAllAsync();
        return devices
            .Where(d => DeviceListFilter.Matches(d, query, id => names.GetValueOrDefault(id)))
            .ToList();
    }

    private async Task<List<DeviceDto>> ReadAllAsync()
    {
        var items = new List<DeviceDto>();
        for (var number = 1; ; number++)
        {
            var page = await ReadPageAsync(number, MaxPageSize);
            items.AddRange(page.Items ?? []);
            if (page.Items is not { Count: MaxPageSize } || items.Count >= page.TotalCount)
                return items;
        }
    }

    private async Task<PaginatedListDto<DeviceDto>> ReadPageAsync(int number, int size) =>
        await api.GetDevicesAsync(query with { PageNumber = number, PageSize = size, Compact = true })
        ?? new PaginatedListDto<DeviceDto> { Items = [], TotalCount = 0 };
}
