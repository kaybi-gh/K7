using K7.Server.Domain.Entities.Metadatas.External;

namespace K7.Server.Domain.Interfaces;

/// <summary>
/// The movies of a series. TheTVDB lists them among the specials and links each to its TMDb
/// movie; TMDb has the movie only, never the special.
/// </summary>
public interface ISerieLinkedMovieProvider
{
    Task<IReadOnlyList<ExternalLinkedMovie>> ListLinkedMoviesAsync(string tvdbSeriesId, CancellationToken cancellationToken = default);
}
