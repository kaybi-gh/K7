using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// What one account can use, for one series, among the ways of asking for it: the whole series,
/// chosen seasons, following the upcoming seasons, following as it watches. The request dialog
/// shows only these, the pages offer their entry when one is left, and the server answers
/// <c>CanRequest</c> with the same rule, so the three never disagree.
/// <para>
/// The whole series and following as it watches exclude each other: following as it watches
/// asks one season at a time, from the first the server lacks (<see cref="StartSeason"/>, asked
/// with the follow and counted in the quota), so it cannot also ask everything now. Following the
/// upcoming seasons goes with the whole series or chosen seasons; with following as it watches it
/// is redundant, so one request starts one of the two follows, never both.
/// </para>
/// </summary>
public sealed record SerieRequestPlan
{
    /// <summary>The seasons nobody has or asked for.</summary>
    public int RequestableCount { get; init; }

    /// <summary>The whole series may be asked: the right, a season to ask and enough quota for all of them.</summary>
    public bool MayWhole { get; init; }

    /// <summary>Seasons may be chosen: the right, a season to ask and quota left.</summary>
    public bool MaySeasons { get; init; }

    /// <summary>The upcoming seasons may be followed: the right, and the series is not followed so yet.</summary>
    public bool MayFollowUpcoming { get; init; }

    /// <summary>
    /// The series may be followed as it is watched: the right, the series is not followed so yet,
    /// and quota left when that follow starts by asking a season (<see cref="StartSeason"/>).
    /// </summary>
    public bool MayFollowWatching { get; init; }

    /// <summary>
    /// The season a follow as it is watched starts with: the first season the server does not
    /// have, when nobody asked for it yet. Null when the server has every season, or the first one
    /// it lacks is already asked for: the follow then asks nothing at once.
    /// </summary>
    public int? StartSeason { get; init; }

    /// <summary>Something is left to use.</summary>
    public bool CanRequest => MayWhole || MaySeasons || MayFollowUpcoming || MayFollowWatching;

    /// <summary>Only follows are left: no season can be asked now.</summary>
    public bool FollowsOnly => !MayWhole && !MaySeasons && (MayFollowUpcoming || MayFollowWatching);

    /// <summary>How many of the four ways are left.</summary>
    public int OptionCount =>
        (MayWhole ? 1 : 0) + (MaySeasons ? 1 : 0) + (MayFollowUpcoming ? 1 : 0) + (MayFollowWatching ? 1 : 0);

    /// <summary>What <paramref name="rights"/> leave usable on a series in this state.</summary>
    public static SerieRequestPlan Of(
        IReadOnlyCollection<ExternalSeasonDto> seasons,
        IReadOnlyCollection<SerieFollowDto> follows,
        IReadOnlyCollection<string> rights,
        int? quotaRemaining)
    {
        var requestable = seasons.Count(s => s.CanRequest);
        var start = StartSeasonOf(seasons);
        return new SerieRequestPlan
        {
            RequestableCount = requestable,
            MayWhole = rights.Contains(MediaRequestRights.SerieWhole)
                && requestable > 0
                && (quotaRemaining is null || quotaRemaining >= requestable),
            MaySeasons = rights.Contains(MediaRequestRights.SerieSeason) && requestable > 0 && quotaRemaining is not 0,
            MayFollowUpcoming = rights.Contains(MediaRequestRights.SerieUpcoming) && follows.All(f => f.Kind != SerieFollowKind.Upcoming),
            MayFollowWatching = rights.Contains(MediaRequestRights.SerieWatching)
                && follows.All(f => f.Kind != SerieFollowKind.Watching)
                && (start is null || quotaRemaining is not 0),
            StartSeason = start
        };
    }

    /// <summary>
    /// The first season the server does not have (specials aside), when it may be asked; null when
    /// the server has them all or that season is already asked for.
    /// </summary>
    public static int? StartSeasonOf(IEnumerable<ExternalSeasonDto> seasons) =>
        seasons
            .Where(s => s.Number >= SerieSeasonRules.MinSeason)
            .OrderBy(s => s.Number)
            .FirstOrDefault(s => s.State is not (ExternalSeasonState.Present or ExternalSeasonState.Partial))
            is { CanRequest: true } first
            ? first.Number
            : null;
}
