using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.DownloadServerDiagnosticReport;

[Authorize(Roles = Roles.Administrator)]
public record DownloadServerDiagnosticReportQuery : IRequest<DiagnosticReportFileDto>;

public class DownloadServerDiagnosticReportQueryHandler(DiagnosticReportService reports)
    : IRequestHandler<DownloadServerDiagnosticReportQuery, DiagnosticReportFileDto>
{
    public Task<DiagnosticReportFileDto> Handle(DownloadServerDiagnosticReportQuery request, CancellationToken cancellationToken) =>
        reports.DownloadServerAsync(cancellationToken);
}
