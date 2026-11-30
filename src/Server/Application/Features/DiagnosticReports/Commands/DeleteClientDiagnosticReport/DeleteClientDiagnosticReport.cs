using K7.Server.Application.Common.Security;

namespace K7.Server.Application.Features.DiagnosticReports.Commands.DeleteClientDiagnosticReport;

[Authorize]
public record DeleteClientDiagnosticReportCommand(Guid Id) : IRequest;

public class DeleteClientDiagnosticReportCommandHandler(DiagnosticReportService reports)
    : IRequestHandler<DeleteClientDiagnosticReportCommand>
{
    public Task Handle(DeleteClientDiagnosticReportCommand request, CancellationToken cancellationToken) =>
        reports.DeleteAsync(request.Id, cancellationToken);
}
