using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Counts what a user asked for lately. Adding a title to a wish collection is free: only requests
/// count, a refused one aside. Administrators have no limit. Each kind of title has its own
/// quota: movies, series, albums and artists. An artist brings many albums at once, which is
/// why it is counted apart; the albums it brings count for nothing. An administrator may give
/// an account a quota of its own, or none, for each kind (<see cref="MediaRequestPolicyService"/>).
/// </summary>
public sealed class MediaRequestQuotaService(
    IApplicationDbContext context,
    MediaRequestPolicyService policyService,
    TimeProvider timeProvider)
{
    /// <summary>Requests of this kind the user may still send. Null when there is no limit.</summary>
    public async Task<int?> GetRemainingAsync(
        Guid userId,
        MediaType mediaType,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        if (await policyService.GetQuotaAsync(userId, mediaType, access, cancellationToken) is not { } quota)
            return null;

        // Dates are compared in memory: a user has few requests, and Sqlite stores them as text.
        var requestedAt = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.UserId == userId && r.ParentRequestId == null && r.Status != MediaRequestStatus.Declined)
            .Where(r => r.MediaType == mediaType)
            .Select(r => r.RequestedAt)
            .ToListAsync(cancellationToken);

        var since = timeProvider.GetUtcNow().AddDays(-Math.Max(1, quota.Days));
        var used = requestedAt.Count(d => d >= since);
        return Math.Max(0, quota.Limit - used);
    }
}
