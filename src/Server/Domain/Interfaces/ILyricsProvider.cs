using K7.Server.Domain.Models;

namespace K7.Server.Domain.Interfaces;

public interface ILyricsProvider
{
    /// <summary>
    /// Looks up the lyrics of a track. Returns null when the provider does not know the track.
    /// Throws when the provider could not be reached, so the caller does not record a miss.
    /// </summary>
    Task<ExternalLyrics?> FindAsync(LyricsSearchQuery query, CancellationToken cancellationToken = default);
}
