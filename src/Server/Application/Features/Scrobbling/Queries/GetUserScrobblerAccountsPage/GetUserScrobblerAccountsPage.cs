using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Scrobbling.Queries.GetUserScrobblerAccounts;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Scrobbling;

namespace K7.Server.Application.Features.Scrobbling.Queries.GetUserScrobblerAccountsPage;

/// <summary>
/// One page of the scrobbling accounts of the current user. The client applies the same rules to a server without paging
/// (<c>SettingsListFilters</c>): change both together.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetUserScrobblerAccountsPageQuery : IRequest<PaginatedList<UserScrobblerAccountDto>>
{
    public Guid? Id { get; init; }
    public bool? IsEnabled { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
}

public class GetUserScrobblerAccountsPageQueryHandler(
    IApplicationDbContext context,
    IUser user,
    IScrobbleConfigProtector protector)
    : IRequestHandler<GetUserScrobblerAccountsPageQuery, PaginatedList<UserScrobblerAccountDto>>
{
    public async Task<PaginatedList<UserScrobblerAccountDto>> Handle(
        GetUserScrobblerAccountsPageQuery request, CancellationToken cancellationToken)
    {
        var userId = user.Id!.Value;
        var query = context.UserScrobblerAccounts.Where(a => a.UserId == userId);

        if (request.Id is { } id)
            query = query.Where(a => a.Id == id);

        if (request.IsEnabled is { } isEnabled)
            query = query.Where(a => a.IsEnabled == isEnabled);

        if (request.Search?.Trim() is { Length: > 0 } search)
        {
            var term = search.ToLowerInvariant();
            // "Last.fm" on screen, LastFm here.
            var service = search.Replace(".", "").Replace(" ", "");
            var providers = Enum.GetValues<ScrobblerProvider>()
                .Where(p => service.Length > 0 && p.ToString().Contains(service, StringComparison.OrdinalIgnoreCase))
                .ToList();
            query = query.Where(a => (a.DisplayName != null && a.DisplayName.ToLower().Contains(term))
                || providers.Contains(a.Provider));
        }

        var page = await query.OrderBy(a => a.Created).ThenBy(a => a.Id)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
        return page.WithItems([.. page.Items.Select(a => GetUserScrobblerAccountsQueryHandler.ToDto(a, protector))]);
    }
}
