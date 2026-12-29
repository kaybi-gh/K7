using K7.Server.Application.Common.Security;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Admin.Commands.RefreshDiskUsage;

/// <summary>Reads the disks again and counts the files of K7 aside.</summary>
[Authorize(Roles = Roles.Administrator)]
public record RefreshDiskUsageCommand : IRequest;

public class RefreshDiskUsageCommandHandler(IServerDiskMetricsProvider diskMetrics, IK7FilesMeter filesMeter)
    : IRequestHandler<RefreshDiskUsageCommand>
{
    public Task Handle(RefreshDiskUsageCommand request, CancellationToken cancellationToken)
    {
        diskMetrics.Reset();
        filesMeter.Start(force: true);
        return Task.CompletedTask;
    }
}
