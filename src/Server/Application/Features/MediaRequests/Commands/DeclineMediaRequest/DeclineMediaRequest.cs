using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.DeclineMediaRequest;

/// <summary>
/// Refuses a request. The title may be asked again later, and the refusal does not count in a
/// quota. Refusing an artist refuses the albums it brought that are still awaited. Refused
/// while requests are switched off, like approving.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record DeclineMediaRequestCommand(Guid Id, string? Reason) : IRequest<MediaRequestDto>;

public class DeclineMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaRequestProcessor processor,
    MediaRequestEventPublisher events,
    IDiscoverySettingsService settingsService,
    AccountNameResolver accountNames)
    : IRequestHandler<DeclineMediaRequestCommand, MediaRequestDto>
{
    public const string AlreadyAvailable = "AlreadyAvailable";

    public async Task<MediaRequestDto> Handle(DeclineMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests
            .Include(r => r.User)
            .Include(r => r.Participants).ThenInclude(p => p.User)
            .Include(r => r.PosterPicture)
            .FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (request.Status == MediaRequestStatus.Available)
            throw new UnprocessableEntityException(AlreadyAvailable);

        await processor.DeclineAsync(request, userId, command.Reason, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await processor.NotifyAsync(request, cancellationToken);
        await events.PublishAsync(request, cancellationToken);

        return request.ToDto(await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken));
    }
}
