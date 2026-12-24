namespace K7.Server.Application.Common.Models;

public class PaginatedList<T>
{
    private readonly int _pageSize;

    public IReadOnlyCollection<T> Items { get; }
    public int PageNumber { get; }
    public int TotalPages { get; }
    public int TotalCount { get; }

    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;

    public PaginatedList(IReadOnlyCollection<T> items, int count, int pageNumber, int pageSize)
    {
        _pageSize = pageSize;
        PageNumber = pageNumber;
        TotalPages = (int)Math.Ceiling(count / (double)pageSize);
        TotalCount = count;
        Items = items;
    }

    /// <summary>The same page, for a type that adds what it knows about the items.</summary>
    protected PaginatedList(PaginatedList<T> page)
    {
        _pageSize = page._pageSize;
        PageNumber = page.PageNumber;
        TotalPages = page.TotalPages;
        TotalCount = page.TotalCount;
        Items = page.Items;
    }

    /// <summary>The same place in the list, with what the items of this page are shown as.</summary>
    public PaginatedList<TOther> WithItems<TOther>(IReadOnlyCollection<TOther> items) =>
        new(items, TotalCount, PageNumber, _pageSize);

    public static async Task<PaginatedList<T>> CreateAsync(IQueryable<T> source, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        pageNumber = PagingDefaults.ClampPageNumber(pageNumber);
        pageSize = PagingDefaults.ClampPageSize(pageSize);

        var count = await source.CountAsync(cancellationToken);
        var items = await source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}
