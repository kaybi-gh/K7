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

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

/// <summary>
/// Asks for a title the server does not have. One title has one request at a time: a second
/// user sees who asked instead of asking again. The request is accepted at once when the
/// server approves automatically or when an administrator asks; a title an administrator
/// refused before waits for an administrator again, whatever the account may approve. The notification rules learn
/// which of the two happened. The request is saved before any service hears about it, so
/// nothing is fetched that the server does not know it asked for.
/// An artist can be asked for even when the server has some of its albums: the request brings
/// the others. Following what an artist releases keeps fetching without anyone asking again,
/// so it always waits for an administrator, whatever the server approves on its own.
/// The rights of the account (<see cref="MediaRequestRights"/>) say whether it may ask for a
/// movie and which kinds of music and series request it may send: a request outside them is
/// refused with the code of what it misses (<see cref="MediaRequestErrorCodes.NotAllowedFor"/>).
/// A 403 says why in its detail too: requests or Discover off for the kind, or the age restriction.
/// A series is asked for season by season: several requests of several accounts may ask for
/// its seasons, never twice for the same one. The seasons asked that the server has or that
/// an open request asks for are left out, and the request is refused when none is left. Each
/// season counts against the quota of series. The follows the request starts belong to the
/// series and are accepted with the request.
/// The request goes to a library the account may send it to (<see cref="RequestDestinationService.GetChoiceAsync"/>):
/// the one named in the options, else the preselected one; another is refused with
/// <see cref="MediaRequestErrorCodes.DestinationNotAvailable"/>, and so is any request when every
/// linked library of the kind is hidden from the account. An account with
/// <see cref="MediaRequestRights.ProfileChoice"/> may name another quality profile of the
/// service of that library; one the service does not list is refused with
/// <see cref="MediaRequestErrorCodes.ProfileNotAvailable"/>.
/// A title starts its request from its page in Discover, so Discover of the kind has to be on;
/// a series the account may open in the catalog is completed from the catalog and needs only
/// the requests of series (<see cref="DiscoveryAccess.CanCompleteSerie"/>).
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
    SerieSeasonService seasonService,
    SerieFollowService followService,
    MediaRequestProcessor processor,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    RequestDestinationService destinations,
    IDiscoverySettingsService settingsService,
    TimeProvider timeProvider,
    AccountNameResolver accountNames)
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
        if (access.StartRefusal(command.MediaType) is { } refusal
            && !await CompletesCatalogSerieAsync(userId, access, command, cancellationToken))
            throw new ForbiddenAccessException(refusal);

        if (await policyService.RefusalAsync(userId, command.MediaType, command.Options, access, cancellationToken) is { } notAllowed)
            throw new UnprocessableEntityException(notAllowed);

        var details = await catalog.GetDetailsAsync(command.MediaType, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException(MediaRequestErrorCodes.Restricted);

        var isArtist = command.MediaType == MediaType.MusicArtist;
        var releaseKinds = await ReleaseKindsAsync(userId, access, command, details, cancellationToken);
        var providerName = catalog.GetProviderName(command.MediaType);
        var key = new ExternalTitleKey(command.MediaType, command.ExternalId);

        // A series the provider lists the seasons of is asked for season by season.
        var bySeason = command.MediaType == MediaType.Serie && details.Seasons is { Count: > 0 };

        // Without seasons, following as it is watched cannot start from one: such a request asks
        // the whole series, and needs its right.
        if (command.MediaType == MediaType.Serie && !bySeason && command.Options.StartsWatching()
            && await policyService.RefusalAsync(userId, command.MediaType, new MediaRequestOptions { WholeSeries = true }, access, cancellationToken) is { } notWhole)
            throw new UnprocessableEntityException(notWhole);

        MediaRequest request;
        var heldForAdministrator = false;
        using (await gate.EnterAsync(cancellationToken))
        {
            IReadOnlyList<int> seasons = [];
            if (bySeason)
            {
                seasons = await ChooseSeasonsAsync(providerName, details, command.Options, cancellationToken);
                var remaining = await quotaService.GetRemainingAsync(userId, command.MediaType, access, cancellationToken);
                if (remaining is { } left && left < seasons.Count)
                    throw new UnprocessableEntityException(QuotaExceeded);
            }
            else
            {
                var states = await stateResolver.ResolveAsync(
                    providerName, [key], userId, currentUser.SharedProfileId, cancellationToken);

                if (!isArtist && states.IsInCatalog(key))
                    throw new UnprocessableEntityException(AlreadyInCatalog);

                // A movie the server has as a special the account may open is there for it. One
                // in a series it may not open may be asked for: an administrator decides whether
                // to open the series to it or to bring the movie anyway.
                if (states.GetOpenSpecial(key) is not null)
                    throw new UnprocessableEntityException(AlreadyInCatalog);

                heldForAdministrator = states.GetHiddenSpecial(key) is not null;

                // An artist that is followed already brings what it releases: nothing more to ask.
                if (states.Requests.TryGetValue(key, out var existing) && (existing.IsOpen || existing.IsFollowing))
                    throw new UnprocessableEntityException(AlreadyRequested);

                // The service already fetches it on its own: the page offers no button for it.
                if (states.IsWantedByService(key))
                    throw new UnprocessableEntityException(AlreadyRequested);

                if (await quotaService.GetRemainingAsync(userId, command.MediaType, access, cancellationToken) is 0)
                    throw new UnprocessableEntityException(QuotaExceeded);
            }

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

            MediaRequestPoster.Attach(request);

            if (isArtist)
            {
                var follow = command.Options?.FollowNewReleases ?? false;
                request.ReleaseKinds = MusicReleaseKinds.Join(releaseKinds);
                request.FollowNewReleases = follow;
                request.SkipBackCatalog = follow && (command.Options?.SkipBackCatalog ?? false);
            }

            if (command.MediaType == MediaType.Serie)
            {
                request.Seasons = MediaRequest.FormatSeasons(seasons);
                request.WholeSeries = command.Options.AsksWholeSeries();
            }

            // Where it goes is decided now: a default changed later does not move it.
            var choice = await destinations.GetChoiceAsync(
                userId, command.MediaType, providerName, command.ExternalId, details.Title.ParentExternalId, cancellationToken);
            await destinations.ApplyChoiceAsync(request, choice, command.Options?.LibraryId, cancellationToken);

            // Another quality profile is an advanced right; the series type stays the library's.
            if (command.Options?.QualityProfileId is { } profileId && profileId != request.QualityProfileId)
            {
                if (!await policyService.MayChooseProfileAsync(userId, access, cancellationToken))
                    throw new UnprocessableEntityException(MediaRequestErrorCodes.NotAllowedProfile);

                await destinations.ApplyProfileAsync(
                    request, profileId, (await settingsService.GetAsync(cancellationToken)).Services, cancellationToken);
            }

            // The author is the first of the accounts waiting for it; others may add their voice.
            request.AddRequester(userId, request.RequestedAt);

            // The albums an approved artist request brings are saved with it.
            context.MediaRequests.Add(request);

            // The follows wait for the request: accepting it accepts them.
            if (command.MediaType == MediaType.Serie && command.Options is { } options)
            {
                await followService.AddAsync(
                    userId,
                    providerName,
                    details.Title,
                    SerieFollowService.KindsOf(options.FollowUpcomingSeasons, options.FollowWhileWatching),
                    request,
                    active: false,
                    cancellationToken);
            }

            // An account with the auto-approval right of the kind is accepted at once, unless an
            // administrator refused the title before (for a series, one of the seasons it asks):
            // that refusal holds, and the request waits for an administrator. An administrator's
            // own request is accepted whatever was refused.
            // A movie the server has as a special the account may not open waits for one too.
            if (!heldForAdministrator
                && await policyService.ApprovesAtOnceAsync(userId, request, access, cancellationToken)
                && (access.IsAdministrator || !await MediaRequestVoices.WasDeclinedAsync(context, request, cancellationToken)))
                await processor.ApproveAsync(request, userId, MediaRequestApproval.AutoApproval, cancellationToken);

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

        var albums = isArtist
            ? (await context.CountAlbumsAsync([request.Id], cancellationToken)).GetValueOrDefault(request.Id)
            : default;
        var names = await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(request), cancellationToken);
        var dto = request.ToDto(names, albums: albums).ForViewer(userId, access.IsAdministrator);
        return access.IsAdministrator ? dto : dto.WithoutFailureDetail();
    }

    // The seasons the request asks that nobody has or asks for: the ones it names, or every one
    // for the whole series, or, following as it is watched, the first one the server lacks.
    // Refused when none is left.
    private async Task<IReadOnlyList<int>> ChooseSeasonsAsync(
        string providerName, ExternalTitleDetails details, MediaRequestOptions? options, CancellationToken cancellationToken)
    {
        var states = await seasonService.GetSeasonsAsync(providerName, details, cancellationToken);
        if (options.StartsWatching())
        {
            if (SerieRequestPlan.StartSeasonOf(states) is { } start)
                return [start];

            // The follow alone has nothing to ask now: the page starts it without a request.
            var everyOnServer = states.Where(s => s.Number >= SerieSeasonRules.MinSeason)
                .All(s => s.State is ExternalSeasonState.Present or ExternalSeasonState.Partial);
            throw new UnprocessableEntityException(everyOnServer ? AlreadyInCatalog : AlreadyRequested);
        }

        var named = options is null || options.AsksWholeSeries()
            ? states
            : states.Where(s => options.Seasons.Contains(s.Number)).ToList();

        var asked = named.Where(s => s.CanRequest).Select(s => s.Number).ToList();
        if (asked.Count > 0)
            return asked;

        // Nothing left to ask: what the server has says it is there, the rest that it is asked for.
        var onServer = named.Count > 0 && named.All(s => s.State is ExternalSeasonState.Present or ExternalSeasonState.Partial);
        throw new UnprocessableEntityException(onServer ? AlreadyInCatalog : AlreadyRequested);
    }

    // The kinds of release the account may ask for: one album of another kind is refused; an
    // artist keeps the kinds asked that are allowed, and is refused when none is left.
    private async Task<IReadOnlyList<string>> ReleaseKindsAsync(
        Guid userId, DiscoveryAccess access, CreateMediaRequestCommand command, ExternalTitleDetails details, CancellationToken cancellationToken)
    {
        if (command.MediaType is not (MediaType.MusicAlbum or MediaType.MusicArtist))
            return [];

        var allowed = await policyService.GetReleaseKindsAsync(userId, access, cancellationToken);
        if (command.MediaType == MediaType.MusicAlbum)
        {
            return allowed.Contains(MediaRequestRights.RequestableKindOf(details.Title.ReleaseKind))
                ? []
                : throw new UnprocessableEntityException(MediaRequestErrorCodes.NotAllowedReleaseKind);
        }

        var kinds = MusicReleaseKinds.Normalize(command.Options?.ReleaseKinds).Where(allowed.Contains).ToList();
        return kinds.Count > 0 ? kinds : throw new UnprocessableEntityException(MediaRequestErrorCodes.NotAllowedReleaseKind);
    }

    // The missing seasons of a series the account may open in the catalog are asked from the
    // catalog: with Discover off, the requests of series are enough.
    private async Task<bool> CompletesCatalogSerieAsync(
        Guid userId, DiscoveryAccess access, CreateMediaRequestCommand command, CancellationToken cancellationToken) =>
        command.MediaType == MediaType.Serie
        && access.CanCompleteSerie
        && await stateResolver.IsOpenInCatalogAsync(
            catalog.GetProviderName(MediaType.Serie),
            new ExternalTitleKey(MediaType.Serie, command.ExternalId),
            userId,
            currentUser.SharedProfileId,
            cancellationToken);

    private Task<bool> IsRequestedAsync(string providerName, CreateMediaRequestCommand command, CancellationToken cancellationToken) =>
        context.MediaRequests
            .AsNoTracking()
            .AnyAsync(
                r => r.ProviderName == providerName
                    && r.MediaType == command.MediaType
                    && r.MediaType != MediaType.Serie
                    && r.ExternalId == command.ExternalId
                    && (r.Status == MediaRequestStatus.Pending
                        || r.Status == MediaRequestStatus.Approved
                        || r.Status == MediaRequestStatus.Failed),
                cancellationToken);
}
