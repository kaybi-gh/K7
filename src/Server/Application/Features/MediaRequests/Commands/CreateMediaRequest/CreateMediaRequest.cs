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
/// which of the two happened.
/// An artist can be asked for even when the server has some of its albums: the request brings
/// the others. Following what an artist releases keeps fetching without anyone asking again,
/// so it always waits for an administrator, whatever the server approves on its own.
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
    MediaRequestProcessor processor,
    MediaRequestEventPublisher events,
    TimeProvider timeProvider)
    : IRequestHandler<CreateMediaRequestCommand, MediaRequestDto>
{
    public const string AlreadyInCatalog = "AlreadyInCatalog";
    public const string AlreadyRequested = "AlreadyRequested";
    public const string QuotaExceeded = "QuotaExceeded";

    public async Task<MediaRequestDto> Handle(CreateMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Requests)
            throw new ForbiddenAccessException();

        var details = await catalog.GetDetailsAsync(command.MediaType, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var isArtist = command.MediaType == MediaType.MusicArtist;
        var providerName = catalog.GetProviderName(command.MediaType);
        var key = new ExternalTitleKey(command.MediaType, command.ExternalId);
        var states = await stateResolver.ResolveAsync(
            providerName, [key], userId, currentUser.SharedProfileId, cancellationToken);

        if (!isArtist && states.IsInCatalog(key))
            throw new UnprocessableEntityException(AlreadyInCatalog);

        // An artist that is followed already brings what it releases: nothing more to ask.
        if (states.Requests.TryGetValue(key, out var existing) && (existing.IsOpen || existing.IsFollowing))
            throw new UnprocessableEntityException(AlreadyRequested);

        if (await quotaService.GetRemainingAsync(userId, command.MediaType, access, cancellationToken) is 0)
            throw new UnprocessableEntityException(QuotaExceeded);

        var request = new MediaRequest
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MediaType = command.MediaType,
            ProviderName = providerName,
            ExternalId = command.ExternalId,
            Title = details.Title.Title,
            ReleaseYear = details.Title.ReleaseYear,
            PosterUrl = details.Title.PosterUrl,
            Subtitle = details.Title.Subtitle,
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

        await context.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(request, cancellationToken);

        var requesterName = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        var albums = isArtist
            ? (await context.CountAlbumsAsync([request.Id], cancellationToken)).GetValueOrDefault(request.Id)
            : default;
        return request.ToDto(requesterName, albums: albums);
    }
}
