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

namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;

/// <summary>
/// Accepts a request and hands it to the configured service. Approving a failed or a refused
/// request tries again. Approving a title its service already took changes nothing: the
/// service is not told twice. A request not handed over yet (pending, failed, declined, or
/// approved and waiting because its library lost its destination) may
/// go to another linked library of its kind (<paramref name="LibraryId"/>) or with another
/// quality profile of the service of that library (<paramref name="QualityProfileId"/>); the
/// albums of an artist follow. Refused with <see cref="MediaRequestErrorCodes.DestinationNotAvailable"/>
/// or <see cref="MediaRequestErrorCodes.ProfileNotAvailable"/>. Refused while requests are
/// switched off: nothing is handed to a service then.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record ApproveMediaRequestCommand(Guid Id, Guid? LibraryId = null, int? QualityProfileId = null) : IRequest<MediaRequestDto>;

public class ApproveMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaRequestProcessor processor,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    RequestDestinationService destinations,
    IDiscoverySettingsService settingsService,
    AccountNameResolver accountNames)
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
            .Include(r => r.DestinationLibrary)
            .Include(r => r.Participants).ThenInclude(p => p.User)
            .Include(r => r.PosterPicture)
            .FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        if (request.Status == MediaRequestStatus.Available)
            return request.ToDto(await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken));

        var isArtist = request.MediaType == MediaType.MusicArtist;
        if (!isArtist && request is { Status: MediaRequestStatus.Approved, FulfillerReference: not null })
            return request.ToDto(await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken));

        if (command.LibraryId is not null || command.QualityProfileId is not null)
            await ChangeDestinationAsync(request, command, cancellationToken);

        // Saved before its service hears about it. The albums of an artist are handed over
        // after this answer.
        using (await gate.EnterAsync(cancellationToken))
        {
            await processor.ApproveAsync(request, userId, MediaRequestApproval.Administrator, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }

        if (isArtist)
            submissions.Notify();
        else if (await processor.SubmitAsync(request, cancellationToken))
            await context.SaveChangesAsync(cancellationToken);

        await processor.NotifyAsync(request, cancellationToken);
        await events.PublishAsync(request, cancellationToken);

        return request.ToDto(await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken));
    }

    private async Task<bool> WaitsForDestinationAsync(MediaRequest request, CancellationToken cancellationToken) =>
        request is { Status: MediaRequestStatus.Approved, FulfillerReference: null, DestinationLibraryId: { } libraryId }
        && request.MediaType != MediaType.MusicArtist
        && !await context.LibraryRequestDestinations.AnyAsync(d => d.LibraryId == libraryId, cancellationToken);

    private async Task ChangeDestinationAsync(MediaRequest request, ApproveMediaRequestCommand command, CancellationToken cancellationToken)
    {
        // Once the service has it, the request stays where it went. An approved request no
        // service took because its library lost its destination may still go elsewhere.
        var waiting = request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Failed or MediaRequestStatus.Declined
            || await WaitsForDestinationAsync(request, cancellationToken);
        var libraryId = command.LibraryId ?? request.DestinationLibraryId;
        var type = RequestDestinationService.LibraryTypeOf(request.MediaType);
        var destination = waiting && libraryId is { } id && type is { } libraryType
            ? await context.LibraryRequestDestinations
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.LibraryId == id && d.MediaType == libraryType && d.Library!.PeerServerId == null, cancellationToken)
            : null;
        if (destination is null)
            throw new UnprocessableEntityException(MediaRequestErrorCodes.DestinationNotAvailable);

        if (destination.LibraryId != request.DestinationLibraryId)
        {
            await destinations.ApplyAsync(request, destination, cancellationToken: cancellationToken);
            request.DestinationLibrary = await context.Libraries.FirstOrDefaultAsync(l => l.Id == destination.LibraryId, cancellationToken);
        }

        if (command.QualityProfileId is { } profileId && profileId != request.QualityProfileId)
            await destinations.ApplyProfileAsync(request, profileId, (await settingsService.GetAsync(cancellationToken)).Services, cancellationToken);

        // The albums of an artist go where the artist goes, those not handed over yet.
        if (request.MediaType == MediaType.MusicArtist)
        {
            var albums = await context.MediaRequests
                .Where(r => r.ParentRequestId == request.Id && r.FulfillerReference == null && r.Status != MediaRequestStatus.Available)
                .ToListAsync(cancellationToken);
            foreach (var album in albums)
                RequestDestinationService.Inherit(album, request);
        }
    }
}
