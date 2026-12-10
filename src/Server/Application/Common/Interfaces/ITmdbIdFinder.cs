using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Finds the number TMDb gives a movie or a series from its id at another provider.
/// </summary>
public interface ITmdbIdFinder
{
    /// <summary>
    /// The TMDb number of the movie or series that <paramref name="providerName"/> ("imdb" or
    /// "tvdb") knows as <paramref name="externalId"/>, or null when TMDb knows none. Throws when
    /// TMDb cannot be asked, so that a failure is not taken for an answer.
    /// </summary>
    Task<string?> FindAsync(
        MediaType mediaType,
        string providerName,
        string externalId,
        CancellationToken cancellationToken = default);
}
