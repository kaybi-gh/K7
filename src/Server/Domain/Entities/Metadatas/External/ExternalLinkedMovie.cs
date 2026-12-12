namespace K7.Server.Domain.Entities.Metadatas.External;

/// <summary>A special of a series that is a TMDb movie, as TheTVDB links it.</summary>
public sealed record ExternalLinkedMovie(string TmdbMovieId, int SpecialEpisodeNumber, string? Title);
