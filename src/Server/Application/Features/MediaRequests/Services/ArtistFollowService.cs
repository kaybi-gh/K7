using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Keeps the followed artists up to date: asks for what they released since their request was
/// accepted, and hands again to its service an album that was refused not long ago. An artist
/// that cannot be checked never stops the others. A follow asks in the name of an account:
/// nothing is asked while music requests are switched off, nor for an account that may no
/// longer ask. The follow is kept, and resumes when the account may ask again. The kinds of
/// release it brings are read again at each check: an account that may no longer ask for EPs
/// or singles gets none, even from an artist it followed with them.
/// </summary>
public sealed class ArtistFollowService(
    IApplicationDbContext context,
    MediaRequestProcessor processor,
    IDiscoveryAccessService accessService,
    MediaRequestPolicyService policyService,
    MediaRequestGate gate,
    MediaRequestSubmissionSignal submissions,
    MediaRequestEventPublisher events,
    TimeProvider timeProvider,
    ILogger<ArtistFollowService> logger)
{
    /// <summary>How long an album its service refused is handed over again, once per check.</summary>
    public static readonly TimeSpan RetryWindow = TimeSpan.FromHours(48);

    /// <summary>Checks every followed artist. Returns the number of albums it asked for.</summary>
    public async Task<int> CheckAsync(CancellationToken cancellationToken = default)
    {
        // A daily check nobody is waiting for: its calls go after the ones of the pages.
        using var background = OutboundRateLimiter.BeginBackground();
        await RetryRefusedAlbumsAsync(cancellationToken);

        var follows = await context.MediaRequests
            .Where(r => r.MediaType == MediaType.MusicArtist && r.FollowNewReleases)
            .Where(r => r.Status == MediaRequestStatus.Approved
                || r.Status == MediaRequestStatus.Available
                || r.Status == MediaRequestStatus.Failed)
            .OrderBy(r => r.RequestedAt)
            .ToListAsync(cancellationToken);

        var total = 0;
        // Per account: null when it may not ask, else the kinds of release it may ask for.
        var mayAsk = new Dictionary<Guid, IReadOnlyList<string>?>();
        foreach (var follow in follows)
        {
            if (!mayAsk.TryGetValue(follow.UserId, out var kinds))
            {
                var access = await accessService.GetForAsync(follow.UserId, cancellationToken);
                kinds = access.CanRequest(MediaType.MusicArtist)
                    ? await policyService.GetReleaseKindsAsync(follow.UserId, access, cancellationToken)
                    : null;
                mayAsk[follow.UserId] = kinds;
            }

            if (kinds is not null)
                total += await CheckArtistAsync(follow, kinds, cancellationToken);
        }

        if (total > 0)
            logger.LogInformation("{Count} new releases of followed artists were asked for", total);

        return total;
    }

    private async Task<int> CheckArtistAsync(MediaRequest follow, IReadOnlyList<string> kinds, CancellationToken cancellationToken)
    {
        // What was out when the request was accepted belongs to the request, not to the follow.
        var since = DateOnly.FromDateTime((follow.DecidedAt ?? follow.RequestedAt).UtcDateTime);

        IReadOnlyList<MediaRequest> added = [];
        try
        {
            using (await gate.EnterAsync(cancellationToken))
            {
                added = await processor.AddNewReleasesAsync(follow, since, kinds, cancellationToken);
                if (added.Count == 0)
                    return 0;

                await context.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // What could not be saved is let go, or it would fail the save of the next artist too.
            foreach (var album in added)
                MediaRequestPoster.Detach(context, album);
            context.MediaRequests.RemoveRange(added);
            logger.LogWarning(ex, "The new releases of followed artist {ExternalId} could not be checked", follow.ExternalId);
            return 0;
        }

        // Saved: the service that fetches them hears about them next.
        submissions.Notify();

        foreach (var album in added)
        {
            await processor.NotifyAsync(album, cancellationToken);
            await events.PublishAsync(album, cancellationToken);
        }

        return added.Count;
    }

    // A service that just learned about an artist may refuse its albums until it has read
    // what the artist released: the next check finds it ready.
    private async Task RetryRefusedAlbumsAsync(CancellationToken cancellationToken)
    {
        var limit = timeProvider.GetUtcNow() - RetryWindow;
        var refused = (await context.MediaRequests
                .Where(r => r.MediaType == MediaType.MusicAlbum && r.Status == MediaRequestStatus.Failed)
                .ToListAsync(cancellationToken))
            .Where(r => r.DecidedAt >= limit)
            .ToList();

        foreach (var album in refused)
        {
            try
            {
                await processor.RetryAsync(album, cancellationToken);
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Album request {RequestId} could not be handed over again", album.Id);
                continue;
            }

            if (album.Status != MediaRequestStatus.Failed)
            {
                await processor.NotifyAsync(album, cancellationToken);
                await events.PublishAsync(album, cancellationToken);
            }
        }
    }
}
