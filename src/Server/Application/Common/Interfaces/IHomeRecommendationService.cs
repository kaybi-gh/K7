using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common.Interfaces;

public interface IHomeRecommendationService
{
    /// <summary>
    /// Returns the "Recommended for you" titles: every recommendation source merged into one
    /// ranking. Titles the user already played are left out.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetRecommendedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the display title of the single most recent completed movie or serie used as the
    /// seed for the "Because you watched" row, or null when the user has no eligible seed.
    /// </summary>
    Task<string?> GetBecauseYouWatchedTitleAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns recommendations derived from the single most recent completed movie or serie. Returns
    /// an empty list when the user has no eligible seed or no recommendation data exists for it.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetBecauseYouWatchedMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the name of the genre the "Because you like" row is built on, or null when the
    /// taste profile of the user is too thin to name one.
    /// </summary>
    Task<string?> GetBecauseYouLikeGenreAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns unplayed titles of the genre that most sets the user apart, best match first.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetBecauseYouLikeMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the titles the most users of the server played to the end lately, most played
    /// first. Titles the user already played are kept: the row shows what the server watches.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetPopularOnServerMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the movies and series of the catalog that are trending worldwide this week, most
    /// watched first. Titles the user already played are kept.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetTrendingWorldwideMediaIdsAsync(
        Guid userId,
        Guid[]? libraryIds,
        HashSet<MediaType>? mediaTypes,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);
}
