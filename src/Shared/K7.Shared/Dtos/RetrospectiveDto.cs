using K7.Shared.Enums;

namespace K7.Shared.Dtos;

/// <summary>
/// What a user played over a period (a calendar year most of the time), told as a story:
/// totals, habits, then music and video apart. Days, hours and months are in
/// <see cref="TimeZoneId"/>. Nothing here names a device, a peer or another user.
/// </summary>
public sealed record RetrospectiveDto
{
    /// <summary>First day of the period.</summary>
    public DateOnly From { get; init; }

    /// <summary>Last day of the period, included.</summary>
    public DateOnly To { get; init; }

    /// <summary>The calendar year when the period is exactly one, null for any other range.</summary>
    public int? Year { get; init; }

    public string TimeZoneId { get; init; } = "UTC";

    /// <summary>Whose retrospective this is. Null on the owner's own page.</summary>
    public string? OwnerDisplayName { get; init; }

    public DateTimeOffset GeneratedAt { get; init; }

    public double TotalHours { get; init; }
    public int TotalPlays { get; init; }
    public int UniqueItems { get; init; }

    /// <summary>Days with at least one play.</summary>
    public int ActiveDays { get; init; }

    /// <summary>Longest run of days in a row with at least one play.</summary>
    public int LongestStreakDays { get; init; }

    public RetrospectiveDayDto? BusiestDay { get; init; }

    /// <summary>Plays per hour of the day, 24 values from midnight.</summary>
    public IReadOnlyList<int> PlaysByHour { get; init; } = [];

    /// <summary>Plays per day of the week, 7 values from Monday.</summary>
    public IReadOnlyList<int> PlaysByDayOfWeek { get; init; } = [];

    public IReadOnlyList<RetrospectiveMonthDto> Months { get; init; } = [];

    /// <summary>Null when no music was played over the period.</summary>
    public RetrospectiveMusicDto? Music { get; init; }

    /// <summary>Null when no movie or episode was played over the period.</summary>
    public RetrospectiveVideoDto? Video { get; init; }

    /// <summary>What the user usually likes, to set against the period. Null when unknown.</summary>
    public RetrospectiveTasteDto? Taste { get; init; }

    /// <summary>The trait that stands out. Null when too little was played to tell.</summary>
    public RetrospectivePersonality? Personality { get; init; }

    /// <summary>
    /// Second titles earned by what was rated and reviewed. Like <see cref="Reviews"/>, only
    /// the owner reads them.
    /// </summary>
    public IReadOnlyList<RetrospectiveDistinction> Distinctions { get; init; } = [];

    /// <summary>What was rated and reviewed over the period. Null when nothing was, and for anyone but the owner.</summary>
    public RetrospectiveReviewsDto? Reviews { get; init; }

    /// <summary>
    /// What sets this retrospective apart, the rarest first. A kind is only there when the
    /// period stands out for it. Several can be about the same title: a reader that shows a
    /// few keeps the first one of each title.
    /// </summary>
    public IReadOnlyList<RetrospectiveFactDto> Facts { get; init; } = [];

    /// <summary>Where the user stands among the users of the server. Null when not allowed or too few users.</summary>
    public RetrospectiveServerRankDto? ServerRank { get; init; }

    public bool IsEmpty => TotalPlays == 0;
}

public sealed record RetrospectiveDayDto
{
    public DateOnly Date { get; init; }
    public double Hours { get; init; }
    public int Plays { get; init; }
}

public sealed record RetrospectiveMonthDto
{
    public int Year { get; init; }
    public int Month { get; init; }
    public double Hours { get; init; }
    public int Plays { get; init; }

    /// <summary>The track played the most that month. Null without music.</summary>
    public RetrospectiveItemDto? TopTrack { get; init; }
}

/// <summary>A track, an album, an artist, a movie or a serie in a ranking.</summary>
public sealed record RetrospectiveItemDto
{
    /// <summary>Null when the retrospective is read outside the owner's account.</summary>
    public Guid? Id { get; init; }

    /// <summary><c>MediaType</c> name: MusicTrack, MusicAlbum, MusicArtist, Movie or Serie.</summary>
    public string MediaType { get; init; } = string.Empty;

    public required string Name { get; init; }

    /// <summary>Artist of a track or an album.</summary>
    public string? Subtitle { get; init; }

    public string? ImageUrl { get; init; }
    public int PlayCount { get; init; }
    public double Hours { get; init; }
}

/// <summary>A genre or a decade with its share of the plays.</summary>
public sealed record RetrospectiveShareDto
{
    public required string Name { get; init; }
    public int PlayCount { get; init; }

    /// <summary>Share of the plays that carry it, from 0 to 100.</summary>
    public double Percent { get; init; }
}

public sealed record RetrospectiveMusicDto
{
    public double Hours { get; init; }
    public int Plays { get; init; }
    public int UniqueTracks { get; init; }
    public int UniqueArtists { get; init; }

    /// <summary>Tracks played for the first time over the period.</summary>
    public int DiscoveredTracks { get; init; }

    public IReadOnlyList<RetrospectiveItemDto> TopTracks { get; init; } = [];
    public IReadOnlyList<RetrospectiveItemDto> TopArtists { get; init; } = [];
    public IReadOnlyList<RetrospectiveItemDto> TopAlbums { get; init; } = [];
    public IReadOnlyList<RetrospectiveShareDto> TopGenres { get; init; } = [];
    public IReadOnlyList<RetrospectiveShareDto> TopDecades { get; init; } = [];

    /// <summary>The track played the most times in one day. Null under three plays.</summary>
    public RetrospectiveRepeatDto? MostRepeated { get; init; }

    /// <summary>The track played the most between midnight and five. Null when the nights were quiet.</summary>
    public RetrospectiveItemDto? LateNightTrack { get; init; }
}

public sealed record RetrospectiveRepeatDto
{
    public required RetrospectiveItemDto Track { get; init; }
    public DateOnly Date { get; init; }
    public int PlayCount { get; init; }
}

public sealed record RetrospectiveVideoDto
{
    public double Hours { get; init; }
    public int Movies { get; init; }
    public int Episodes { get; init; }
    public int Series { get; init; }

    /// <summary>Share of the movies and episodes watched with someone else, from 0 to 100.</summary>
    public double SharedPercent { get; init; }

    /// <summary>Average release year of the movies and series watched. Null when no title has a date.</summary>
    public int? AverageReleaseYear { get; init; }

    public IReadOnlyList<RetrospectiveItemDto> TopMovies { get; init; } = [];
    public IReadOnlyList<RetrospectiveItemDto> TopSeries { get; init; } = [];
    public IReadOnlyList<RetrospectiveShareDto> TopGenres { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopDirectors { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopActors { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopDecades { get; init; } = [];

    /// <summary>The most episodes of one serie in one day. Null under three episodes.</summary>
    public RetrospectiveBingeDto? BiggestBinge { get; init; }
}

public sealed record RetrospectiveBingeDto
{
    public required RetrospectiveItemDto Serie { get; init; }
    public DateOnly Date { get; init; }
    public int Episodes { get; init; }
}

/// <summary>The genres the user is drawn to over the whole life of the account.</summary>
public sealed record RetrospectiveTasteDto
{
    public IReadOnlyList<string> UsualVideoGenres { get; init; } = [];
    public IReadOnlyList<string> UsualMusicGenres { get; init; } = [];
}

public sealed record RetrospectiveServerRankDto
{
    /// <summary>Share of the other users who played less over the period, from 0 to 100.</summary>
    public int Percentile { get; init; }
}

/// <summary>The ratings and reviews of a period. Stars go from 0.5 to 5, whatever scale the rating was given on.</summary>
public sealed record RetrospectiveReviewsDto
{
    /// <summary>Titles rated or rated again over the period.</summary>
    public int Ratings { get; init; }

    /// <summary>Reviews written over the period.</summary>
    public int Reviews { get; init; }

    public double AverageStars { get; init; }

    /// <summary>The titles given the best rating of the period. Null under four stars.</summary>
    public RetrospectiveRatedGroupDto? Highest { get; init; }

    /// <summary>The titles given the worst rating of the period. Null over two stars.</summary>
    public RetrospectiveRatedGroupDto? Lowest { get; init; }
}

/// <summary>The titles that share one rating.</summary>
public sealed record RetrospectiveRatedGroupDto
{
    public double Stars { get; init; }

    /// <summary>Number of titles with this rating: <see cref="Items"/> only holds the latest ones.</summary>
    public int Count { get; init; }

    public IReadOnlyList<RetrospectiveItemDto> Items { get; init; } = [];
}

/// <summary>
/// One fact that sets a retrospective apart. What <see cref="Value"/>, <see cref="OtherValue"/>
/// and <see cref="Date"/> hold depends on the kind:
/// OnlyOne and Rewatch: the plays. Obsession: the plays, the days they span, the first day.
/// NewFavorite: the rank among the artists. SerieCompleted: the episodes.
/// AgainstTheGrain: the stars given, the stars of the public. WeeklyRitual: the day of the
/// week from Monday (0), the days it happened. TimeTravel: the release year of the item, the
/// release year of the other item. Faithful: the months. Discography: the tracks.
/// Bookends: the first title and its day, and the last title once the period is over.
/// </summary>
public sealed record RetrospectiveFactDto
{
    public RetrospectiveFactKind Kind { get; init; }
    public RetrospectiveItemDto? Item { get; init; }
    public RetrospectiveItemDto? OtherItem { get; init; }
    public double Value { get; init; }
    public double OtherValue { get; init; }
    public DateOnly? Date { get; init; }
}
