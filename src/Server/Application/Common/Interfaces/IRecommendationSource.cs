namespace K7.Server.Application.Common.Interfaces;

/// <summary>A movie, serie or album a source proposes, with the score the source gave it.</summary>
public readonly record struct RecommendationCandidate(Guid MediaId, double Score);

/// <summary>
/// One way of finding titles a user may like. A source returns its own candidates, best first,
/// without checking what the user may see: the engine merges the sources and applies library,
/// restriction and exclusion filters once.
/// </summary>
public interface IRecommendationSource
{
    /// <summary>Stable name, used in logs and tests.</summary>
    string Name { get; }

    /// <summary>Share of this source in the merged ranking. 1 is the reference.</summary>
    double Weight { get; }

    Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
