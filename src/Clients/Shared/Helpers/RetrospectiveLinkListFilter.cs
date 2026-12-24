using System.Globalization;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters and the sort of the retrospective links, for a server without paging. Same rules as
/// <c>GetRetrospectiveLinksPageQueryHandler</c>: change both together.
/// </summary>
public static class RetrospectiveLinkListFilter
{
    /// <param name="userName">Name of the user the list is filtered on: these servers only send names.</param>
    public static IReadOnlyList<RetrospectiveLinkDto> Apply(
        IEnumerable<RetrospectiveLinkDto> links, RetrospectiveLinksPageRequest request, string? userName)
    {
        var search = request.Search?.Trim();
        int? year = int.TryParse(search, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var kept = links.Where(l =>
            (request.UserId is null || (l.OwnerId is { } owner ? owner == request.UserId : l.OwnerDisplayName == userName))
            && (request.Status is null || l.Status == request.Status)
            && (string.IsNullOrEmpty(search)
                || (l.OwnerDisplayName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                || (year is not null && l.From.Year <= year && l.To.Year >= year)));

        return request.Sort switch
        {
            RetrospectiveLinksOrderingOption.CreatedAsc => [.. kept.OrderBy(l => l.Created)],
            RetrospectiveLinksOrderingOption.LastAccessedDesc =>
                [.. kept.OrderByDescending(l => l.LastAccessedAt).ThenByDescending(l => l.Created)],
            _ => [.. kept.OrderByDescending(l => l.Created)]
        };
    }
}
