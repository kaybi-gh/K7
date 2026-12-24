using K7.Server.Application.Common.Interfaces;

namespace K7.Server.Application.Features.Users.Commands.UpdateUserLastSeen;

/// <summary>Records that the account is using the server right now.</summary>
public record UpdateUserLastSeenCommand(string IdentityUserId) : IRequest;

public class UpdateUserLastSeenCommandHandler(IApplicationDbContext context)
    : IRequestHandler<UpdateUserLastSeenCommand>
{
    public async Task Handle(UpdateUserLastSeenCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = DateTimeOffset.UtcNow;
        await context.Users
            .Where(u => u.IdentityUserId == request.IdentityUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeen, now), cancellationToken);
    }
}
