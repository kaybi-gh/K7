using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Reads artists and albums at a music metadata provider without creating anything in the
/// catalog. An artist is known by its identifier at the provider, an album by the identifier
/// of its release group: the same ones the catalog stores. Implementations do not cache and
/// may throw: <c>ExternalMusicCatalogService</c> handles both.
/// </summary>
public interface IExternalMusicCatalogProvider
{
    /// <summary>Name stored on <c>ExternalId</c>, used to find the artists and albums in the catalog.</summary>
    string ProviderName { get; }

    /// <summary>An artist or an album. An album comes with its tracks when the provider lists them.</summary>
    Task<ExternalTitleDetails?> GetDetailsAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>Artists first, then albums, best match first in each.</summary>
    Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>Everything an artist released, whatever its kind, with the kind and the date of each.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetArtistReleasesAsync(string artistExternalId, CancellationToken cancellationToken = default);

    /// <summary>The artists listened to the most these days.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetTrendingArtistsAsync(CancellationToken cancellationToken = default);

    /// <summary>The albums listened to the most these days.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetTrendingAlbumsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The artists listened to the most over a month, many of them and without their picture:
    /// the list says who is known, to pick among everything that came out.
    /// </summary>
    Task<IReadOnlyList<ExternalTitle>> GetPopularArtistsAsync(CancellationToken cancellationToken = default);

    /// <summary>What came out in the last <paramref name="days"/> days, every artist included, latest first.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetFreshReleasesAsync(int days, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of the albums, EPs and singles of the provider, narrowed by the genre, the kind
    /// and the decade of <paramref name="request"/>. One call to the provider per page, in the
    /// order the provider gives: it has no order by date.
    /// </summary>
    Task<ExternalTitlePage> BrowseAlbumsAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default);

    /// <summary>Artists whose listeners are the listeners of one artist, closest first.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetSimilarArtistsAsync(string artistExternalId, CancellationToken cancellationToken = default);
}
