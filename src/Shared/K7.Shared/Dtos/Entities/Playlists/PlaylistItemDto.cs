using K7.Shared.Dtos.Entities;

namespace K7.Shared.Dtos.Entities.Playlists;

public sealed record PlaylistItemDto
{
    public Guid Id { get; init; }
    public Guid MediaId { get; init; }
    public int Order { get; init; }
    public string? MediaTitle { get; init; }
    public string? ArtistName { get; init; }
    public Guid? ArtistId { get; init; }
    public string? AlbumTitle { get; init; }
    public string? Genre { get; init; }
    public Guid? IndexedFileId { get; init; }
    public double? Duration { get; init; }
    public int? UserRating { get; init; }
    public UserMediaStateDto? UserState { get; init; }
    public IReadOnlyList<MetadataPictureDto>? Pictures { get; init; }
    public int? ReleaseYear { get; init; }

    /// <summary>An episode: its series and its numbers, to name it and to open its page.</summary>
    public Guid? SerieId { get; init; }
    public string? SerieTitle { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }

}
