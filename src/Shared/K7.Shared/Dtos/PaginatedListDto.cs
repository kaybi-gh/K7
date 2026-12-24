using System.Text.Json.Serialization;

namespace K7.Shared.Dtos;

public sealed record PaginatedListDto<T>
{
    public IReadOnlyCollection<T>? Items { get; init; }
    public int? PageNumber { get; init; }
    public int? TotalPages { get; init; }
    public int? TotalCount { get; init; }

    /// <summary>
    /// Set by the client from <see cref="PagingHeaders.TotalCount"/>: the server knows every filter
    /// it was sent. False for a server that predates them and returned an unfiltered page.
    /// </summary>
    [JsonIgnore]
    public bool FilteredByServer { get; init; }

    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;
}
