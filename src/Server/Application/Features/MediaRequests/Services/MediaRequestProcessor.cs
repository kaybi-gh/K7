using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Moves a request from one state to the next. Callers save: the processor only changes the
/// entities and talks to the service that fetches the title. Accepting and handing over are
/// two steps, so a request is saved before its service hears about it.
/// </summary>
public sealed class MediaRequestProcessor(
    IApplicationDbContext context,
    IMediaRequestFulfillerSource fulfillers,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
    IMediaRequestNotifier notifier,
    TimeProvider timeProvider,
    MediaServiceLibraryIndex libraryIndex,
    ILogger<MediaRequestProcessor> logger)
{
    /// <summary>The albums one request for an artist may ask for.</summary>
    public const int MaxArtistAlbums = 300;

    /// <summary>What a request says when its service did not answer in time.</summary>
    public const string TimedOut = "The service did not answer in time.";

    private const int MaxReasonLength = 1000;
    private const int MaxTitleLength = 500;
    private const int MaxPosterUrlLength = 1000;

    /// <summary>
    /// Accepts the request, without telling any service: <see cref="SubmitAsync"/> does, once
    /// the request is saved. A request for an artist becomes one request per album, each
    /// handed over on its own later. The follows of a series started with the request are
    /// accepted with it. <paramref name="approval"/> keeps what accepted it, with
    /// <paramref name="decidedByUserId"/> (none for the threshold).
    /// </summary>
    public async Task ApproveAsync(
        MediaRequest request,
        Guid? decidedByUserId,
        MediaRequestApproval? approval = null,
        CancellationToken cancellationToken = default)
    {
        request.Status = MediaRequestStatus.Approved;
        request.DecidedAt = timeProvider.GetUtcNow();
        request.DecidedByUserId = decidedByUserId;
        request.Approval = approval;
        request.DeclineReason = null;
        request.FailureReason = null;

        if (request.MediaType == MediaType.MusicArtist)
            await ApproveArtistAsync(request, cancellationToken);
        else if (request.MediaType == MediaType.Serie)
        {
            foreach (var follow in await FollowsOfAsync(request, cancellationToken))
            {
                if (follow.IsActive)
                    continue;

                follow.IsActive = true;
                follow.ActivatedAt = request.DecidedAt;
            }
        }
    }

    /// <summary>
    /// Hands an accepted request to the service chosen for its kind of title. Returns false
    /// when there is none: the request stays approved, for an administrator to add the title
    /// or for a service set up later. The same when the library of the request lost its
    /// destination: it waits for an administrator to give that library a destination again or
    /// to approve it to another library, never sent to the default one on its own. A service that refuses, or that does not answer in time,
    /// leaves the request failed, so it can be approved again. A request for an artist is
    /// never handed over: its albums are.
    /// </summary>
    public async Task<bool> SubmitAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        if (request.MediaType == MediaType.MusicArtist)
            return false;

        var fulfiller = await fulfillers.FindForAsync(
            request.MediaType, request.DestinationLibraryId, request.QualityProfileId, cancellationToken);
        if (fulfiller is null)
        {
            if (request.DestinationLibraryId is { } waitingFor)
                logger.LogDebug("Request {RequestId} waits: library {LibraryId} has no destination ready", request.Id, waitingFor);

            return false;
        }

        // A request made without a library goes to the default one: it keeps that library.
        if (request.DestinationLibraryId is null && fulfiller.LibraryId is { } libraryId)
        {
            request.DestinationLibraryId = libraryId;
            request.QualityProfileId = null;
            request.QualityProfileName = null;
        }

        try
        {
            request.FulfillerReference = await fulfiller.SubmitAsync(await BuildTargetAsync(request, cancellationToken), cancellationToken);
            request.FulfillerName = fulfiller.Name;

            // The service watches for one more title: its list is read again soon.
            libraryIndex.RequestRefresh();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A timeout of the HTTP client is a cancellation nobody asked for: the service may
            // have taken the title, so the request must say what happened instead of vanishing.
            logger.LogWarning(ex, "Request {RequestId} was refused by {Fulfiller}", request.Id, fulfiller.Name);
            request.Status = MediaRequestStatus.Failed;
            request.FulfillerName = fulfiller.Name;
            request.FailureReason = ex is OperationCanceledException ? TimedOut : Truncate(ex.Message);
        }

        return true;
    }

    /// <summary>
    /// Asks for the albums of a followed artist that came out since <paramref name="since"/>
    /// and that nobody has or asked for, of the kinds the request asked and, when given,
    /// <paramref name="allowedKinds"/> (what its author may ask for today). Returns the requests it
    /// added, accepted and waiting to be handed over. Throws when the provider cannot list what the
    /// artist released.
    /// </summary>
    public async Task<IReadOnlyList<MediaRequest>> AddNewReleasesAsync(
        MediaRequest artistRequest, DateOnly since, IReadOnlyCollection<string>? allowedKinds = null, CancellationToken cancellationToken = default)
    {
        var releases = await music.ReadArtistReleasesAsync(artistRequest.ExternalId, cancellationToken);
        return await AddAlbumsAsync(
            artistRequest,
            releases.Where(r => r.ReleaseDate is { } date && date >= since),
            fromFollow: true,
            cancellationToken,
            allowedKinds);
    }

    /// <summary>
    /// Refuses a request. Refusing an artist refuses with it the albums it brought that are
    /// still awaited, and ends the follow: nothing of the artist is asked for any more.
    /// </summary>
    public async Task DeclineAsync(
        MediaRequest request, Guid decidedByUserId, string? reason, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var declineReason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim());
        Decline(request, decidedByUserId, declineReason, now);

        // A follow that waited for this request is refused with it. One already accepted stays.
        if (request.MediaType == MediaType.Serie)
        {
            context.SerieFollows.RemoveRange((await FollowsOfAsync(request, cancellationToken)).Where(f => !f.IsActive));
            return;
        }

        if (request.MediaType != MediaType.MusicArtist)
            return;

        var children = await context.MediaRequests
            .Where(r => r.ParentRequestId == request.Id)
            .Where(r => r.Status == MediaRequestStatus.Pending
                || r.Status == MediaRequestStatus.Approved
                || r.Status == MediaRequestStatus.Failed)
            .ToListAsync(cancellationToken);
        foreach (var child in children)
            Decline(child, decidedByUserId, declineReason, now);
    }

    /// <summary>Hands again to its service an album request the service refused.</summary>
    public async Task RetryAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var failureReason = request.FailureReason;
        request.Status = MediaRequestStatus.Approved;
        request.FailureReason = null;
        if (await SubmitAsync(request, cancellationToken))
            return;

        // No service any more: the request stays as it was.
        request.Status = MediaRequestStatus.Failed;
        request.FailureReason = failureReason;
    }

    /// <summary>
    /// Tells the clients of every account waiting for the request, those that still sign in:
    /// its author and the accounts that added their voice. An album an artist request brought
    /// tells the accounts of the artist request.
    /// </summary>
    public async Task NotifyAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var requestId = request.ParentRequestId ?? request.Id;
        var userIds = await context.MediaRequestParticipants
            .AsNoTracking()
            .Where(p => p.RequestId == requestId)
            .Select(p => p.UserId)
            .ToListAsync(cancellationToken);
        userIds.Add(request.UserId);

        var identityUserIds = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => u.IdentityUserId)
            .ToListAsync(cancellationToken);

        foreach (var identityUserId in identityUserIds.Where(id => !string.IsNullOrEmpty(id)).Distinct())
        {
            try
            {
                await notifier.NotifyMediaRequestUpdatedAsync(
                    identityUserId!, request.MediaType, request.ExternalId, request.Status, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Request {RequestId} update could not be pushed", request.Id);
            }
        }
    }

    // The follows started with the request, the ones not saved yet included.
    private async Task<List<SerieFollow>> FollowsOfAsync(MediaRequest request, CancellationToken cancellationToken)
    {
        var requestId = request.Id;
        var follows = context.SerieFollows.Local.Where(f => f.RequestId == requestId).ToList();
        foreach (var saved in await context.SerieFollows.Where(f => f.RequestId == requestId).ToListAsync(cancellationToken))
        {
            if (!follows.Contains(saved))
                follows.Add(saved);
        }

        return follows;
    }

    private async Task ApproveArtistAsync(MediaRequest request, CancellationToken cancellationToken)
    {
        request.FulfillerName = (await fulfillers.FindForAsync(
            request.MediaType, request.DestinationLibraryId, request.QualityProfileId, cancellationToken))?.Name;

        // Only what comes out from now on was asked for: the request is done, the follow goes on.
        if (request is { FollowNewReleases: true, SkipBackCatalog: true })
        {
            MarkAvailable(request);
            return;
        }

        IReadOnlyList<ExternalTitle> releases;
        try
        {
            releases = await music.ReadArtistReleasesAsync(request.ExternalId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The releases of artist {ExternalId} could not be listed for request {RequestId}", request.ExternalId, request.Id);
            request.Status = MediaRequestStatus.Failed;
            request.FailureReason = Truncate(ex.Message);
            return;
        }

        // Albums of this request the service refused the last time wait to be handed over again.
        var failed = await context.MediaRequests
            .Where(r => r.ParentRequestId == request.Id && r.Status == MediaRequestStatus.Failed)
            .ToListAsync(cancellationToken);
        foreach (var child in failed)
        {
            child.Status = MediaRequestStatus.Approved;
            child.FailureReason = null;
            child.FulfillerReference = null;
        }

        var added = await AddAlbumsAsync(request, releases, fromFollow: false, cancellationToken);

        // Nothing to fetch: the server has everything that was asked for.
        var hasAlbums = added.Count > 0
            || await context.MediaRequests.AnyAsync(r => r.ParentRequestId == request.Id, cancellationToken);
        if (!hasAlbums)
            MarkAvailable(request);
    }

    private async Task<List<MediaRequest>> AddAlbumsAsync(
        MediaRequest artistRequest,
        IEnumerable<ExternalTitle> releases,
        bool fromFollow,
        CancellationToken cancellationToken,
        IReadOnlyCollection<string>? allowedKinds = null)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        // The kinds the request asked, narrowed to those its author may still ask for.
        var kinds = MusicReleaseKinds.Split(artistRequest.ReleaseKinds)
            .Where(kind => allowedKinds is null || allowedKinds.Contains(kind))
            .ToList();

        var wanted = releases
            .Where(r => r.MediaType == MediaType.MusicAlbum && r.ReleaseKind is not null && kinds.Contains(r.ReleaseKind))
            .Where(r => IsOut(r, today))
            .DistinctBy(r => r.ExternalId)
            .Take(MaxArtistAlbums)
            .ToList();
        if (wanted.Count == 0)
            return [];

        var ids = wanted.Select(r => r.ExternalId).ToList();
        var providerName = artistRequest.ProviderName;
        var inCatalog = (await ExternalCatalogMatcher.FindAsync(context, providerName, ids, cancellationToken))
            .Where(m => m.MediaType == MediaType.MusicAlbum)
            .Select(m => m.Value)
            .ToHashSet();

        // An album someone already asked for is not asked twice. A refused request does not
        // count, unless it is this artist that brought the album: what an administrator
        // refused is not asked again behind their back. A follow asks nobody, so for it any
        // refusal of the album stands.
        var artistRequestId = artistRequest.Id;
        var requested = (await context.MediaRequests
                .AsNoTracking()
                .Where(r => r.ProviderName == providerName && r.MediaType == MediaType.MusicAlbum && ids.Contains(r.ExternalId))
                .Where(r => r.Status != MediaRequestStatus.Declined || fromFollow || r.ParentRequestId == artistRequestId)
                .Select(r => r.ExternalId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var added = new List<MediaRequest>();
        foreach (var release in wanted.Where(r => !inCatalog.Contains(r.ExternalId) && !requested.Contains(r.ExternalId)))
        {
            var child = new MediaRequest
            {
                Id = Guid.NewGuid(),
                UserId = artistRequest.UserId,
                MediaType = MediaType.MusicAlbum,
                ProviderName = providerName,
                ExternalId = release.ExternalId,
                Title = FitTitle(release.Title),
                ReleaseYear = release.ReleaseYear,
                PosterUrl = FitPosterUrl(release.PosterUrl),
                Subtitle = artistRequest.Title,
                ReleaseKind = release.ReleaseKind,
                ArtistExternalId = artistRequest.ExternalId,
                ParentRequestId = artistRequest.Id,
                FromFollow = fromFollow,
                Status = MediaRequestStatus.Approved,
                RequestedAt = fromFollow ? now : artistRequest.RequestedAt,
                DecidedAt = now,
                DecidedByUserId = artistRequest.DecidedByUserId
            };

            // The albums go where the artist was asked for.
            RequestDestinationService.Inherit(child, artistRequest);
            MediaRequestPoster.Attach(child);
            context.MediaRequests.Add(child);
            added.Add(child);
        }

        return added;
    }

    /// <summary>The name of a title, cut to what a request keeps: a provider has longer ones.</summary>
    public static string FitTitle(string title) =>
        title.Length <= MaxTitleLength ? title : title[..MaxTitleLength];

    /// <summary>The address of a picture, dropped when it is longer than what a request keeps.</summary>
    public static string? FitPosterUrl(string? url) =>
        url is null || url.Length <= MaxPosterUrlLength ? url : null;

    private void Decline(MediaRequest request, Guid decidedByUserId, string? reason, DateTimeOffset now)
    {
        request.Status = MediaRequestStatus.Declined;
        request.DecidedAt = now;
        request.DecidedByUserId = decidedByUserId;
        request.Approval = null;
        request.DeclineReason = reason;
    }

    private async Task<string?> FindEditionAsync(MediaRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return (await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken))?.EditionExternalId;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "The edition of album {ExternalId} could not be read: the service picks one", request.ExternalId);
            return null;
        }
    }

    // An album carries what its service needs. Only its edition is asked of the provider, the
    // one its page lists the tracks of: the answer is kept, and the album goes without it when
    // the provider does not answer.
    private async Task<FulfillmentTarget> BuildTargetAsync(MediaRequest request, CancellationToken cancellationToken)
    {
        if (request.MediaType == MediaType.MusicAlbum)
        {
            return new FulfillmentTarget(
                request.MediaType,
                request.Title,
                request.ReleaseYear,
                TmdbId: null,
                TvdbId: null,
                ImdbId: null,
                MusicBrainzArtistId: request.ArtistExternalId,
                MusicBrainzReleaseGroupId: request.ExternalId,
                ArtistName: request.Subtitle,
                MusicBrainzReleaseId: await FindEditionAsync(request, cancellationToken));
        }

        var details = await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken);

        // A series asked before seasons could be chosen, or as a whole, is fetched whole.
        var seasons = request.MediaType == MediaType.Serie ? request.SeasonNumbers : [];
        return new FulfillmentTarget(
            request.MediaType,
            request.Title,
            request.ReleaseYear,
            TmdbId: string.Equals(request.ProviderName, "tmdb", StringComparison.OrdinalIgnoreCase) ? request.ExternalId : null,
            details?.TvdbId,
            details?.ImdbId,
            Seasons: request.WholeSeries || seasons.Count == 0 ? null : seasons);
    }

    private void MarkAvailable(MediaRequest request)
    {
        request.Status = MediaRequestStatus.Available;
        request.AvailableAt = timeProvider.GetUtcNow();
        request.FailureReason = null;
    }

    // A release without a date is announced, not out. One with a year only is out once the year started.
    private static bool IsOut(ExternalTitle release, DateOnly today) =>
        release.ReleaseDate is { } date
            ? date <= today
            : release.ReleaseYear is { } year && year <= today.Year;

    private static string Truncate(string value) =>
        value.Length <= MaxReasonLength ? value : value[..MaxReasonLength];
}
