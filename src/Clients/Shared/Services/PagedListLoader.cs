using K7.Shared.Dtos;

namespace K7.Clients.Shared.Services;

/// <summary>
/// The results of one query, read page by page as a list scrolls. One instance per query. A server
/// that ignores the filters of the query is read whole once, then filtered and sorted here.
/// </summary>
/// <param name="readPage">Reads one page: its number, from 1, and its size.</param>
/// <param name="keyOf">What tells an item apart from the others.</param>
/// <param name="filterWhole">
/// What the server does to the list, for one that does not know how. Null when every server does.
/// </param>
public class PagedListLoader<TItem>(
    Func<int, int, Task<PaginatedListDto<TItem>?>> readPage,
    Func<TItem, string> keyOf,
    Func<IReadOnlyList<TItem>, Task<IReadOnlyList<TItem>>>? filterWhole = null)
{
    public const int PageSize = 50;
    private const int MaxPageSize = 100;

    private readonly Dictionary<int, Task<PaginatedListDto<TItem>>> _pages = [];
    private Task<IReadOnlyList<TItem>>? _whole;

    /// <summary>Results of the query. Known once a range was read.</summary>
    public int TotalCount { get; private set; }

    public async Task<IReadOnlyList<TItem>> GetRangeAsync(int start, int count)
    {
        if (await ReadsWholeListAsync())
        {
            var all = await GetWholeAsync();
            return all.Skip(start).Take(count).ToList();
        }

        var items = new List<TItem>(count);
        var end = Math.Min(start + count, TotalCount);
        for (var page = start / PageSize; page * PageSize < end; page++)
        {
            var read = (await GetPageAsync(page)).Items ?? [];
            var first = page * PageSize;
            items.AddRange(read.Skip(start - first).Take(end - Math.Max(start, first)));
        }

        ReadAhead(end);
        return items;
    }

    /// <summary>Position of an item in the list, or -1 when the list has not read it.</summary>
    public int IndexOf(string key) => Locate(key).Index;

    /// <summary>The item of this key when the list already read it.</summary>
    public TItem? Find(string key) => Locate(key).Item;

    /// <summary>Every item of the query, whether the list showed it or not.</summary>
    public async Task<IReadOnlyList<TItem>> GetAllAsync() =>
        await ReadsWholeListAsync() ? await GetWholeAsync() : await ReadAllAsync();

    private (int Index, TItem? Item) Locate(string key)
    {
        if (_whole is { IsCompletedSuccessfully: true } whole)
            return Search(whole.Result, 0);

        foreach (var (index, page) in _pages)
        {
            if (page.IsCompletedSuccessfully
                && Search(page.Result.Items ?? [], index * PageSize) is { Index: >= 0 } found)
            {
                return found;
            }
        }

        return (-1, default);

        (int Index, TItem? Item) Search(IEnumerable<TItem> items, int offset)
        {
            foreach (var item in items)
            {
                if (keyOf(item) == key)
                    return (offset, item);
                offset++;
            }

            return (-1, default);
        }
    }

    private async Task<bool> ReadsWholeListAsync()
    {
        var first = await GetPageAsync(0);
        if (first.FilteredByServer || filterWhole is null)
        {
            TotalCount = first.TotalCount ?? first.Items?.Count ?? 0;
            return false;
        }

        TotalCount = (await GetWholeAsync()).Count;
        return true;
    }

    /// <summary>
    /// Asks for the next page once the list comes near it. A held arrow key would otherwise reach lines
    /// that are not there yet, and lose its place on a slow server.
    /// </summary>
    private void ReadAhead(int end)
    {
        var next = (end + PageSize / 2) / PageSize;
        if (end > 0 && next * PageSize < TotalCount && !_pages.ContainsKey(next))
            _ = ReadAsync(next);

        async Task ReadAsync(int page)
        {
            try
            {
                await GetPageAsync(page);
            }
            catch
            {
                // The list asks again, and shows the error, when it gets there.
            }
        }
    }

    private async Task<PaginatedListDto<TItem>> GetPageAsync(int index)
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

    private async Task<IReadOnlyList<TItem>> GetWholeAsync()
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

    private async Task<IReadOnlyList<TItem>> ReadWholeAsync()
    {
        // A server without paging already sent the whole list as its first page.
        var first = await GetPageAsync(0);
        var all = first.Items is { } items && items.Count >= first.TotalCount
            ? [.. items]
            : await ReadAllAsync();
        return await filterWhole!(all);
    }

    private async Task<IReadOnlyList<TItem>> ReadAllAsync()
    {
        var items = new List<TItem>();
        for (var number = 1; ; number++)
        {
            var page = await ReadPageAsync(number, MaxPageSize);
            items.AddRange(page.Items ?? []);
            if (page.Items is not { Count: MaxPageSize } || items.Count >= page.TotalCount)
                return items;
        }
    }

    private async Task<PaginatedListDto<TItem>> ReadPageAsync(int number, int size) =>
        await readPage(number, size) ?? new PaginatedListDto<TItem> { Items = [], TotalCount = 0 };
}
