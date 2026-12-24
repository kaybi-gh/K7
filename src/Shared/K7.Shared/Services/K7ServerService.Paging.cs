using System.Globalization;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Scrobbling;
using K7.Shared.Extensions;
using K7.Shared.Json;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    public Task<PaginatedListDto<LibraryDto>> GetLibrariesPageAsync(
        LibrariesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<LibraryDto>("api/libraries", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["id"] = request.Id?.ToString(),
            ["mediaType"] = request.MediaType?.ToString(),
            ["isRemote"] = request.IsRemote is { } isRemote ? (isRemote ? "true" : "false") : null,
            ["search"] = request.Search
        }, cancellationToken);

    public Task<PaginatedListDto<LibraryGroupDto>> GetLibraryGroupsPageAsync(
        LibraryGroupsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<LibraryGroupDto>("api/library-groups", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["id"] = request.Id?.ToString(),
            ["mediaType"] = request.MediaType?.ToString(),
            ["search"] = request.Search
        }, cancellationToken);

    public Task<PaginatedListDto<NotificationRuleDto>> GetNotificationRulesPageAsync(
        NotificationRulesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<NotificationRuleDto>("api/notifications/rules", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["id"] = request.Id?.ToString(),
            ["isEnabled"] = request.IsEnabled is { } isEnabled ? (isEnabled ? "true" : "false") : null,
            ["search"] = request.Search
        }, cancellationToken);

    public Task<PaginatedListDto<ContentRestrictionProfileDto>> GetContentRestrictionProfilesPageAsync(
        RestrictionProfilesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<ContentRestrictionProfileDto>("api/restriction-profiles", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["id"] = request.Id?.ToString(),
            ["inUse"] = request.InUse is { } inUse ? (inUse ? "true" : "false") : null,
            ["search"] = request.Search
        }, cancellationToken);

    public Task<PaginatedListDto<UserScrobblerAccountDto>> GetAccountsPageAsync(
        ScrobblerAccountsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        GetArrayPageAsync<UserScrobblerAccountDto>("api/scrobbling/accounts", pageNumber, pageSize, new Dictionary<string, string?>
        {
            ["id"] = request.Id?.ToString(),
            ["isEnabled"] = request.IsEnabled is { } isEnabled ? (isEnabled ? "true" : "false") : null,
            ["search"] = request.Search
        }, cancellationToken);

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
