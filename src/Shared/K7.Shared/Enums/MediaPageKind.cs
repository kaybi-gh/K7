namespace K7.Shared.Enums;

/// <summary>
/// The kinds of media pages that can have their own settings instead of the shared ones.
/// Stored in preferences as a key: only add values at the end.
/// </summary>
public enum MediaPageKind
{
    Movie,
    Series,
    Episode,
    Person,

    /// <summary>
    /// The page of a season. It has no hero of the same kind: its one setting is
    /// <see cref="SeasonPageLayout"/>, not a set of media page settings of its own.
    /// </summary>
    Season,

    /// <summary>The page of a music artist, in the catalog or out of it.</summary>
    Artist,

    /// <summary>
    /// The page of an album. It shows a cover and tracks, not a backdrop and rows of cards: it
    /// never follows the settings shared by the other pages. Same for the two kinds below.
    /// </summary>
    Album,

    /// <summary>The page of a playlist, dynamic or not, of music or of videos.</summary>
    Playlist,

    /// <summary>The page of a collection, dynamic or not.</summary>
    Collection
}
