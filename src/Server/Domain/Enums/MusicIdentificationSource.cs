namespace K7.Server.Domain.Enums;

/// <summary>
/// Which step of the music identification cascade produced the album identity.
/// </summary>
public enum MusicIdentificationSource
{
    /// <summary>No provider identity: the album is described by local tags and folders only.</summary>
    None = 0,

    /// <summary>MusicBrainz ids embedded in the file tags.</summary>
    EmbeddedId = 1,

    /// <summary>Exact search with the album and artist agreed on by the tags.</summary>
    TagSearch = 2,

    /// <summary>Same search with editions, brackets and featured artists stripped.</summary>
    RelaxedSearch = 3,

    /// <summary>Search with the album and artist read from the folder names.</summary>
    FolderSearch = 4,

    /// <summary>Releases found from the track titles when album and artist are unusable.</summary>
    TracklistSearch = 5,

    /// <summary>Picked by an administrator. Never replaced by an automatic pass.</summary>
    Manual = 7,

    /// <summary>An administrator confirmed the local description. Never searched again.</summary>
    Local = 8
}
