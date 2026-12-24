using System.Globalization;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Json;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    /// <summary>
    /// One page of a route that answers with an array. A server that predates its paging sends the whole
    /// list without the header: <see cref="PaginatedListDto{T}.FilteredByServer"/> is then false.
    /// </summary>
    private async Task<PaginatedListDto<T>> GetArrayPageAsync<T>(
        string route,
        int pageNumber,
        int pageSize,
        IEnumerable<KeyValuePair<string, string?>> filters,
        CancellationToken cancellationToken)
    {
        var query = filters
            .Append(new("pageNumber", pageNumber.ToString(CultureInfo.InvariantCulture)))
            .Append(new("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)));
        using var response = await HttpClient.GetAsync(QueryBuilderHelper.AddQueryParameters(route, query), cancellationToken);
        response.EnsureSuccessStatusCode();
        var items = await response.Content.ReadFromK7JsonAsync<List<T>>(_serializerOptions, cancellationToken) ?? [];
        var total = response.Headers.TryGetValues(PagingHeaders.TotalCount, out var values)
            && int.TryParse(values.FirstOrDefault(), CultureInfo.InvariantCulture, out var count)
                ? count
                : (int?)null;
        return new PaginatedListDto<T>
        {
            Items = items,
            PageNumber = pageNumber,
            TotalCount = total ?? items.Count,
            FilteredByServer = total is not null
        };
    }
}
