using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Counts what a user asked for lately. Adding a title to the watchlist is free: only requests
/// count, a refused one aside. Administrators have no limit. Music has one quota: an album and
/// a whole artist count for one each, and the albums an artist request brings count for nothing.
/// </summary>
public sealed class MediaRequestQuotaService(IApplicationDbContext context, TimeProvider timeProvider)
{
    /// <summary>Requests of this kind the user may still send. Null when there is no limit.</summary>
    public async Task<int?> GetRemainingAsync(
        Guid userId,
        MediaType mediaType,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        if (access.IsAdministrator)
            return null;

        var isMusic = mediaType is MediaType.MusicAlbum or MediaType.MusicArtist;
        var (limit, days) = mediaType switch
        {
            MediaType.Serie => (access.Settings.SerieQuotaLimit, access.Settings.SerieQuotaDays),
            MediaType.MusicAlbum or MediaType.MusicArtist => (access.Settings.MusicQuotaLimit, access.Settings.MusicQuotaDays),
            _ => (access.Settings.MovieQuotaLimit, access.Settings.MovieQuotaDays)
        };

        if (limit <= 0)
            return null;

        // Dates are compared in memory: a user has few requests, and Sqlite stores them as text.
        var requestedAt = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.UserId == userId && r.ParentRequestId == null && r.Status != MediaRequestStatus.Declined)
            .Where(r => isMusic
                ? r.MediaType == MediaType.MusicAlbum || r.MediaType == MediaType.MusicArtist
                : r.MediaType == mediaType)
            .Select(r => r.RequestedAt)
            .ToListAsync(cancellationToken);

        var since = timeProvider.GetUtcNow().AddDays(-Math.Max(1, days));
        var used = requestedAt.Count(d => d >= since);
        return Math.Max(0, limit - used);
    }
}
