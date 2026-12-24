using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Users.Queries.GetUsers;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;

namespace K7.Server.Application.Features.Users.Queries.GetUsersPage;

public record GetUsersPageResult(PaginatedList<UserDto> Page, Dictionary<Guid, Guid> AvatarPictureIds);

/// <summary>
/// One page of the accounts. The client applies the same rules to a server without paging
/// (<c>UserListFilter</c>): change both together.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetUsersPageQuery : IRequest<GetUsersPageResult>
{
    /// <summary>Only these accounts.</summary>
    public IReadOnlyList<Guid>? Ids { get; init; }

    public string? Role { get; init; }
    public bool? IsActive { get; init; }

    /// <summary>
    /// Only the accounts that did not use the server for this many days. One that was never seen counts
    /// from its creation.
    /// </summary>
    public int? InactiveDays { get; init; }

    public string? Search { get; init; }
    public UsersOrderingOption Sort { get; init; }

    /// <summary>See <see cref="GetUsersQuery.IncludeSystemUsers"/>.</summary>
    public bool IncludeSystemUsers { get; init; }

    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetUsersPageQueryHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    ISender sender,
    TimeProvider timeProvider)
    : IRequestHandler<GetUsersPageQuery, GetUsersPageResult>
{
    /// <summary>
    /// Names, emails and roles live in the identity store, out of reach of a query on the accounts. The
    /// filters and the sort run on a few columns of each account, and only a page is read in full.
    /// </summary>
    public async Task<GetUsersPageResult> Handle(GetUsersPageQuery request, CancellationToken cancellationToken)
    {
        var query = context.Users.AsNoTracking();
        if (request.Ids is { } ids)
        {
            var wanted = ids.ToList();
            query = query.Where(u => wanted.Contains(u.Id));
        }

        if (request.IsActive is { } isActive)
            query = query.Where(u => u.IsActive == isActive);

        if (request.InactiveDays is { } days)
        {
            var since = timeProvider.GetUtcNow().AddDays(-Math.Clamp(days, 0, 36_500));
            query = query.Where(u => u.LastSeen != null ? u.LastSeen < since : u.Created < since);
        }

        var rows = await query
            .Select(u => new Row(u.Id, u.IdentityUserId, u.DisplayName, u.Created, u.LastSeen))
            .ToListAsync(cancellationToken);

        var identityIds = rows.Where(r => r.IdentityUserId is not null).Select(r => r.IdentityUserId!).ToList();
        var roles = await identityService.GetRolesAsync(identityIds);
        var kept = rows.Where(r =>
        {
            var role = (r.IdentityUserId is { } id ? roles.GetValueOrDefault(id)?.FirstOrDefault() : null) ?? Roles.Guest;
            return (request.IncludeSystemUsers || role != Roles.ShareVisitor)
                && (request.Role is null || role == request.Role);
        });

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search) || request.Sort == UsersOrderingOption.Name)
        {
            var names = await identityService.GetUserNamesAsync(identityIds);
            string? NameOf(Row row) => row.IdentityUserId is { } id ? names.GetValueOrDefault(id) : null;
            if (!string.IsNullOrEmpty(search))
            {
                var emails = await identityService.GetEmailsAsync(identityIds);
                kept = kept.Where(r => Matches(NameOf(r)) || Matches(r.DisplayName)
                    || (r.IdentityUserId is { } id && Matches(emails.GetValueOrDefault(id))));
            }

            if (request.Sort == UsersOrderingOption.Name)
                kept = kept.OrderBy(r => NameOf(r) ?? r.DisplayName ?? "", StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id);
        }

        // The id settles ties: without it an account could show on two pages, or on none.
        kept = request.Sort switch
        {
            UsersOrderingOption.Name => kept,
            UsersOrderingOption.CreatedDesc => kept.OrderByDescending(r => r.Created).ThenByDescending(r => r.Id),
            UsersOrderingOption.LastSeenDesc => kept.OrderByDescending(r => r.LastSeen).ThenBy(r => r.Created).ThenBy(r => r.Id),
            _ => kept.OrderBy(r => r.Created).ThenBy(r => r.Id)
        };

        var order = kept.Select(r => r.Id).ToList();
        var pageSize = PagingDefaults.ClampPageSize(request.PageSize);
        var pageNumber = PagingDefaults.ClampPageNumber(request.PageNumber);
        var pageIds = order.Skip((int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue)).Take(pageSize).ToList();

        var read = await sender.Send(
            new GetUsersQuery { Ids = pageIds, IncludeSystemUsers = request.IncludeSystemUsers }, cancellationToken);
        var byId = read.Users.ToDictionary(u => u.Id);
        List<UserDto> users = [.. pageIds.Where(byId.ContainsKey).Select(id => byId[id])];
        return new(new PaginatedList<UserDto>(users, order.Count, pageNumber, pageSize), read.AvatarPictureIds);

        bool Matches(string? value) => value is not null && value.Contains(search!, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Row(Guid Id, string? IdentityUserId, string? DisplayName, DateTimeOffset Created, DateTimeOffset? LastSeen);
}
