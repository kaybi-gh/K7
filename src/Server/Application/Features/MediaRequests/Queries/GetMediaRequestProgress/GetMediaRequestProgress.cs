using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetMediaRequestProgress;

/// <summary>
/// How far the service that fetches the title of one request is, read again by the lists of
/// requests while a request is shown. Its author or an administrator may read it; the answer
/// names no account. Null when the request is not handed over, or the service cannot tell.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMediaRequestProgressQuery(Guid Id) : IRequest<MediaRequestProgressDto?>;

public class GetMediaRequestProgressQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaRequestProgressReader progressReader)
    : IRequestHandler<GetMediaRequestProgressQuery, MediaRequestProgressDto?>
{
    public async Task<MediaRequestProgressDto?> Handle(GetMediaRequestProgressQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);

        // A request of someone else reads as missing, so its existence is not revealed.
        if (request is null || (request.UserId != userId && !currentUser.IsInRole(Roles.Administrator)))
            throw new NotFoundException(query.Id.ToString(), nameof(MediaRequest));

        return await progressReader.GetAsync(request, cancellationToken);
    }
}
