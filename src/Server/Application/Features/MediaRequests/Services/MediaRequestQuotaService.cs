using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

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
        CancellationToken cancellationToken = default) =>
        (await GetStatusesAsync(userId, [mediaType], access, cancellationToken)).SingleOrDefault()?.Remaining;

    /// <summary>
    /// Where the user stands against the quota of each kind that has a limit for it: what is left,
    /// out of what, and when the oldest counted request leaves the period. The kinds without a limit
    /// are left out. One read of the requests serves every kind.
    /// </summary>
    public async Task<IReadOnlyList<MediaRequestQuotaStatusDto>> GetStatusesAsync(
        Guid userId,
        IReadOnlyCollection<MediaType> mediaTypes,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        var quotas = new List<(MediaType MediaType, MediaRequestQuotaDto Quota)>();
        foreach (var mediaType in mediaTypes)
        {
            if (await policyService.GetQuotaAsync(userId, mediaType, access, cancellationToken) is { } quota)
                quotas.Add((mediaType, quota));
        }

        if (quotas.Count == 0)
            return [];

        var kinds = quotas.Select(q => q.MediaType).ToList();
        // Dates are compared in memory: a user has few requests, and Sqlite stores them as text.
        var requests = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.UserId == userId || r.Participants.Any(p => p.UserId == userId))
            .Where(r => r.ParentRequestId == null && !r.FromFollow && r.Status != MediaRequestStatus.Declined)
            .Where(r => kinds.Contains(r.MediaType))
            .Select(r => new
            {
                r.MediaType,
                r.RequestedAt,
                r.Seasons,
                JoinedAt = r.Participants.Where(p => p.UserId == userId).Select(p => (DateTimeOffset?)p.JoinedAt).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        return
        [
            .. quotas.Select(q =>
            {
                var days = Math.Max(1, q.Quota.Days);
                var since = now.AddDays(-days);
                var counted = requests
                    .Where(r => r.MediaType == q.MediaType)
                    .Select(r => new
                    {
                        At = r.JoinedAt ?? r.RequestedAt,
                        Cost = q.MediaType == MediaType.Serie ? Math.Max(1, MediaRequest.ParseSeasons(r.Seasons).Count) : 1
                    })
                    .Where(r => r.At >= since)
                    .ToList();
                return new MediaRequestQuotaStatusDto
                {
                    MediaType = q.MediaType,
                    Limit = q.Quota.Limit,
                    Remaining = Math.Max(0, q.Quota.Limit - counted.Sum(r => r.Cost)),
                    Days = days,
                    NextReturnAt = counted.Count > 0 ? counted.Min(r => r.At).AddDays(days) : null
                };
            })
        ];
    }
}
