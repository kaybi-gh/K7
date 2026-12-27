namespace K7.Shared.Enums;

/// <summary>
/// The rows under the header of a media page, as a set: the ones that are hidden, or the ones
/// that show as grids. Stored in preferences: only add values at the end.
/// </summary>
[Flags]
public enum MediaPageRows
{
    None = 0,
    Seasons = 1 << 0,

    /// <summary>The other episodes of the season, on the page of an episode.</summary>
    Episodes = 1 << 1,

    Cast = 1 << 2,
    Reviews = 1 << 3,

    /// <summary>"You might also like".</summary>
    Similar = 1 << 4,

    /// <summary>The other titles of the director of a movie or of the creator of a series.</summary>
    SamePerson = 1 << 5,

    /// <summary>The movies linked to a series.</summary>
    LinkedMovies = 1 << 6,

    Discography = 1 << 7,
    Filmography = 1 << 8,
    KnownFor = 1 << 9,
    TopTracks = 1 << 10,
    Albums = 1 << 11,
    SimilarArtists = 1 << 12,
    Members = 1 << 13
}
