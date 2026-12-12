namespace K7.Server.Domain.Entities.Medias;

/// <summary>
/// A movie of a series, as TheTVDB lists it among the specials: a special that is a TMDb movie.
/// The series page shows it with its other films, whether the server has it in a library of
/// movies, among the specials of the series, or not at all.
/// </summary>
public class SerieLinkedMovie : BaseEntity
{
    public Guid SerieId { get; set; }
    public Serie Serie { get; set; } = null!;

    /// <summary>The number of the movie at TMDb.</summary>
    public required string TmdbMovieId { get; set; }

    /// <summary>The name of the special at TheTVDB, shown when TMDb does not answer.</summary>
    public string? Title { get; set; }

    /// <summary>The number of the special at TheTVDB, in the season 0 of the series.</summary>
    public int? SpecialEpisodeNumber { get; set; }
}
