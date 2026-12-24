using K7.Shared.Dtos.Requests;
using K7.Shared.Extensions;

namespace K7.Shared.QueryBuilders;

public static class GetDevicesQueryUriBuilder
{
    public const string Route = "/api/devices";

    public static string Build(GetDevicesQuery? query)
    {
        if (query == null)
        {
            query = new();
        }

        var queryParams = new Dictionary<string, string?>
        {
            { nameof(query.PageNumber), $"{query.PageNumber}" },
            { nameof(query.PageSize), $"{query.PageSize}" }
        };

        if (query.Ids?.Length > 0)
        {
            queryParams.Add(nameof(query.Ids), string.Join(",", query.Ids));
        }

        if (query.UserIds?.Length > 0)
        {
            queryParams.Add(nameof(query.UserIds), string.Join(",", query.UserIds));
        }

        if (query.ClientTypes?.Count > 0)
        {
            queryParams.Add(nameof(query.ClientTypes), string.Join(",", query.ClientTypes));
        }

        if (query.DeviceTypes?.Count > 0)
        {
            queryParams.Add(nameof(query.DeviceTypes), string.Join(",", query.DeviceTypes));
        }

        if (query.OperatingSystems?.Count > 0)
        {
            queryParams.Add(nameof(query.OperatingSystems), string.Join(",", query.OperatingSystems));
        }

        if (query.InstallSources?.Count > 0)
        {
            queryParams.Add(nameof(query.InstallSources), string.Join(",", query.InstallSources));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            queryParams.Add(nameof(query.Search), query.Search.Trim());
        }

        if (query.OutdatedOnly == true)
        {
            queryParams.Add(nameof(query.OutdatedOnly), "true");
        }

        if (query.ExcludeShareVisitors == true)
        {
            queryParams.Add(nameof(query.ExcludeShareVisitors), "true");
        }

        if (query.Compact == true)
        {
            queryParams.Add(nameof(query.Compact), "true");
        }

        if (query.OrderBy?.Count > 0)
        {
            queryParams.Add(nameof(query.OrderBy), string.Join(",", query.OrderBy));
        }

        return QueryBuilderHelper.AddQueryParameters(Route, queryParams);
    }
}
