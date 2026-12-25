using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportsPage;

/// <summary>
/// One page of the reports sent by the devices. The client applies the same rules to a server without
/// paging (<c>DiagnosticReportListFilter</c>): change both together.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetClientDiagnosticReportsPageQuery : IRequest<PaginatedList<ClientDiagnosticReportListItemDto>>
{
    public Guid? UserId { get; init; }
    public Guid? DeviceId { get; init; }
    public string? Platform { get; init; }

    /// <summary>Text looked up in the user, the device, the version and the platform.</summary>
    public string? Search { get; init; }

    public ClientDiagnosticReportsOrderingOption Sort { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetClientDiagnosticReportsPageQueryHandler(IApplicationDbContext context, AccountNameResolver accountNames)
    : IRequestHandler<GetClientDiagnosticReportsPageQuery, PaginatedList<ClientDiagnosticReportListItemDto>>
{
    public async Task<PaginatedList<ClientDiagnosticReportListItemDto>> Handle(
        GetClientDiagnosticReportsPageQuery request, CancellationToken cancellationToken)
    {
        var query = context.ClientDiagnosticArchives.AsNoTracking();

        if (request.UserId is { } userId)
            query = query.Where(a => a.UserId == userId);

        if (request.DeviceId is { } deviceId)
            query = query.Where(a => a.DeviceId == deviceId);

        if (!string.IsNullOrEmpty(request.Platform))
            query = query.Where(a => a.Platform == request.Platform);

        if (request.Search?.Trim() is { Length: > 0 } search)
        {
            var senders = await accountNames.SearchAsync(
                context.Users.Where(u => context.ClientDiagnosticArchives.Any(a => a.UserId == u.Id)), search, cancellationToken);
            var term = search.ToLowerInvariant();
            query = query.Where(a => senders.Contains(a.UserId)
                || (a.Device != null && a.Device.DeviceName != null && a.Device.DeviceName.ToLower().Contains(term))
                || a.ClientVersion.ToLower().Contains(term)
                || a.Platform.ToLower().Contains(term));
        }

        // The id settles ties: without it a report could show on two pages, or on none.
        var ordered = request.Sort switch
        {
            ClientDiagnosticReportsOrderingOption.CreatedAsc => query.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id),
            ClientDiagnosticReportsOrderingOption.SizeDesc => query
                .OrderByDescending(a => a.SizeBytes)
                .ThenByDescending(a => a.CreatedAt)
                .ThenByDescending(a => a.Id),
            _ => query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
        };
        var page = await ordered
            .Select(a => new ClientDiagnosticReportListItemDto
            {
                Id = a.Id,
                UserId = a.UserId,
                DeviceId = a.DeviceId,
                DeviceName = a.Device != null ? a.Device.DeviceName : null,
                CreatedAt = a.CreatedAt,
                ClientVersion = a.ClientVersion,
                Platform = a.Platform,
                IncludesPlayback = a.IncludesPlayback,
                SizeBytes = a.SizeBytes
            })
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);

        var names = await accountNames.ResolveAsync(page.Items.Select(r => r.UserId!.Value), cancellationToken);
        foreach (var report in page.Items)
            report.UserName = names.GetValueOrDefault(report.UserId!.Value) ?? "";

        return page;
    }
}
