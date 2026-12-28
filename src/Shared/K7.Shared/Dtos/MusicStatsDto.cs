namespace K7.Shared.Dtos;

public sealed record TopItemDto
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Title of the media alone, without its serie or its artist. Null from an older server.</summary>
    public string? Title { get; init; }
    /// <summary>Artist, serie and episode code, or year.</summary>
    public string? Detail { get; init; }
    public string? ImageUrl { get; init; }
    public string? MediaType { get; init; }
    public int PlayCount { get; init; }
    /// <summary>Album id for tracks, or serie id for episodes/seasons.</summary>
    public Guid? ParentId { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }
    /// <summary>For a serie and one account: episodes already watched, specials left out.</summary>
    public int? WatchedEpisodes { get; init; }
    /// <summary>With <see cref="WatchedEpisodes"/>: episodes that can be played.</summary>
    public int? EpisodeCount { get; init; }
}

public sealed record GenreStatDto
{
    public required string Genre { get; init; }
    public int PlayCount { get; init; }
}
