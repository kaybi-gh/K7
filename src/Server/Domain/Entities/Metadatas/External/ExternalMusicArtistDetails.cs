namespace K7.Server.Domain.Entities.Metadatas.External;

public class ExternalMusicArtistDetails
{
    public string? Name { get; init; }
    public string? OriginalName { get; init; }
    public string? SortName { get; init; }
    public string? Biography { get; init; }
    public string? ImageUrl { get; init; }

    /// <summary>A wide picture of the artist, to put behind its page.</summary>
    public string? BackdropUrl { get; init; }
    public string? Country { get; init; }
    public DateOnly? FormedOn { get; init; }
    public string? MusicBrainzArtistId { get; init; }
    public string? WikidataId { get; init; }
    public string? SpotifyId { get; init; }
    public string? ImdbId { get; init; }
    public IReadOnlyList<ExternalMusicArtistMember>? Members { get; init; }
}

public class ExternalMusicArtistMember
{
    public required string Name { get; init; }
    public string? MusicBrainzArtistId { get; init; }
    public string? Role { get; init; }
    public bool IsActive { get; init; } = true;
}
