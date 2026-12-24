using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;

namespace K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveLinksPage;

/// <summary>
/// One page of the public retrospective links of every user, for the administrators. The client applies
/// the same rules to a server without paging (<c>RetrospectiveLinkListFilter</c>): change both together.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetRetrospectiveLinksPageQuery : IRequest<PaginatedList<RetrospectiveLinkDto>>
{
    /// <summary>Only this link.</summary>
    public Guid? Id { get; init; }

    public Guid? UserId { get; init; }
    public RetrospectiveLinkStatus? Status { get; init; }

    /// <summary>The name of the owner, or a year of the period.</summary>
    public string? Search { get; init; }

    public RetrospectiveLinksOrderingOption Sort { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetRetrospectiveLinksPageQueryHandler(
    IApplicationDbContext context,
    AccountNameResolver accountNames,
    TimeProvider timeProvider)
    : IRequestHandler<GetRetrospectiveLinksPageQuery, PaginatedList<RetrospectiveLinkDto>>
{
    public async Task<PaginatedList<RetrospectiveLinkDto>> Handle(
        GetRetrospectiveLinksPageQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var query = context.RetrospectiveLinks.AsNoTracking();

        if (request.Id is { } linkId)
            query = query.Where(l => l.Id == linkId);

        if (request.UserId is { } userId)
            query = query.Where(l => l.UserId == userId);

        query = request.Status switch
        {
            RetrospectiveLinkStatus.Revoked => query.Where(l => l.RevokedAt != null),
            RetrospectiveLinkStatus.Expired => query.Where(l => l.RevokedAt == null && l.ExpiresAt != null && l.ExpiresAt <= now),
            RetrospectiveLinkStatus.Active => query.Where(l => l.RevokedAt == null && (l.ExpiresAt == null || l.ExpiresAt > now)),
            _ => query
        };

        if (request.Search?.Trim() is { Length: > 0 } search)
        {
            var owners = await accountNames.SearchAsync(
                context.Users.Where(u => context.RetrospectiveLinks.Any(l => l.UserId == u.Id)), search, cancellationToken);
            var year = int.TryParse(search, out var parsed) && parsed is > 1900 and < 9999 ? parsed : (int?)null;
            var yearStart = new DateOnly(year ?? 1, 1, 1);
            var yearEnd = new DateOnly(year ?? 1, 12, 31);
            query = query.Where(l => owners.Contains(l.UserId)
                || (year != null && l.PeriodFrom <= yearEnd && l.PeriodTo >= yearStart));
        }

        // The id settles ties: without it a link could show on two pages, or on none.
        var ordered = request.Sort switch
        {
            RetrospectiveLinksOrderingOption.CreatedAsc => query.OrderBy(l => l.Created).ThenBy(l => l.Id),
            RetrospectiveLinksOrderingOption.LastAccessedDesc => query
                .OrderBy(l => l.LastAccessedAt == null)
                .ThenByDescending(l => l.LastAccessedAt)
                .ThenByDescending(l => l.Created)
                .ThenByDescending(l => l.Id),
            _ => query.OrderByDescending(l => l.Created).ThenByDescending(l => l.Id)
        };
        var page = await ordered.PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
        var names = await accountNames.ResolveAsync(page.Items.Select(l => l.UserId), cancellationToken);
        return page.WithItems([.. page.Items.Select(l => ToDto(l, names.GetValueOrDefault(l.UserId), now))]);
    }

    private static RetrospectiveLinkDto ToDto(RetrospectiveLink link, string? owner, DateTimeOffset now) => new()
    {
        Id = link.Id,
        From = link.PeriodFrom,
        To = link.PeriodTo,
        TimeZoneId = link.TimeZoneId,
        Created = link.Created,
        ExpiresAt = link.ExpiresAt,
        Status = link.GetStatus(now),
        AccessCount = link.AccessCount,
        LastAccessedAt = link.LastAccessedAt,
        OwnerId = link.UserId,
        OwnerDisplayName = owner
    };
}
