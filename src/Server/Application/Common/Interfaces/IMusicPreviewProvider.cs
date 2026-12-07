namespace K7.Server.Application.Common.Interfaces;

/// <summary>One track of an album at a service that lets a short part of it be heard.</summary>
/// <param name="Url">Where the part is played from. It stops working after a few minutes.</param>
public sealed record MusicPreviewTrack(int Disc, int Position, string Title, string Url);

/// <summary>
/// Finds an album at a service that lets a short part of each track be heard. The service names
/// nothing the way the music provider does: the album is looked for by the name of its artist
/// and its own. Implementations may throw when the service does not answer.
/// </summary>
public interface IMusicPreviewProvider
{
    /// <summary>Name of the service, shown as is next to what it gave.</summary>
    string Name { get; }

    /// <summary>
    /// The tracks of the album that can be heard, disc after disc. Empty when the service does
    /// not have the album.
    /// </summary>
    /// <param name="trackCount">How many tracks the album has at the music provider, to choose between two editions.</param>
    Task<IReadOnlyList<MusicPreviewTrack>> GetAlbumTracksAsync(
        string artist, string album, int trackCount, CancellationToken cancellationToken = default);
}
