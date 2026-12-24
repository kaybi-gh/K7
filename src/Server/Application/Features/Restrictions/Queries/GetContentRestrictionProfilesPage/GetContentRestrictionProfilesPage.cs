using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Restrictions;

namespace K7.Server.Application.Features.Restrictions.Queries.GetContentRestrictionProfilesPage;

/// <summary>
/// One page of the content restriction profiles. The client applies the same rules to a server without paging
/// (<c>SettingsListFilters</c>): change both together.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetContentRestrictionProfilesPageQuery : IRequest<PaginatedList<ContentRestrictionProfile>>
{
    public Guid? Id { get; init; }
    public bool? InUse { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
}

public class GetContentRestrictionProfilesPageQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetContentRestrictionProfilesPageQuery, PaginatedList<ContentRestrictionProfile>>
{
    public Task<PaginatedList<ContentRestrictionProfile>> Handle(
        GetContentRestrictionProfilesPageQuery request, CancellationToken cancellationToken)
    {
        IQueryable<ContentRestrictionProfile> query = context.ContentRestrictionProfiles.Include(p => p.Users);

        if (request.Id is { } id)
            query = query.Where(p => p.Id == id);

        if (request.InUse is { } inUse)
            query = query.Where(p => p.Users.Any() == inUse);

        if (request.Search?.Trim().ToLowerInvariant() is { Length: > 0 } term)
        {
            query = query.Where(p => p.Name.ToLower().Contains(term)
                || (p.Description != null && p.Description.ToLower().Contains(term)));
        }

        return query.OrderBy(p => p.Name).ThenBy(p => p.Id)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
    }
}
