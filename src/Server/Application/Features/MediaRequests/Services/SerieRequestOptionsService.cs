using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>What the request dialog of a series shows for one account.</summary>
/// <param name="CanRequest">Something is left to ask: a season, or a follow the series does not have.</param>
public sealed record SerieRequestOptions(
    IReadOnlyList<ExternalSeasonDto> Seasons,
    IReadOnlyList<SerieFollowDto> Follows,
    IReadOnlyList<string> Rights,
    int? QuotaRemaining,
    bool CanRequest);

/// <summary>
/// Gathers, for a series and one account, its seasons and where each stands, its follows, the
/// rights of the account in the series family and what is left of its quota. The page of a
/// series outside the catalog and the one of a series of the catalog read the same.
/// </summary>
public sealed class SerieRequestOptionsService(
    ExternalCatalogService catalog,
    SerieSeasonService seasonService,
    SerieFollowService followService,
    MediaRequestPolicyService policyService,
    MediaRequestQuotaService quotaService)
{
    public async Task<SerieRequestOptions> BuildAsync(
        Guid userId,
        bool viewerIsAdministrator,
        DiscoveryAccess access,
        ExternalTitleDetails details,
        CancellationToken cancellationToken = default)
    {
        var providerName = catalog.GetProviderName(MediaType.Serie);
        var seasons = await seasonService.GetSeasonsAsync(providerName, details, cancellationToken);
        var follows = await followService.ReadAsync(
            providerName, details.Title.ExternalId, userId, viewerIsAdministrator, cancellationToken);

        IReadOnlyList<string> rights = access.CanRequest(MediaType.Serie)
            ? await policyService.GetRightsAsync(userId, MediaType.Serie, access, cancellationToken)
            : [];
        var quota = rights.Count > 0
            ? await quotaService.GetRemainingAsync(userId, MediaType.Serie, access, cancellationToken)
            : null;

        return new SerieRequestOptions(seasons, follows, rights, quota, CanRequest(seasons, follows, rights, quota));
    }

    /// <summary>True when the account may ask for a season or start a follow the series does not have.</summary>
    public static bool CanRequest(
        IReadOnlyList<ExternalSeasonDto> seasons,
        IReadOnlyList<SerieFollowDto> follows,
        IReadOnlyCollection<string> rights,
        int? quotaRemaining)
    {
        var requestable = seasons.Count(s => s.CanRequest);
        var maySeasons = requestable > 0
            && quotaRemaining is not 0
            && (rights.Contains(MediaRequestRights.SerieSeason)
                || (rights.Contains(MediaRequestRights.SerieWhole) && (quotaRemaining is null || quotaRemaining >= requestable)));

        var mayFollow = (rights.Contains(MediaRequestRights.SerieUpcoming) && follows.All(f => f.Kind != SerieFollowKind.Upcoming))
            || (rights.Contains(MediaRequestRights.SerieWatching) && follows.All(f => f.Kind != SerieFollowKind.Watching));

        return maySeasons || mayFollow;
    }
}
