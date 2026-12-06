namespace K7.Shared.Dtos;

public enum TasteAffinityKind
{
    Genre,
    Studio,
    Network,

    /// <summary>
    /// A person whatever the role, with director, writer and actor credits weighed together.
    /// It feeds recommendations and is never sent to a client: profiles show
    /// <see cref="Director"/> and <see cref="Actor"/> instead.
    /// </summary>
    Person,
    Artist,
    Decade,

    /// <summary>A person followed as the director of movies or the creator of series.</summary>
    Director,

    /// <summary>A person followed as one of the first actors of the cast.</summary>
    Actor
}

/// <summary>
/// The side of the catalog an affinity comes from. Movies and series are one taste, music is
/// another: a genre or a decade is followed apart in each.
/// </summary>
public enum TasteDomain
{
    Video,
    Music
}

/// <summary>One thing a user is drawn to: a genre, a studio, a director, an actor, an artist or a decade.</summary>
public record TasteAffinityDto
{
    public required TasteAffinityKind Kind { get; init; }

    public TasteDomain Domain { get; init; }

    /// <summary>Id of the tag, person or artist. Null for a decade.</summary>
    public Guid? EntityId { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>Strength from 0 to 1, relative to the strongest affinity of the same kind.</summary>
    public required double Score { get; init; }

    /// <summary>Number of movies, series or albums that support this affinity.</summary>
    public required int ItemCount { get; init; }
}

/// <summary>
/// What a user likes, derived from what they finished, replayed and rated. Affinities are grouped
/// by domain, video first, then by kind (genres, studios, networks, directors, actors, artists,
/// decades), strongest first.
/// </summary>
public record TasteProfileDto
{
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Number of movies, series and albums the profile is built from.</summary>
    public int SampleSize { get; init; }

    /// <summary>Number of movies and series the video affinities are built from.</summary>
    public int VideoSampleSize { get; init; }

    /// <summary>Number of albums the music affinities are built from.</summary>
    public int MusicSampleSize { get; init; }

    /// <summary>Number of track plays behind <see cref="MusicSampleSize"/>.</summary>
    public int MusicPlayCount { get; init; }

    public List<TasteAffinityDto> Affinities { get; init; } = [];
}
