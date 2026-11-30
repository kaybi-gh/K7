using K7.Server.Application.Common.Security;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Features.DiagnosticReports.Commands.SubmitClientDiagnosticReport;

[Authorize]
public record SubmitClientDiagnosticReportCommand(ClientDiagnosticReportPayload Payload) : IRequest<DiagnosticReportFileDto>;

public class SubmitClientDiagnosticReportCommandHandler(DiagnosticReportService reports)
    : IRequestHandler<SubmitClientDiagnosticReportCommand, DiagnosticReportFileDto>
{
    public Task<DiagnosticReportFileDto> Handle(SubmitClientDiagnosticReportCommand request, CancellationToken cancellationToken) =>
        reports.SubmitAsync(request.Payload, cancellationToken);
}
