namespace K7.Shared.Dtos;

public sealed record WatchStatsDto
{
    public string Period { get; init; } = "month";
    public double TotalWatchTimeHours { get; init; }
    public int TotalPlays { get; init; }
    public int UniqueItemsPlayed { get; init; }
    public IReadOnlyList<TopItemDto> TopItems { get; init; } = [];
    public IReadOnlyList<TopItemDto> TopSkippedItems { get; init; } = [];
    public IReadOnlyList<TopItemDto> TopArtists { get; init; } = [];
    public IReadOnlyList<TopItemDto> TopAlbums { get; init; } = [];
    public IReadOnlyList<TopItemDto> TopShows { get; init; } = [];
    public IReadOnlyList<GenreStatDto> TopGenres { get; init; } = [];

    /// <summary>Directors of movies and creators of series. Movies and series only, like the four lists below.</summary>
    public IReadOnlyList<TitleCountStatDto> TopDirectors { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopActors { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopStudios { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopNetworks { get; init; } = [];
    public IReadOnlyList<TitleCountStatDto> TopDecades { get; init; } = [];
    public IReadOnlyList<TopItemDto> TopDevices { get; init; } = [];
    public IReadOnlyList<TimeSeriesPointDto> PlaysOverTime { get; init; } = [];
    public IReadOnlyList<DayOfWeekPointDto> PlaysByDayOfWeek { get; init; } = [];
    public IReadOnlyList<HourOfDayPointDto> PlaysByHourOfDay { get; init; } = [];
    public PlaybackDetailsStatsDto? PlaybackDetails { get; init; }
}

/// <summary>
/// A person, a studio, a network or a decade, ranked on the movies and series played that carry
/// it. A serie counts for one title whatever the number of episodes.
/// </summary>
public sealed record TitleCountStatDto
{
    /// <summary>Id of the person or of the tag. Null for a decade.</summary>
    public Guid? Id { get; init; }

    public required string Name { get; init; }
    public int TitleCount { get; init; }

    /// <summary>Time spent on those titles over the period.</summary>
    public double WatchTimeHours { get; init; }
}

public sealed record PlaybackDetailsStatsDto
{
    public IReadOnlyList<LabelCountDto> PlaybackDecisions { get; init; } = [];
    public IReadOnlyList<LabelCountDto> TopAudioLanguages { get; init; } = [];
    public IReadOnlyList<LabelCountDto> TopSubtitleLanguages { get; init; } = [];
    public IReadOnlyList<LabelCountDto> TopResolutions { get; init; } = [];
    public IReadOnlyList<LabelCountDto> TopTranscodeReasons { get; init; } = [];
}

public sealed record LabelCountDto
{
    public required string Label { get; init; }
    public int Count { get; init; }
}

public sealed record TimeSeriesPointDto
{
    public required DateTime Date { get; init; }
    public int Count { get; init; }
}

public sealed record DayOfWeekPointDto
{
    public int Day { get; init; }
    public required string Name { get; init; }
    public int Count { get; init; }
}

public sealed record HourOfDayPointDto
{
    public int Hour { get; init; }
    public int Count { get; init; }
}
