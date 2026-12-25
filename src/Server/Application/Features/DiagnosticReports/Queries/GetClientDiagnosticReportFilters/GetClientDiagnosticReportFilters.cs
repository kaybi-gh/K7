using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportFilters;

/// <summary>The accounts, devices and platforms the stored reports come from.</summary>
[Authorize(Roles = Roles.Administrator)]
public record GetClientDiagnosticReportFiltersQuery : IRequest<ClientDiagnosticReportFiltersDto>;

public class GetClientDiagnosticReportFiltersQueryHandler(IApplicationDbContext context, AccountNameResolver accountNames)
    : IRequestHandler<GetClientDiagnosticReportFiltersQuery, ClientDiagnosticReportFiltersDto>
{
    public async Task<ClientDiagnosticReportFiltersDto> Handle(
        GetClientDiagnosticReportFiltersQuery request, CancellationToken cancellationToken)
    {
        var archives = context.ClientDiagnosticArchives.AsNoTracking();
        var userIds = await archives.Select(a => a.UserId).Distinct().ToListAsync(cancellationToken);
        var names = await accountNames.ResolveAsync(userIds, cancellationToken);
        var devices = await context.Devices
            .AsNoTracking()
            .Where(d => archives.Any(a => a.DeviceId == d.Id))
            .Select(d => new { d.Id, d.DeviceName })
            .ToListAsync(cancellationToken);
        var platforms = await archives
            .Where(a => a.Platform != "")
            .Select(a => a.Platform)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(cancellationToken);

        return new ClientDiagnosticReportFiltersDto
        {
            Users = [.. userIds.Select(id => new ClientDiagnosticReportFilterOptionDto(id, names.GetValueOrDefault(id) ?? ""))],
            Devices = [.. devices.Select(d => new ClientDiagnosticReportFilterOptionDto(d.Id, d.DeviceName ?? ""))],
            Platforms = platforms
        };
    }
}
