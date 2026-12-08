using System.Globalization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>The page of the media a problem was reported on.</summary>
public static class MediaIssueRoutes
{
    /// <summary>Null when the media is gone, or when the place of a season or an episode is unknown.</summary>
    public static string? CatalogHref(MediaIssueDto issue)
    {
        if (issue.MediaId is not { } mediaId)
            return null;

        return issue.MediaType switch
        {
            MediaType.Movie => $"/movies/{mediaId}",
            MediaType.Serie => $"/series/{mediaId}",
            MediaType.SerieSeason when issue is { ParentMediaId: { } serieId, SeasonNumber: { } season } =>
                $"/series/{serieId}/seasons/{Number(season)}",
            MediaType.SerieEpisode when issue is { ParentMediaId: { } serieId, SeasonNumber: { } season, EpisodeNumber: { } episode } =>
                $"/series/{serieId}/seasons/{Number(season)}/episodes/{Number(episode)}",
            MediaType.MusicArtist => $"/music/artists/{mediaId}",
            MediaType.MusicAlbum => $"/music/albums/{mediaId}",
            // A track has no page of its own: its album shows it.
            MediaType.MusicTrack when issue.ParentMediaId is { } albumId => $"/music/albums/{albumId}",
            _ => null
        };
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
