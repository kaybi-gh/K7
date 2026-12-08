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

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

/// <summary>
/// Asks for a title the server does not have. One title has one request at a time: a second
/// user sees who asked instead of asking again. The request is accepted at once when the
/// server approves automatically or when an administrator asks. The notification rules learn
/// which of the two happened. The request is saved before any service hears about it, so
/// nothing is fetched that the server does not know it asked for.
/// An artist can be asked for even when the server has some of its albums: the request brings
/// the others. Following what an artist releases keeps fetching without anyone asking again,
/// so it always waits for an administrator, whatever the server approves on its own.
/// The rights of the account (<see cref="MediaRequestRights"/>) say which kinds of music
/// request it may send: a request outside them is refused with <see cref="NotAllowed"/>.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record CreateMediaRequestCommand(MediaType MediaType, string ExternalId, MediaRequestOptions? Options = null)
    : IRequest<MediaRequestDto>;

public class CreateMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    MediaRequestQuotaService quotaService,
    MediaRequestPolicyService policyService,
    MediaRequestProcessor processor,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    TimeProvider timeProvider)
    : IRequestHandler<CreateMediaRequestCommand, MediaRequestDto>
{
    public const string AlreadyInCatalog = "AlreadyInCatalog";
    public const string AlreadyRequested = "AlreadyRequested";
    public const string QuotaExceeded = "QuotaExceeded";
    public const string NotAllowed = MediaRequestErrorCodes.NotAllowed;

    public async Task<MediaRequestDto> Handle(CreateMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanRequest(command.MediaType))
            throw new ForbiddenAccessException();

        if (!await policyService.AllowsAsync(userId, command.MediaType, command.Options, access, cancellationToken))
            throw new UnprocessableEntityException(NotAllowed);

        var details = await catalog.GetDetailsAsync(command.MediaType, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var isArtist = command.MediaType == MediaType.MusicArtist;
        var providerName = catalog.GetProviderName(command.MediaType);
        var key = new ExternalTitleKey(command.MediaType, command.ExternalId);

        MediaRequest request;
        using (await gate.EnterAsync(cancellationToken))
        {
            var states = await stateResolver.ResolveAsync(
                providerName, [key], userId, currentUser.SharedProfileId, cancellationToken);

            if (!isArtist && states.IsInCatalog(key))
                throw new UnprocessableEntityException(AlreadyInCatalog);

            // An artist that is followed already brings what it releases: nothing more to ask.
            if (states.Requests.TryGetValue(key, out var existing) && (existing.IsOpen || existing.IsFollowing))
                throw new UnprocessableEntityException(AlreadyRequested);

            if (await quotaService.GetRemainingAsync(userId, command.MediaType, access, cancellationToken) is 0)
                throw new UnprocessableEntityException(QuotaExceeded);

            request = new MediaRequest
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MediaType = command.MediaType,
                ProviderName = providerName,
                ExternalId = command.ExternalId,
                Title = MediaRequestProcessor.FitTitle(details.Title.Title),
                ReleaseYear = details.Title.ReleaseYear,
                PosterUrl = MediaRequestProcessor.FitPosterUrl(details.Title.PosterUrl),
                Subtitle = details.Title.Subtitle is { } subtitle ? MediaRequestProcessor.FitTitle(subtitle) : null,
                ReleaseKind = details.Title.ReleaseKind,
                ArtistExternalId = details.Title.ParentExternalId,
                Status = MediaRequestStatus.Pending,
                RequestedAt = timeProvider.GetUtcNow()
            };

            if (isArtist)
            {
                var follow = command.Options?.FollowNewReleases ?? false;
                request.ReleaseKinds = MusicReleaseKinds.Join(command.Options?.ReleaseKinds);
                request.FollowNewReleases = follow;
                request.SkipBackCatalog = follow && (command.Options?.SkipBackCatalog ?? false);
            }

            // The albums an approved artist request brings are saved with it.
            context.MediaRequests.Add(request);
            if (access.IsAdministrator || (access.Settings.AutoApproveRequests && !request.FollowNewReleases))
                await processor.ApproveAsync(request, userId, cancellationToken);

            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // The database keeps one open request per title: someone else got there first.
                if (await IsRequestedAsync(providerName, command, cancellationToken))
                    throw new UnprocessableEntityException(AlreadyRequested);

                throw;
            }
        }

        // Saved: its service may hear about it. The albums of an artist are many, and are
        // handed over after this answer.
        if (request.Status == MediaRequestStatus.Approved)
        {
            if (isArtist)
                submissions.Notify();
            else if (await processor.SubmitAsync(request, cancellationToken))
                await context.SaveChangesAsync(cancellationToken);
        }

        await events.PublishAsync(request, cancellationToken);

        var requesterName = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        var albums = isArtist
            ? (await context.CountAlbumsAsync([request.Id], cancellationToken)).GetValueOrDefault(request.Id)
            : default;
        var dto = request.ToDto(requesterName, albums: albums);
        return access.IsAdministrator ? dto : dto.WithoutFailureDetail();
    }

    private Task<bool> IsRequestedAsync(string providerName, CreateMediaRequestCommand command, CancellationToken cancellationToken) =>
        context.MediaRequests
            .AsNoTracking()
            .AnyAsync(
                r => r.ProviderName == providerName
                    && r.MediaType == command.MediaType
                    && r.ExternalId == command.ExternalId
                    && (r.Status == MediaRequestStatus.Pending
                        || r.Status == MediaRequestStatus.Approved
                        || r.Status == MediaRequestStatus.Failed),
                cancellationToken);
}
