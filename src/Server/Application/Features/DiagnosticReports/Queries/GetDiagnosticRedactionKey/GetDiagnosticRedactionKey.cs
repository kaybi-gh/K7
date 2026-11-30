using K7.Server.Application.Common.Security;

namespace K7.Server.Application.Features.DiagnosticReports.Queries.GetDiagnosticRedactionKey;

[Authorize]
public record GetDiagnosticRedactionKeyQuery : IRequest<string>;

public class GetDiagnosticRedactionKeyQueryHandler(DiagnosticReportService reports)
    : IRequestHandler<GetDiagnosticRedactionKeyQuery, string>
{
    public Task<string> Handle(GetDiagnosticRedactionKeyQuery request, CancellationToken cancellationToken) =>
        reports.GetOrCreateRedactionKeyAsync(cancellationToken);
}
