namespace K7.Shared.Dtos.Requests;

/// <summary>The episode of a provider an episode is. No provider: back to the one of its own number.</summary>
public sealed record SetEpisodeMetadataSourceRequest
{
    public string? ProviderName { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }
}
