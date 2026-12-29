namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The tone of the card of a genre on the Discover page: one of the colors of the cards of My space,
/// picked from the identifier of the genre, so a genre keeps its color from one visit to the next.
/// </summary>
public static class DiscoverGenreTones
{
    /// <summary>The tones, in the order they are given out.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "#4c2d19",
        "#1e3751",
        "#1f3d26",
        "#403410",
        "#4e2929",
        "#3a2f4d"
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
