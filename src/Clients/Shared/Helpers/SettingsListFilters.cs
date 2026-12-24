using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Scrobbling;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters of the shorter lists of the settings, for a server without paging. It already sorts them.
/// Same rules as the <c>Get...PageQueryHandler</c> of each list: change both together.
/// </summary>
public static class SettingsListFilters
{
    public static IReadOnlyList<LibraryDto> Apply(IEnumerable<LibraryDto> libraries, LibrariesPageRequest request) =>
        [.. libraries.Where(l =>
            (request.Id is null || l.Id == request.Id)
            && (request.MediaType is null || l.MediaType == request.MediaType)
            && (request.IsRemote is null || l.PeerServerId is not null == request.IsRemote)
            && Matches(request.Search, l.Title, l.RootPath, l.PeerServerName))];

    /// <param name="groups">With their libraries: see <see cref="WithLibraries"/>.</param>
    public static IReadOnlyList<LibraryGroupDto> Apply(IEnumerable<LibraryGroupDto> groups, LibraryGroupsPageRequest request) =>
        [.. groups.Where(g =>
            (request.Id is null || g.Id == request.Id)
            && (request.MediaType is null || g.MediaType == request.MediaType)
            && Matches(request.Search, [g.Title, .. (g.Libraries ?? []).Select(l => l.Title)]))];

    public static IReadOnlyList<NotificationRuleDto> Apply(IEnumerable<NotificationRuleDto> rules, NotificationRulesPageRequest request) =>
        [.. rules.Where(r =>
            (request.Id is null || r.Id == request.Id)
            && (request.IsEnabled is null || r.IsEnabled == request.IsEnabled)
            && Matches(request.Search, r.Name))];

    public static IReadOnlyList<ContentRestrictionProfileDto> Apply(
        IEnumerable<ContentRestrictionProfileDto> profiles, RestrictionProfilesPageRequest request) =>
        [.. profiles.Where(p =>
            (request.Id is null || p.Id == request.Id)
            && (request.InUse is null || p.UserCount > 0 == request.InUse)
            && Matches(request.Search, p.Name, p.Description))];

    public static IReadOnlyList<UserScrobblerAccountDto> Apply(
        IEnumerable<UserScrobblerAccountDto> accounts, ScrobblerAccountsPageRequest request) =>
        [.. accounts.Where(a =>
            (request.Id is null || a.Id == request.Id)
            && (request.IsEnabled is null || a.IsEnabled == request.IsEnabled)
            && (Matches(request.Search, a.DisplayName)
                // "Last.fm" on screen, LastFm here.
                || (request.Search?.Replace(".", "").Replace(" ", "") is { Length: > 0 } service
                    && a.Provider.Contains(service, StringComparison.OrdinalIgnoreCase))))];

    /// <summary>A group as the paged list sends it, for a server that only sends the ids of its libraries.</summary>
    public static LibraryGroupDto WithLibraries(LibraryGroupDto group, IEnumerable<LibraryDto> libraries) => group with
    {
        Libraries = [.. libraries
            .Where(l => group.LibraryIds.Contains(l.Id))
            .OrderBy(l => l.Title, StringComparer.OrdinalIgnoreCase)
            .Select(l => new LibraryGroupLibraryDto { Id = l.Id, Title = l.Title, MediaType = l.MediaType })]
    };

    private static bool Matches(string? search, params IEnumerable<string?> values) =>
        string.IsNullOrWhiteSpace(search)
        || values.Any(v => v is not null && v.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
}
