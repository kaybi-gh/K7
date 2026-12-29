using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Services;
using K7.Shared.Dtos.Entities;

namespace K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroups;

public record GetLibraryGroupsQuery : IRequest<IEnumerable<LibraryGroupDto>>;

public class GetLibraryGroupsQueryHandler(IApplicationDbContext context, IUser currentUser, BackdropPicker backdrops)
    : IRequestHandler<GetLibraryGroupsQuery, IEnumerable<LibraryGroupDto>>
{
    public async Task<IEnumerable<LibraryGroupDto>> Handle(GetLibraryGroupsQuery request, CancellationToken cancellationToken)
    {
        var query = context.LibraryGroups
            .AsNoTracking()
            .Include(g => g.CoverPicture)
            .Include(g => g.Libraries)
            .AsQueryable();

        if (currentUser.Id is { } userId)
        {
            var excludedLibraryIds = context.UserLibraryExclusions
                .Where(e => e.UserId == userId && (e.IsAdminExcluded || e.IsSelfExcluded))
                .Select(e => e.LibraryId);

            query = query.Where(g => g.Libraries.Any(l => !excludedLibraryIds.Contains(l.Id)));
        }

        var groups = await query.OrderBy(g => g.Title).ToListAsync(cancellationToken);
        var picks = await backdrops.ForGroupsAsync(groups, cancellationToken);
        return [.. groups.Select(g => g.ToLibraryGroupDto(picks.GetValueOrDefault(g.Id)))];
    }
}
