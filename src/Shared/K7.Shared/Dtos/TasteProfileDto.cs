namespace K7.Shared.Dtos;

public enum TasteAffinityKind
{
    Genre,
    Studio,
    Network,
    Person,
    Artist,
    Decade
}

/// <summary>One thing a user is drawn to: a genre, a studio, a person, an artist or a decade.</summary>
public record TasteAffinityDto
{
    public required TasteAffinityKind Kind { get; init; }

    /// <summary>Id of the tag, person or artist. Null for a decade.</summary>
    public Guid? EntityId { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>Strength from 0 to 1, relative to the strongest affinity of the same kind.</summary>
    public required double Score { get; init; }

    /// <summary>Number of movies, series or albums that support this affinity.</summary>
    public required int ItemCount { get; init; }
}

/// <summary>
/// What a user likes, derived from what they finished, replayed and rated. Affinities are sorted
/// by kind, strongest first.
/// </summary>
public record TasteProfileDto
{
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Number of movies, series and albums the profile is built from.</summary>
    public int SampleSize { get; init; }

    public List<TasteAffinityDto> Affinities { get; init; } = [];
}
