using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;

/// <summary>
/// Sets the quotas, the rights and the kinds of Discover of one account apart from the server.
/// A kind left on the server, or rights left null, follow the server again; a policy that differs in nothing is
/// removed.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record UpdateUserMediaRequestPolicyCommand(Guid UserId, UserMediaRequestPolicyDto Policy) : IRequest;

public class UpdateUserMediaRequestPolicyCommandHandler(
    IApplicationDbContext context,
    MediaRequestPolicyService policyService)
    : IRequestHandler<UpdateUserMediaRequestPolicyCommand>
{
    public async Task Handle(UpdateUserMediaRequestPolicyCommand request, CancellationToken cancellationToken)
    {
        if (!await context.Users.AsNoTracking().AnyAsync(u => u.Id == request.UserId, cancellationToken))
            throw new NotFoundException(request.UserId.ToString(), "User");

        await policyService.SetAsync(request.UserId, request.Policy, cancellationToken);
    }
}
