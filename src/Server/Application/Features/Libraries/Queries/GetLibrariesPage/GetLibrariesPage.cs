using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Libraries.Queries.GetLibrariesPage;

/// <summary>
/// One page of the libraries the current user sees. The client applies the same rules to a server without paging
/// (<c>SettingsListFilters</c>): change both together.
/// </summary>
public record GetLibrariesPageQuery : IRequest<PaginatedList<Library>>
{
    public Guid? Id { get; init; }
    public LibraryMediaType? MediaType { get; init; }
    public bool? IsRemote { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
}

public class GetLibrariesPageQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetLibrariesPageQuery, PaginatedList<Library>>
{
    public Task<PaginatedList<Library>> Handle(GetLibrariesPageQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Library> query = context.Libraries.Include(l => l.PeerServer);

        if (currentUser.Id is { } userId)
        {
            var excludedLibraryIds = context.UserLibraryExclusions
                .Where(e => e.UserId == userId && (e.IsAdminExcluded || e.IsSelfExcluded))
                .Select(e => e.LibraryId);
            query = query.Where(l => !excludedLibraryIds.Contains(l.Id));
        }

        if (request.Id is { } id)
            query = query.Where(l => l.Id == id);

        if (request.MediaType is { } mediaType)
            query = query.Where(l => l.MediaType == mediaType);

        if (request.IsRemote is { } isRemote)
            query = query.Where(l => (l.PeerServerId != null) == isRemote);

        if (request.Search?.Trim().ToLowerInvariant() is { Length: > 0 } term)
        {
            query = query.Where(l => l.Title.ToLower().Contains(term)
                || (l.RootPath != null && l.RootPath.ToLower().Contains(term))
                || (l.PeerServer != null && l.PeerServer.Name.ToLower().Contains(term)));
        }

        return query.OrderBy(l => l.Title).ThenBy(l => l.Id)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
    }
}
