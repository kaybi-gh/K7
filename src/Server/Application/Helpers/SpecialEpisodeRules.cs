namespace K7.Server.Application.Helpers;

/// <summary>
/// The specials of a series (season 0) are numbered apart by each provider: S00E02 at TheTVDB
/// and S00E02 at TMDb are rarely the same episode. A special is never read from a provider
/// other than the one that numbers the series by its number alone: only when the length of
/// the file says the other provider is the one that has it.
/// </summary>
public static class SpecialEpisodeRules
{
    public const int SpecialsSeasonNumber = 0;

    // Minutes. Below this, the provider and the file agree whatever the share.
    private const int MinTolerance = 5;

    public static bool IsSpecial(int seasonNumber) => seasonNumber == SpecialsSeasonNumber;

    /// <summary>
    /// True when a file of <paramref name="fileDuration"/> can be the episode a provider gives
    /// <paramref name="runtimeMinutes"/> to: within a fifth of the length, five minutes at least.
    /// An unknown length on either side says nothing, and matches.
    /// </summary>
    public static bool RuntimeMatches(int? runtimeMinutes, TimeSpan? fileDuration)
    {
        if (runtimeMinutes is not > 0 || fileDuration is not { } duration || duration <= TimeSpan.Zero)
            return true;

        var tolerance = Math.Max(MinTolerance, runtimeMinutes.Value / 5.0);
        return Math.Abs(duration.TotalMinutes - runtimeMinutes.Value) <= tolerance;
    }

    /// <summary>True when both lengths are known and the file is not that episode.</summary>
    public static bool RuntimeContradicts(int? runtimeMinutes, TimeSpan? fileDuration) =>
        runtimeMinutes is > 0 && fileDuration is { } duration && duration > TimeSpan.Zero
        && !RuntimeMatches(runtimeMinutes, fileDuration);
}
