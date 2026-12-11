using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>What the signed-in account may ask for, for one kind of title.</summary>
/// <param name="MayRequest">
/// Requests and Discover of the kind are on for the account (a request starts from the page of
/// a title, which is part of Discover) and its rights allow one at least.
/// </param>
/// <param name="QuotaRemaining">What its quota leaves (seasons for a series). Null when there is no limit.</param>
/// <param name="ReleaseKinds">
/// For the music, the kinds of release its rights allow (<see cref="MediaRequestRights.ReleaseKindsOf"/>):
/// an album of another kind offers no request. Null for the other kinds of title.
/// </param>
public sealed record MediaRequestOffer(bool MayRequest, int? QuotaRemaining, IReadOnlyList<string>? ReleaseKinds = null);

/// <summary>
/// Reads once per list what the account may ask for, kind by kind, so a card decides its menu
/// without a call of its own (<see cref="ExternalTitleDto.RequestAction"/>).
/// </summary>
public sealed class MediaRequestOfferReader(
    IDiscoveryAccessService accessService,
    MediaRequestPolicyService policyService,
    MediaRequestQuotaService quotaService)
{
    /// <summary>The offer of each kind of <paramref name="mediaTypes"/>, for <paramref name="userId"/>, the signed-in account.</summary>
    public async Task<IReadOnlyDictionary<MediaType, MediaRequestOffer>> ReadAsync(
        Guid userId, IEnumerable<MediaType> mediaTypes, CancellationToken cancellationToken = default)
    {
        var access = await accessService.GetAsync(cancellationToken);
        var offers = new Dictionary<MediaType, MediaRequestOffer>();
        foreach (var mediaType in mediaTypes.Distinct())
        {
            if (!access.CanRequest(mediaType) || !access.CanDiscover(mediaType))
            {
                offers[mediaType] = new MediaRequestOffer(false, null);
                continue;
            }

            var rights = await policyService.GetRightsAsync(userId, mediaType, access, cancellationToken);
            var may = MediaRequestRights.AllowsAny(mediaType, rights);
            offers[mediaType] = new MediaRequestOffer(
                may,
                may ? await quotaService.GetRemainingAsync(userId, mediaType, access, cancellationToken) : null,
                mediaType is MediaType.MusicAlbum or MediaType.MusicArtist ? MediaRequestRights.ReleaseKindsOf(rights) : null);
        }

        return offers;
    }
}
