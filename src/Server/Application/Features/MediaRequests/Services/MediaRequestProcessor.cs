using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Moves a request from one state to the next. Callers save: the processor only changes the
/// entities and talks to the service that fetches the title.
/// </summary>
public sealed class MediaRequestProcessor(
    IApplicationDbContext context,
    IMediaRequestFulfillerSource fulfillers,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
    IMediaRequestNotifier notifier,
    TimeProvider timeProvider,
    ILogger<MediaRequestProcessor> logger)
{
    /// <summary>The albums one request for an artist may ask for.</summary>
    public const int MaxArtistAlbums = 300;

    private const int MaxReasonLength = 1000;

    /// <summary>
    /// Accepts the request and hands it to the service chosen for its kind of title. Without
    /// one the request stays approved, for an administrator to add the title.
    /// A service that refuses leaves the request failed, so it can be approved again.
    /// A request for an artist becomes one request per album, each handed over on its own.
    /// </summary>
    public async Task ApproveAsync(MediaRequest request, Guid decidedByUserId, CancellationToken cancellationToken = default)
    {
        request.Status = MediaRequestStatus.Approved;
        request.DecidedAt = timeProvider.GetUtcNow();
        request.DecidedByUserId = decidedByUserId;
        request.DeclineReason = null;
        request.FailureReason = null;

        var fulfiller = await fulfillers.FindForAsync(request.MediaType, cancellationToken);
        if (request.MediaType == MediaType.MusicArtist)
        {
            await ApproveArtistAsync(request, fulfiller, cancellationToken);
            return;
        }

        if (fulfiller is not null)
            await SubmitAsync(request, fulfiller, cancellationToken);
    }

    /// <summary>
    /// Asks for the albums of a followed artist that came out since <paramref name="since"/>
    /// and that nobody has or asked for. Returns the requests it added, already handed over.
    /// Throws when the provider cannot list what the artist released.
    /// </summary>
    public async Task<IReadOnlyList<MediaRequest>> AddNewReleasesAsync(
        MediaRequest artistRequest, DateOnly since, CancellationToken cancellationToken = default)
    {
        var releases = await music.ReadArtistReleasesAsync(artistRequest.ExternalId, cancellationToken);
        var fulfiller = await fulfillers.FindForAsync(MediaType.MusicAlbum, cancellationToken);
        var added = await AddAlbumsAsync(
            artistRequest,
            releases.Where(r => r.ReleaseDate is { } date && date >= since),
            fulfiller,
            fromFollow: true,
            cancellationToken);
        return added;
    }

    public void Decline(MediaRequest request, Guid decidedByUserId, string? reason)
    {
        request.Status = MediaRequestStatus.Declined;
        request.DecidedAt = timeProvider.GetUtcNow();
        request.DecidedByUserId = decidedByUserId;
        request.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim());
    }

    /// <summary>Hands again to its service an album request the service refused.</summary>
    public async Task RetryAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var fulfiller = await fulfillers.FindForAsync(request.MediaType, cancellationToken);
        if (fulfiller is null)
            return;

        request.Status = MediaRequestStatus.Approved;
        request.FailureReason = null;
        await SubmitAsync(request, fulfiller, cancellationToken);
    }

    /// <summary>Tells the clients of the requester, when the account still signs in.</summary>
    public async Task NotifyAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var identityUserId = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == request.UserId)
            .Select(u => u.IdentityUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrEmpty(identityUserId))
            return;

        try
        {
            await notifier.NotifyMediaRequestUpdatedAsync(
                identityUserId, request.MediaType, request.ExternalId, request.Status, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Request {RequestId} update could not be pushed", request.Id);
        }
    }

    private async Task ApproveArtistAsync(
        MediaRequest request, IMediaRequestFulfiller? fulfiller, CancellationToken cancellationToken)
    {
        request.FulfillerName = fulfiller?.Name;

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

        // Albums of this request the service refused the last time are handed over again.
        var failed = await context.MediaRequests
            .Where(r => r.ParentRequestId == request.Id && r.Status == MediaRequestStatus.Failed)
            .ToListAsync(cancellationToken);
        if (fulfiller is not null)
        {
            foreach (var child in failed)
            {
                child.Status = MediaRequestStatus.Approved;
                child.FailureReason = null;
                await SubmitAsync(child, fulfiller, cancellationToken);
            }
        }

        var added = await AddAlbumsAsync(request, releases, fulfiller, fromFollow: false, cancellationToken);

        // Nothing to fetch: the server has everything that was asked for.
        var hasAlbums = added.Count > 0
            || await context.MediaRequests.AnyAsync(r => r.ParentRequestId == request.Id, cancellationToken);
        if (!hasAlbums)
            MarkAvailable(request);
    }

    private async Task<List<MediaRequest>> AddAlbumsAsync(
        MediaRequest artistRequest,
        IEnumerable<ExternalTitle> releases,
        IMediaRequestFulfiller? fulfiller,
        bool fromFollow,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var kinds = MusicReleaseKinds.Split(artistRequest.ReleaseKinds);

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

        // An album someone already asked for is not asked twice, a refused request aside.
        var requested = (await context.MediaRequests
                .AsNoTracking()
                .Where(r => r.ProviderName == providerName && r.MediaType == MediaType.MusicAlbum && ids.Contains(r.ExternalId))
                .Where(r => r.Status != MediaRequestStatus.Declined)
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
                Title = release.Title,
                ReleaseYear = release.ReleaseYear,
                PosterUrl = release.PosterUrl,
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
            context.MediaRequests.Add(child);
            added.Add(child);

            if (fulfiller is not null)
                await SubmitAsync(child, fulfiller, cancellationToken);
        }

        return added;
    }

    private async Task SubmitAsync(MediaRequest request, IMediaRequestFulfiller fulfiller, CancellationToken cancellationToken)
    {
        try
        {
            request.FulfillerReference = await fulfiller.SubmitAsync(await BuildTargetAsync(request, cancellationToken), cancellationToken);
            request.FulfillerName = fulfiller.Name;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Request {RequestId} was refused by {Fulfiller}", request.Id, fulfiller.Name);
            request.Status = MediaRequestStatus.Failed;
            request.FailureReason = Truncate(ex.Message);
        }
    }

    // An album carries what its service needs: the provider is not asked again, which matters
    // when the albums of an artist are handed over in a row.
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
                ArtistName: request.Subtitle);
        }

        var details = await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken);
        return new FulfillmentTarget(
            request.MediaType,
            request.Title,
            request.ReleaseYear,
            TmdbId: string.Equals(request.ProviderName, "tmdb", StringComparison.OrdinalIgnoreCase) ? request.ExternalId : null,
            details?.TvdbId,
            details?.ImdbId);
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
