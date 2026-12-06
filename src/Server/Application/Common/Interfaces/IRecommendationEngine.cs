using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common.Interfaces;

public sealed record RecommendationQuery(
    Guid UserId,
    Guid? SharedProfileId,
    Guid[]? LibraryIds,
    HashSet<MediaType>? MediaTypes,
    int PageNumber,
    int PageSize)
{
    /// <summary>Keeps the titles the user already played. Off for recommendations.</summary>
    public bool IncludePlayed { get; init; }
}

public interface IRecommendationEngine
{
    /// <summary>
    /// Merges every recommendation source into one ranking, leaves out what the user already
    /// played or may not see, and returns one page of it.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetRecommendedMediaIdsAsync(
        RecommendationQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps, in the same order, the candidates the user may see and, unless the query says
    /// otherwise, has not played, and returns one page of them.
    /// </summary>
    Task<IReadOnlyList<Guid>> FilterAsync(
        IReadOnlyList<Guid> orderedMediaIds,
        RecommendationQuery query,
        CancellationToken cancellationToken = default);
}
