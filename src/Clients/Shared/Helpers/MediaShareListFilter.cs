using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Shares;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters and the sort of the shares, for a server without paging. Same rules as
/// <c>GetMediaSharesPageQueryHandler</c>: change both together.
/// </summary>
public static class MediaShareListFilter
{
    public static IReadOnlyList<MediaShareDto> Apply(IEnumerable<MediaShareDto> shares, MediaSharesPageRequest request)
    {
        var search = request.Search?.Trim();
        var kept = shares.Where(s =>
            (request.CreatorId is null || s.CreatedByUserId == request.CreatorId)
            && (request.Status is null || s.Status == request.Status)
            && (request.MediaType is null || s.MediaType == request.MediaType)
            && (string.IsNullOrEmpty(search)
                || Contains(s.Label, search)
                || Contains(s.MediaTitle, search)
                || Contains(s.MediaSubtitle, search)
                || Contains(s.CreatedByName, search)));

        return request.Sort switch
        {
            MediaSharesOrderingOption.CreatedAsc => [.. kept.OrderBy(s => s.CreatedAt)],
            MediaSharesOrderingOption.LastAccessedDesc =>
                [.. kept.OrderByDescending(s => s.LastAccessedAt).ThenByDescending(s => s.CreatedAt)],
            _ => [.. kept.OrderByDescending(s => s.CreatedAt)]
        };
    }

    private static bool Contains(string? value, string search) =>
        value is not null && value.Contains(search, StringComparison.OrdinalIgnoreCase);
}
