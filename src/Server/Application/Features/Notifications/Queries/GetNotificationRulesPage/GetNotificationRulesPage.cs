using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Notifications;

namespace K7.Server.Application.Features.Notifications.Queries.GetNotificationRulesPage;

/// <summary>
/// One page of the notification rules. The client applies the same rules to a server without paging
/// (<c>SettingsListFilters</c>): change both together.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetNotificationRulesPageQuery : IRequest<PaginatedList<NotificationRule>>
{
    public Guid? Id { get; init; }
    public bool? IsEnabled { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
}

public class GetNotificationRulesPageQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetNotificationRulesPageQuery, PaginatedList<NotificationRule>>
{
    public Task<PaginatedList<NotificationRule>> Handle(GetNotificationRulesPageQuery request, CancellationToken cancellationToken)
    {
        IQueryable<NotificationRule> query = context.NotificationRules;

        if (request.Id is { } id)
            query = query.Where(r => r.Id == id);

        if (request.IsEnabled is { } isEnabled)
            query = query.Where(r => r.IsEnabled == isEnabled);

        if (request.Search?.Trim().ToLowerInvariant() is { Length: > 0 } term)
            query = query.Where(r => r.Name.ToLower().Contains(term));

        return query.OrderBy(r => r.Name).ThenBy(r => r.Id)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
    }
}
