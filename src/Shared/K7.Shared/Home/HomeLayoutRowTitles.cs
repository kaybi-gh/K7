namespace K7.Shared.Home;

public static class HomeLayoutRowTitles
{
    public const string ContinueWatching = "ContinueWatching";
    public const string RecommendedForYou = "RecommendedForYou";
    public const string RecommendedVideo = "RecommendedVideo";
    public const string RecommendedMusic = "RecommendedMusic";
    public const string PopularOnServer = "PopularOnServer";
    public const string TrendingWorldwide = "TrendingWorldwide";
    public const string NewlyAddedInPrefix = "NewlyAddedIn|";
    public const string BecauseYouWatchedPrefix = "BecauseYouWatched|";
    public const string BecauseYouLikePrefix = "BecauseYouLike|";

    public static string NewlyAddedIn(string scope) => $"{NewlyAddedInPrefix}{scope}";

    public static bool TryParseNewlyAddedIn(string title, out string scope)
    {
        if (title.StartsWith(NewlyAddedInPrefix, StringComparison.Ordinal))
        {
            scope = title[NewlyAddedInPrefix.Length..];
            return true;
        }

        scope = string.Empty;
        return false;
    }

    public static string BecauseYouWatched(string seedTitle) => $"{BecauseYouWatchedPrefix}{seedTitle}";

    public static bool TryParseBecauseYouWatched(string title, out string seedTitle)
    {
        if (title.StartsWith(BecauseYouWatchedPrefix, StringComparison.Ordinal))
        {
            seedTitle = title[BecauseYouWatchedPrefix.Length..];
            return true;
        }

        seedTitle = string.Empty;
        return false;
    }

    public static string BecauseYouLike(string genre) => $"{BecauseYouLikePrefix}{genre}";

    public static bool TryParseBecauseYouLike(string title, out string genre)
    {
        if (title.StartsWith(BecauseYouLikePrefix, StringComparison.Ordinal))
        {
            genre = title[BecauseYouLikePrefix.Length..];
            return true;
        }

        genre = string.Empty;
        return false;
    }
}
