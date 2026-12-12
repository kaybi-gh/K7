namespace K7.Server.Domain.Entities.Metadatas.External;

/// <summary>One episode of a season as a provider lists it, to choose the one a file is.</summary>
public sealed record ExternalEpisodeSummary(
    int SeasonNumber,
    int EpisodeNumber,
    string? Title,
    int? Runtime,
    DateOnly? AirDate);
