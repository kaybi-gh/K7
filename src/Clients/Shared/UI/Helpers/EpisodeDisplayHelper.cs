using K7.Shared.Dtos.Entities.Medias;

namespace K7.Clients.Shared.UI.Helpers;

public static class EpisodeDisplayHelper
{
    public static DateOnly? GetAirDate(LiteSerieEpisodeDto episode) =>
        episode.AirDate ?? episode.ReleaseDate;

    public static string? FormatAirDate(LiteSerieEpisodeDto episode) =>
        GetAirDate(episode)?.ToString("d MMMM yyyy");

    /// <summary>Length in minutes, 0 when it is not known.</summary>
    public static int GetMinutes(LiteSerieEpisodeDto episode)
    {
        if (episode.Runtime is > 0)
            return episode.Runtime.Value;

        return episode.Duration is >= 30 ? (int)Math.Round(episode.Duration.Value / 60d) : 0;
    }

    public static string? FormatDuration(LiteSerieEpisodeDto episode) =>
        episode.Runtime is > 0 || episode.Duration is >= 30 ? FormatMinutes(GetMinutes(episode)) : null;

    public static string? FormatRating(LiteSerieEpisodeDto episode) =>
        episode.Rating is > 0 ? episode.Rating.Value.ToString("N1") : null;

    public static string FormatMinutes(int totalMinutes)
    {
        if (totalMinutes >= 60)
        {
            var hours = totalMinutes / 60;
            var mins = totalMinutes % 60;
            return mins > 0 ? $"{hours}h{mins:00}" : $"{hours}h";
        }

        return $"{totalMinutes}min";
    }
}
