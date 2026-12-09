namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The tone of the card of a genre on the Discover page: one of the colors of the theme, picked
/// from the identifier of the genre, so a genre keeps its color from one visit to the next and
/// follows the theme.
/// </summary>
public static class DiscoverGenreTones
{
    /// <summary>The tones, in the order they are given out.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "var(--color-accent)",
        "var(--color-info)",
        "var(--color-success)",
        "var(--color-warning)",
        "var(--color-error)",
        "var(--color-secondary)"
    ];

    /// <summary>
    /// The tone of one genre. The hash is computed here (FNV-1a): the one of a string changes
    /// with each run of the app.
    /// </summary>
    public static string For(string? genreId)
    {
        var hash = 2166136261u;
        foreach (var c in genreId ?? string.Empty)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return All[(int)(hash % (uint)All.Count)];
    }
}
