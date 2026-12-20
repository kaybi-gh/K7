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

namespace K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;

/// <summary>
/// Adds the voice of the account to a pending request of another account ("I want it too"):
/// one title keeps one open request, and every account waiting for it hears when it arrives.
/// The account needs the right to ask for what the request asks (for a series, the seasons of
/// that request) and room in its own quota for it: a voice costs what the request costs
/// (<see cref="MediaRequest.QuotaCost"/>), so the threshold never gets round a quota. The
/// request keeps its library and its profile; one going to a library hidden from the account
/// is refused with <see cref="MediaRequestErrorCodes.DestinationNotAvailable"/>.
/// The voice of an account whose requests are accepted at once accepts the request
/// (<see cref="MediaRequestApproval.Voice"/>, decided by that account); otherwise the request is
/// accepted when the accounts waiting reach the threshold of its kind
/// (<see cref="MediaRequestApproval.Threshold"/>), unless an administrator refused the title before.
/// Refused with <see cref="MediaRequestErrorCodes.AlreadyRequested"/> for an account already
/// waiting, and <see cref="MediaRequestErrorCodes.NotPending"/> once the request was decided.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record JoinMediaRequestCommand(Guid Id) : IRequest<MediaRequestDto>;

public class JoinMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    MediaRequestQuotaService quotaService,
    MediaRequestPolicyService policyService,
    MediaRequestVoices voices,
    MediaRequestProcessor processor,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    RequestDestinationService destinations,
    TimeProvider timeProvider,
    AccountNameResolver accountNames)
    : IRequestHandler<JoinMediaRequestCommand, MediaRequestDto>
{
    public async Task<MediaRequestDto> Handle(JoinMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        // The title is read before the gate: the provider may be slow, and the gate holds every request.
        var head = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.Id == command.Id && r.ParentRequestId == null)
            .Select(r => new { r.MediaType, r.ExternalId, r.DestinationLibraryId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(command.Id.ToString(), nameof(MediaRequest));

        var access = await accessService.GetAsync(cancellationToken);
        if (access.StartRefusal(head.MediaType) is { } refusal)
            throw new ForbiddenAccessException(refusal);

        var details = await catalog.GetDetailsAsync(head.MediaType, head.ExternalId, cancellationToken)
            ?? throw new NotFoundException(head.ExternalId, nameof(ExternalTitle));
        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException(MediaRequestErrorCodes.Restricted);

        if (head.DestinationLibraryId is { } libraryId && await destinations.IsHiddenFromAsync(userId, libraryId, cancellationToken))
            throw new UnprocessableEntityException(MediaRequestErrorCodes.DestinationNotAvailable);

        MediaRequest request;
        using (await gate.EnterAsync(cancellationToken))
        {
            request = await context.MediaRequests
                .Include(r => r.User)
                .Include(r => r.DestinationLibrary)
                .Include(r => r.Participants).ThenInclude(p => p.User)
                .Include(r => r.PosterPicture)
                .FirstAsync(r => r.Id == command.Id, cancellationToken);

            if (request.HasRequester(userId))
                throw new UnprocessableEntityException(MediaRequestErrorCodes.AlreadyRequested);

            if (request.Status != MediaRequestStatus.Pending)
                throw new UnprocessableEntityException(MediaRequestErrorCodes.NotPending);

            if (await policyService.RefusalAsync(userId, request.MediaType, MediaRequestVoices.OptionsOf(request), access, cancellationToken) is { } notAllowed)
                throw new UnprocessableEntityException(notAllowed);

            // A voice asks what the request asks: kinds of release the account may not ask for are refused.
            if (request.MediaType is MediaType.MusicAlbum or MediaType.MusicArtist
                && !await AllowsReleaseKindsAsync(userId, request, access, cancellationToken))
                throw new UnprocessableEntityException(MediaRequestErrorCodes.NotAllowedReleaseKind);

            if (await quotaService.GetRemainingAsync(userId, request.MediaType, access, cancellationToken) is { } left && left < request.QuotaCost)
                throw new UnprocessableEntityException(MediaRequestErrorCodes.QuotaExceeded);

            request.AddRequester(userId, timeProvider.GetUtcNow());

            // A title an administrator refused before waits for an administrator, whatever the
            // voice of the account may approve.
            if (await policyService.ApprovesAtOnceAsync(userId, request, access, cancellationToken)
                && (access.IsAdministrator || !await voices.WasDeclinedAsync(request, cancellationToken)))
                await processor.ApproveAsync(request, userId, MediaRequestApproval.Voice, cancellationToken);
            else if (await voices.ReachesThresholdAsync(request, access.Settings, cancellationToken))
                await processor.ApproveAsync(request, decidedByUserId: null, MediaRequestApproval.Threshold, cancellationToken);

            await context.SaveChangesAsync(cancellationToken);
        }

        // Accepted by this voice: saved first, then its service hears about it, as for an approval.
        if (request.Status != MediaRequestStatus.Pending)
        {
            if (request.MediaType == MediaType.MusicArtist)
                submissions.Notify();
            else if (await processor.SubmitAsync(request, cancellationToken))
                await context.SaveChangesAsync(cancellationToken);

            await processor.NotifyAsync(request, cancellationToken);
            await events.PublishAsync(request, cancellationToken);
        }

        var albums = request.MediaType == MediaType.MusicArtist
            ? (await context.CountAlbumsAsync([request.Id], cancellationToken)).GetValueOrDefault(request.Id)
            : default;
        var names = await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken);
        var dto = request.ToDto(names, albums: albums).ForViewer(userId, access.IsAdministrator);
        return access.IsAdministrator ? dto : dto.WithoutFailureDetail();
    }

    // An album needs its kind, an artist every kind it was asked with.
    private async Task<bool> AllowsReleaseKindsAsync(Guid userId, MediaRequest request, DiscoveryAccess access, CancellationToken cancellationToken)
    {
        var allowed = await policyService.GetReleaseKindsAsync(userId, access, cancellationToken);
        return request.MediaType == MediaType.MusicArtist
            ? MusicReleaseKinds.Split(request.ReleaseKinds).All(allowed.Contains)
            : allowed.Contains(MediaRequestRights.RequestableKindOf(request.ReleaseKind));
    }
}
