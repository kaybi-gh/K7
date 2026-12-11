using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveSerieFollow;

/// <summary>
/// Accepts a follow of a series that waits: it asks for seasons from now on. A follow started
/// with a request is accepted with it too; this is for one started alone, or whose request was
/// removed. Refusing a follow is stopping it. Refused while requests are switched off.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record ApproveSerieFollowCommand(Guid FollowId) : IRequest<SerieFollowDto>, IChangesAdminRequestQueue;

public class ApproveSerieFollowCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IDiscoverySettingsService settingsService,
    AccountNameResolver accountNames)
    : IRequestHandler<ApproveSerieFollowCommand, SerieFollowDto>
{
    public async Task<SerieFollowDto> Handle(ApproveSerieFollowCommand command, CancellationToken cancellationToken)
    {
        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            throw new ForbiddenAccessException();

        var follow = await context.SerieFollows
            .Include(f => f.User)
            .FirstOrDefaultAsync(f => f.Id == command.FollowId, cancellationToken)
            ?? throw new NotFoundException(command.FollowId.ToString(), nameof(SerieFollow));

        if (!follow.IsActive)
        {
            follow.IsActive = true;
            follow.ActivatedAt = timeProvider.GetUtcNow();
            await context.SaveChangesAsync(cancellationToken);
        }

        return follow.ToDto(await accountNames.ResolveOneAsync(follow.UserId, cancellationToken), canStop: true);
    }
}
