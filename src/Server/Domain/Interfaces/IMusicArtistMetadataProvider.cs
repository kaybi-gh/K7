using K7.Server.Domain.Entities.Metadatas.External;

namespace K7.Server.Domain.Interfaces;

public interface IMusicArtistMetadataProvider
{
    string ProviderName { get; }
    Task<ExternalMusicArtistDetails?> FetchByProviderIdAsync(string providerId, string language, CancellationToken cancellationToken = default);
    Task<ExternalMusicArtistDetails?> SearchByNameAsync(string artistName, string language, CancellationToken cancellationToken = default);

    /// <summary>
    /// A wide picture of the artist, to put behind its page, or null when the provider has
    /// none. Asked apart from the details: only an artist without one needs it.
    /// </summary>
    Task<string?> FetchBackdropUrlAsync(string providerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
