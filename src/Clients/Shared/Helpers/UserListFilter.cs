using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters and the sort of the accounts, for a server without paging. Same rules as
/// <c>GetUsersPageQueryHandler</c>: change both together.
/// </summary>
public static class UserListFilter
{
    public static IReadOnlyList<UserDto> Apply(IEnumerable<UserDto> users, UsersPageRequest request, DateTimeOffset now)
    {
        var search = request.Search?.Trim();
        var since = request.InactiveDays is { } days ? now.AddDays(-days) : (DateTimeOffset?)null;
        var kept = users.Where(u =>
            (request.Ids is null || request.Ids.Contains(u.Id))
            && (request.Role is null || u.Role == request.Role)
            && (request.IsActive is null || u.IsActive == request.IsActive)
            && (since is null || (u.LastSeen ?? u.Created) < since)
            && (string.IsNullOrEmpty(search)
                || Contains(u.UserName, search)
                || Contains(u.DisplayName, search)
                || Contains(u.Email, search)));

        return request.Sort switch
        {
            UsersOrderingOption.CreatedDesc => [.. kept.OrderByDescending(u => u.Created)],
            UsersOrderingOption.Name =>
                [.. kept.OrderBy(u => u.UserName ?? u.DisplayName ?? "", StringComparer.OrdinalIgnoreCase)],
            UsersOrderingOption.LastSeenDesc => [.. kept.OrderByDescending(u => u.LastSeen).ThenBy(u => u.Created)],
            _ => [.. kept.OrderBy(u => u.Created)]
        };
    }

    private static bool Contains(string? value, string search) =>
        value is not null && value.Contains(search, StringComparison.OrdinalIgnoreCase);
}
