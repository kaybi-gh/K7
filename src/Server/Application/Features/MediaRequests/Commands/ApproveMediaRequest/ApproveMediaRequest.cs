using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;

/// <summary>
/// Accepts a request and hands it to the configured service. Approving a failed or a refused
/// request tries again. Approving a title its service already took changes nothing: the
/// service is not told twice. Refused while requests are switched off: nothing is handed to a
/// service then.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record ApproveMediaRequestCommand(Guid Id) : IRequest<MediaRequestDto>;

public class ApproveMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaRequestProcessor processor,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    IDiscoverySettingsService settingsService)
    : IRequestHandler<ApproveMediaRequestCommand, MediaRequestDto>
{
    public async Task<MediaRequestDto> Handle(ApproveMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            throw new ForbiddenAccessException();

        var request = await context.MediaRequests
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (request.Status == MediaRequestStatus.Available)
            return request.ToDto(request.User.DisplayName);

        var isArtist = request.MediaType == MediaType.MusicArtist;
        if (!isArtist && request is { Status: MediaRequestStatus.Approved, FulfillerReference: not null })
            return request.ToDto(request.User.DisplayName);

        // Saved before its service hears about it. The albums of an artist are handed over
        // after this answer.
        using (await gate.EnterAsync(cancellationToken))
        {
            await processor.ApproveAsync(request, userId, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }

        if (isArtist)
            submissions.Notify();
        else if (await processor.SubmitAsync(request, cancellationToken))
            await context.SaveChangesAsync(cancellationToken);

        await processor.NotifyAsync(request, cancellationToken);
        await events.PublishAsync(request, cancellationToken);

        return request.ToDto(request.User.DisplayName);
    }
}
