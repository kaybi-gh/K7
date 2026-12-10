using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Counts what a user asked for lately. Adding a title to a wish collection is free: only requests
/// count, a refused one aside. Administrators have no limit. Each kind of title has its own
/// quota: movies, series, albums and artists. An artist brings many albums at once, which is
/// why it is counted apart; the albums it brings count for nothing. A series counts its seasons
/// (<see cref="MediaRequest.QuotaCost"/>), and what a follow asks counts for nothing. A request
/// the account added its voice to counts like one it made, from the day it joined. An
/// administrator may give an account a quota of its own, or none, for each kind
/// (<see cref="MediaRequestPolicyService"/>).
/// </summary>
public sealed class MediaRequestQuotaService(
    IApplicationDbContext context,
    MediaRequestPolicyService policyService,
    TimeProvider timeProvider)
{
    /// <summary>Requests of this kind the user may still send, seasons for a series. Null when there is no limit.</summary>
    public async Task<int?> GetRemainingAsync(
        Guid userId,
        MediaType mediaType,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        if (await policyService.GetQuotaAsync(userId, mediaType, access, cancellationToken) is not { } quota)
            return null;

        // Dates are compared in memory: a user has few requests, and Sqlite stores them as text.
        var requests = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.UserId == userId || r.Participants.Any(p => p.UserId == userId))
            .Where(r => r.ParentRequestId == null && !r.FromFollow && r.Status != MediaRequestStatus.Declined)
            .Where(r => r.MediaType == mediaType)
            .Select(r => new
            {
                r.RequestedAt,
                r.Seasons,
                JoinedAt = r.Participants.Where(p => p.UserId == userId).Select(p => (DateTimeOffset?)p.JoinedAt).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var since = timeProvider.GetUtcNow().AddDays(-Math.Max(1, quota.Days));
        var used = requests
            .Where(r => (r.JoinedAt ?? r.RequestedAt) >= since)
            .Sum(r => mediaType == MediaType.Serie ? Math.Max(1, MediaRequest.ParseSeasons(r.Seasons).Count) : 1);
        return Math.Max(0, quota.Limit - used);
    }
}
