using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.ListClientDiagnosticReports;

[Authorize(Roles = Roles.Administrator)]
public record ListClientDiagnosticReportsQuery : IRequest<IReadOnlyList<ClientDiagnosticReportListItemDto>>;

public class ListClientDiagnosticReportsQueryHandler(DiagnosticReportService reports)
    : IRequestHandler<ListClientDiagnosticReportsQuery, IReadOnlyList<ClientDiagnosticReportListItemDto>>
{
    public Task<IReadOnlyList<ClientDiagnosticReportListItemDto>> Handle(
        ListClientDiagnosticReportsQuery request,
        CancellationToken cancellationToken) =>
        reports.ListAsync(cancellationToken);
}
