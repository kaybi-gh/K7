using System.Globalization;

namespace K7.Server.Domain.Helpers;

/// <summary>
/// The shape an external id of a media must have to be stored. A TMDb id of a movie, a series,
/// a season or an episode is its number at TMDb: an IMDb id ("tt...") given to TMDb resolves to
/// that number, and it is the number that is kept. Stored under "tmdb", anything else never
/// matches the titles TMDb lists (Discover, Trakt, requests).
/// </summary>
public static class MediaExternalIdRules
{
    public const string TmdbProviderName = "tmdb";

    /// <summary>
    /// The TMDb movie a special of a series is, as TheTVDB links it. Kept apart from "tmdb": on
    /// an episode, "tmdb" is the number of the episode at TMDb, never the one of a movie.
    /// </summary>
    public const string TmdbMovieProviderName = "tmdbmovie";

    public const string FederationProviderName = "federation";

    /// <summary>The message a manual edit gets for a TMDb id that is not a positive number.</summary>
    public const string TmdbIdNotNumberMessage = "A TMDb id is a positive number, as TMDb gives it.";

    /// <summary>False for a value the provider cannot have given: a TMDb id that is not a positive number.</summary>
    public static bool IsValid(string? providerName, string? value)
    {
        if (string.IsNullOrWhiteSpace(providerName) || string.IsNullOrWhiteSpace(value))
            return false;

        return !IsTmdbProvider(providerName) || IsTmdbId(value);
    }

    /// <summary>True when the ids of <paramref name="providerName"/> are stored as TMDb ids.</summary>
    public static bool IsTmdbProvider(string? providerName) =>
        string.Equals(providerName?.Trim(), TmdbProviderName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(providerName?.Trim(), TmdbMovieProviderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>A positive number, without sign, spaces or leading zeros: the one spelling TMDb gives.</summary>
    public static bool IsTmdbId(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0
        && string.Equals(id.ToString(CultureInfo.InvariantCulture), value, StringComparison.Ordinal);

    /// <summary>
    /// Adds the id of <paramref name="providerName"/> to the ids of a media. A value that is not
    /// valid is left out. An id the media already has for that provider stays, unless it is not
    /// valid and the new one is: it is then replaced. True when the ids changed.
    /// </summary>
    public static bool Merge(ICollection<ExternalId> externalIds, string providerName, string value, Guid? mediaId = null)
    {
        if (!IsValid(providerName, value))
            return false;

        var trimmed = value.Trim();
        var existing = externalIds.FirstOrDefault(e =>
            string.Equals(e.ProviderName, providerName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (IsValid(existing.ProviderName, existing.Value) || string.Equals(existing.Value, trimmed, StringComparison.Ordinal))
                return false;

            existing.Value = trimmed;
            return true;
        }

        externalIds.Add(new ExternalId { ProviderName = providerName, Value = trimmed, MediaId = mediaId });
        return true;
    }

    /// <summary>The ids that may be stored on a media, the others left out.</summary>
    public static IEnumerable<ExternalId> OnlyValid(IEnumerable<ExternalId> externalIds) =>
        externalIds.Where(e => IsValid(e.ProviderName, e.Value));

    /// <summary>
    /// Puts the ids a provider just gave in place of the ids of a media. Ids that are not valid
    /// are left out, and nothing changes when none is left. Federation ids stay. An id of a
    /// provider the new ids do not name stays too, when it is valid and the new ids share an id
    /// with the old ones (the same title): TheTVDB often knows no TMDb id, and the TMDb id found
    /// elsewhere must not be lost at each refresh. True when the ids were replaced.
    /// </summary>
    public static bool Replace(ICollection<ExternalId> current, IEnumerable<ExternalId>? incoming)
    {
        var valid = OnlyValid(incoming ?? []).ToList();
        if (valid.Count == 0)
            return false;

        var sameTitle = current.Any(c => valid.Any(v =>
            string.Equals(c.ProviderName, v.ProviderName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.Value, v.Value, StringComparison.OrdinalIgnoreCase)));
        var kept = current
            .Where(c => c.ProviderName == FederationProviderName
                || (sameTitle
                    && IsValid(c.ProviderName, c.Value)
                    && !valid.Any(v => string.Equals(v.ProviderName, c.ProviderName, StringComparison.OrdinalIgnoreCase))))
            .ToList();

        current.Clear();
        foreach (var id in valid)
            current.Add(id);
        foreach (var id in kept)
            current.Add(id);
        return true;
    }
}
