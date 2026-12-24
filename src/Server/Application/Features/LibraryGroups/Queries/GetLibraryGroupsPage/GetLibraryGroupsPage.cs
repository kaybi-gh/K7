using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroupsPage;

/// <summary>
/// One page of the library groups the current user sees, with their libraries. The client applies the same rules to a server without paging
/// (<c>SettingsListFilters</c>): change both together.
/// </summary>
public record GetLibraryGroupsPageQuery : IRequest<PaginatedList<LibraryGroupDto>>
{
    public Guid? Id { get; init; }
    public LibraryMediaType? MediaType { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
}

public class GetLibraryGroupsPageQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetLibraryGroupsPageQuery, PaginatedList<LibraryGroupDto>>
{
    public async Task<PaginatedList<LibraryGroupDto>> Handle(GetLibraryGroupsPageQuery request, CancellationToken cancellationToken)
    {
        var hiddenIds = currentUser.Id is { } userId
            ? await context.UserLibraryExclusions
                .Where(e => e.UserId == userId && (e.IsAdminExcluded || e.IsSelfExcluded))
                .Select(e => e.LibraryId)
                .ToListAsync(cancellationToken)
            : [];

        var query = context.LibraryGroups
            .Include(g => g.CoverPicture)
            .Include(g => g.Libraries)
            .AsSplitQuery();

        // As in the whole list: a signed-in user only gets the groups holding a library they see.
        if (currentUser.Id is not null)
            query = query.Where(g => g.Libraries.Any(l => !hiddenIds.Contains(l.Id)));

        if (request.Id is { } id)
            query = query.Where(g => g.Id == id);

        if (request.MediaType is { } mediaType)
            query = query.Where(g => g.MediaType == mediaType);

        if (request.Search?.Trim().ToLowerInvariant() is { Length: > 0 } term)
        {
            query = query.Where(g => g.Title.ToLower().Contains(term)
                || g.Libraries.Any(l => !hiddenIds.Contains(l.Id) && l.Title.ToLower().Contains(term)));
        }

        var page = await query.OrderBy(g => g.Title).ThenBy(g => g.Id)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
        return page.WithItems([.. page.Items.Select(g => g.ToLibraryGroupDto() with
        {
            Libraries = [.. g.Libraries
                .Where(l => !hiddenIds.Contains(l.Id))
                .OrderBy(l => l.Title, StringComparer.OrdinalIgnoreCase)
                .Select(l => new LibraryGroupLibraryDto { Id = l.Id, Title = l.Title, MediaType = l.MediaType })]
        })]);
    }
}
