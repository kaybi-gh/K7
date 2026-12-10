using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The rules of the accounts waiting for one request. One title has one open request: a
/// second account adds its voice to it ("I want it too") instead of asking again, and its
/// voice counts against its own quota. The voice of an account whose requests are accepted at
/// once accepts the request; enough voices accept it too when the server set a threshold for
/// its kind, unless an administrator refused the title before.
/// </summary>
public sealed class MediaRequestVoices(IApplicationDbContext context)
{
    /// <summary>
    /// The requests of the account are accepted without an administrator: it is one, or the
    /// server approves on its own. Following what an artist releases always waits for an
    /// administrator, unless one asks.
    /// </summary>
    public static bool ApprovesAtOnce(DiscoveryAccess access, MediaRequest request) =>
        access.IsAdministrator || (access.Settings.AutoApproveRequests && !request.FollowNewReleases);

    /// <summary>What the request asks, as the options of a new one: the rights of an account that joins it are checked on them.</summary>
    public static MediaRequestOptions OptionsOf(MediaRequest request) => new()
    {
        WholeSeries = request.MediaType == MediaType.Serie && (request.WholeSeries || request.Seasons is null),
        Seasons = request.MediaType == MediaType.Serie ? request.SeasonNumbers.ToList() : [],
        ReleaseKinds = request.MediaType == MediaType.MusicArtist ? MusicReleaseKinds.Split(request.ReleaseKinds) : [],
        FollowNewReleases = request.FollowNewReleases,
        SkipBackCatalog = request.SkipBackCatalog
    };

    /// <summary>
    /// The pending request has as many accounts waiting as the threshold of its kind asks.
    /// Never for a followed artist, and never for a title an administrator refused before (for
    /// a series, one of the seasons it asks): that one waits for an administrator again.
    /// </summary>
    public async Task<bool> ReachesThresholdAsync(
        MediaRequest request, DiscoverySettingsDto settings, CancellationToken cancellationToken = default)
    {
        var threshold = settings.ApprovalThreshold(request.MediaType);
        if (threshold < ApprovalThresholdRules.Min || request.FollowNewReleases || request.Status != MediaRequestStatus.Pending)
            return false;

        if (request.RequesterIds.Count < threshold)
            return false;

        return !await WasDeclinedAsync(request, cancellationToken);
    }

    /// <summary>
    /// An administrator refused a request for the same title. For a series, a refusal counts
    /// when it shares a season with the request; a refusal or a request without seasons stands
    /// for the whole series.
    /// </summary>
    public async Task<bool> WasDeclinedAsync(MediaRequest request, CancellationToken cancellationToken = default)
    {
        var requestId = request.Id;
        var declined = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.Id != requestId
                && r.ProviderName == request.ProviderName
                && r.MediaType == request.MediaType
                && r.ExternalId == request.ExternalId
                && r.Status == MediaRequestStatus.Declined
                && r.DecidedByUserId != null)
            .Select(r => r.Seasons)
            .ToListAsync(cancellationToken);
        if (declined.Count == 0)
            return false;

        if (request.MediaType != MediaType.Serie)
            return true;

        var asked = request.SeasonNumbers;
        return declined.Any(seasons => seasons is null || asked.Count == 0 || MediaRequest.ParseSeasons(seasons).Intersect(asked).Any());
    }
}
