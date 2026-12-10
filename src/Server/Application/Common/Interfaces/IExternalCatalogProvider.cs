using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// A movie, a series, an artist or an album as a metadata provider lists it. The server may not have it.
/// </summary>
/// <param name="Subtitle">The artist of an album.</param>
/// <param name="ReleaseKind">For an album, one of <c>MusicReleaseKinds</c>.</param>
/// <param name="ParentExternalId">For an album, the identifier of its artist.</param>
/// <param name="ReleaseDate">When the provider gives the day, not only the year.</param>
public sealed record ExternalTitle(
    MediaType MediaType,
    string ExternalId,
    string Title,
    int? ReleaseYear,
    string? PosterUrl,
    string? BackdropUrl,
    string? Overview,
    double? Rating,
    bool Adult = false,
    string? OriginalLanguage = null,
    string? Subtitle = null,
    string? ReleaseKind = null,
    string? ParentExternalId = null,
    DateOnly? ReleaseDate = null);

/// <summary>One season of a series at the provider. Season 0 holds the specials.</summary>
/// <param name="EpisodeCount">The episodes the provider lists, aired or announced.</param>
/// <param name="AirDate">When its first episode airs or aired. Null when the provider has no date yet.</param>
public sealed record ExternalSeason(int Number, string? Name, int EpisodeCount, DateOnly? AirDate, string? PosterUrl);

/// <summary>One track of an album at the provider.</summary>
public sealed record ExternalTrack(int Position, string Title, int? DurationSeconds);

/// <summary>Someone who made or played in a movie or a series, as the provider credits them.</summary>
/// <param name="Character">Who an actor plays. Null for someone behind the camera.</param>
/// <param name="Job">One of <c>ExternalCreditJobs</c> for someone behind the camera. Null for an actor.</param>
public sealed record ExternalCredit(string PersonExternalId, string Name, string? Character, string? Job, string? PictureUrl);

/// <summary>A person as the provider describes them. The server may not have them.</summary>
public sealed record ExternalPerson(
    string ExternalId,
    string Name,
    string? PictureUrl,
    string? Biography,
    DateOnly? Birthday,
    DateOnly? Deathday,
    string? BirthPlace,
    bool Adult = false);

/// <param name="EditionExternalId">For an album: the edition whose tracks are listed, the one a request asks for first.</param>
public sealed record ExternalTitleDetails(
    ExternalTitle Title,
    IReadOnlyList<string> Genres,
    string? ContentRating,
    int? RuntimeMinutes,
    string? Tagline,
    string? TvdbId,
    string? ImdbId,
    IReadOnlyList<TrailerInfo>? Trailers = null,
    IReadOnlyList<ExternalTrack>? Tracks = null,
    IReadOnlyList<ExternalCredit>? Credits = null,
    IReadOnlyList<ExternalSeason>? Seasons = null,
    string? EditionExternalId = null);

/// <summary>One page of a list the provider serves in pages.</summary>
public sealed record ExternalTitlePage(IReadOnlyList<ExternalTitle> Titles, bool HasMore)
{
    public static ExternalTitlePage Empty { get; } = new([], false);
}

/// <summary>What narrows a browse beyond what the visitor chose on the page.</summary>
/// <param name="Today">The day that separates the released titles from the upcoming ones.</param>
/// <param name="OriginalLanguages">ISO 639-1 codes to keep. Empty for every language.</param>
/// <param name="Region">ISO 3166-1 country whose release dates count for a movie. Null for the first release anywhere.</param>
public sealed record ExternalBrowseScope(DateOnly Today, IReadOnlyList<string> OriginalLanguages, string? Region)
{
    public ExternalBrowseScope(DateOnly today)
        : this(today, [], null)
    {
    }
}

/// <summary>A genre as the provider names it for one kind of title.</summary>
public sealed record ExternalGenre(string Id, string Name);

/// <summary>
/// Reads movies and series at a metadata provider without creating anything in the catalog.
/// Implementations do not cache and may throw: <c>ExternalCatalogService</c> handles both.
/// </summary>
public interface IExternalCatalogProvider
{
    /// <summary>Name stored on <c>ExternalId</c>, used to find the titles in the catalog.</summary>
    string ProviderName { get; }

    Task<ExternalTitleDetails?> GetDetailsAsync(MediaType mediaType, string externalId, string language, CancellationToken cancellationToken = default);

    /// <summary>Titles the provider recommends to the viewers of one title, best first.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetRecommendationsAsync(MediaType mediaType, string externalId, string language, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalTitle>> GetTrendingAsync(string language, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, string language, CancellationToken cancellationToken = default);

    /// <summary>Who a person is: name, picture, biography. Null when the provider does not know them.</summary>
    Task<ExternalPerson?> GetPersonAsync(string personExternalId, string language, CancellationToken cancellationToken = default);

    /// <summary>Movies and series a person directed, created or played in, most popular first.</summary>
    Task<IReadOnlyList<ExternalTitle>> GetPersonTitlesAsync(string personExternalId, string language, CancellationToken cancellationToken = default);

    /// <summary>Popular movies and series of one genre, given by its display name. Empty when the provider has no such genre.</summary>
    /// <param name="mediaType">The kind of title wanted. Null for both, movies and series in turn.</param>
    /// <param name="originalLanguages">When not empty, only titles made in one of these languages.</param>
    Task<IReadOnlyList<ExternalTitle>> GetGenreTitlesAsync(
        string genreName,
        MediaType? mediaType,
        IReadOnlyList<string> originalLanguages,
        string language,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of the movies or of the series of the provider, narrowed and ordered as asked.
    /// </summary>
    Task<ExternalTitlePage> BrowseAsync(ExternalBrowseRequest request, ExternalBrowseScope scope, string language, CancellationToken cancellationToken = default);

    /// <summary>The genres of the movies or of the series, in the order the provider lists them.</summary>
    Task<IReadOnlyList<ExternalGenre>> GetGenresAsync(MediaType mediaType, string language, CancellationToken cancellationToken = default);
}
