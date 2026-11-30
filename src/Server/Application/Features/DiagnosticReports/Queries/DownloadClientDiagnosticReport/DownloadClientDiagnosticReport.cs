using K7.Server.Application.Common.Security;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.DownloadClientDiagnosticReport;

[Authorize]
public record DownloadClientDiagnosticReportQuery(Guid Id) : IRequest<DiagnosticReportFileDto>;

public class DownloadClientDiagnosticReportQueryHandler(DiagnosticReportService reports)
    : IRequestHandler<DownloadClientDiagnosticReportQuery, DiagnosticReportFileDto>
{
    public Task<DiagnosticReportFileDto> Handle(DownloadClientDiagnosticReportQuery request, CancellationToken cancellationToken) =>
        reports.DownloadCoupleAsync(request.Id, cancellationToken);
}
