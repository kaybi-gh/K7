namespace K7.Shared.Dtos.Entities.Medias;

/// <summary>
/// Where an episode reads its metadata from, and the episodes of one season of one provider to
/// choose another from.
/// </summary>
public sealed record EpisodeMetadataSourceDto
{
    public Guid EpisodeId { get; init; }
    public int SeasonNumber { get; init; }
    public int EpisodeNumber { get; init; }

    /// <summary>The provider that numbers the series.</summary>
    public string? NumberingProviderName { get; init; }

    /// <summary>The providers the series has an id for, that an episode can be read from.</summary>
    public IReadOnlyList<string> ProviderNames { get; init; } = [];

    /// <summary>The episode chosen for this one, null when it reads the one of its own number.</summary>
    public string? SourceProviderName { get; init; }
    public int? SourceSeasonNumber { get; init; }
    public int? SourceEpisodeNumber { get; init; }

    /// <summary>The provider and season <see cref="Candidates"/> are listed for.</summary>
    public string? ListedProviderName { get; init; }
    public int ListedSeasonNumber { get; init; }
    public IReadOnlyList<EpisodeMetadataCandidateDto> Candidates { get; init; } = [];

    /// <summary>The length of the video of the episode, in minutes, to compare with the candidates.</summary>
    public int? FileRuntime { get; init; }
}

public sealed record EpisodeMetadataCandidateDto
{
    public int SeasonNumber { get; init; }
    public int EpisodeNumber { get; init; }
    public string? Title { get; init; }
    public int? Runtime { get; init; }
    public DateOnly? AirDate { get; init; }
}
