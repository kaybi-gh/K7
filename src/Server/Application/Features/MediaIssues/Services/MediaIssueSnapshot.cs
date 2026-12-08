using System.Globalization;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;

namespace K7.Server.Application.Features.MediaIssues.Services;

/// <summary>
/// The title and the line under it a problem report keeps of its media, so the report still
/// says what it is about once the media is gone: the series and the episode, the artist of an
/// album or of a track.
/// </summary>
public static class MediaIssueSnapshot
{
    public const int MaxLength = 500;

    public static async Task<(string Title, string? Subtitle)> DescribeAsync(
        IApplicationDbContext context, BaseMedia media, CancellationToken cancellationToken = default)
    {
        var title = Fit(media.Title) ?? string.Empty;
        string? subtitle = media switch
        {
            SerieEpisode episode => await DescribeEpisodeAsync(context, episode.Id, cancellationToken),
            SerieSeason season => await context.Medias.OfType<SerieSeason>()
                .AsNoTracking()
                .Where(s => s.Id == season.Id)
                .Select(s => s.Serie.Title)
                .FirstOrDefaultAsync(cancellationToken),
            MusicTrack track => await DescribeTrackAsync(context, track.Id, cancellationToken),
            MusicAlbum album => await context.Medias.OfType<MusicAlbum>()
                .AsNoTracking()
                .Where(a => a.Id == album.Id)
                .Select(a => a.Artist == null ? null : a.Artist.Title)
                .FirstOrDefaultAsync(cancellationToken),
            _ => null
        };

        return (title, Fit(subtitle));
    }

    private static async Task<string?> DescribeEpisodeAsync(IApplicationDbContext context, Guid episodeId, CancellationToken cancellationToken)
    {
        var row = await context.Medias.OfType<SerieEpisode>()
            .AsNoTracking()
            .Where(e => e.Id == episodeId)
            .Select(e => new { Serie = e.Serie.Title, e.Season.SeasonNumber, e.EpisodeNumber })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
            return null;

        var number = string.Create(CultureInfo.InvariantCulture, $"S{row.SeasonNumber:00}E{row.EpisodeNumber:00}");
        return string.IsNullOrWhiteSpace(row.Serie) ? number : $"{row.Serie} - {number}";
    }

    private static async Task<string?> DescribeTrackAsync(IApplicationDbContext context, Guid trackId, CancellationToken cancellationToken)
    {
        var row = await context.Medias.OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => t.Id == trackId)
            .Select(t => new
            {
                Artist = t.Artist == null ? null : t.Artist.Title,
                AlbumArtist = t.Album.Artist == null ? null : t.Album.Artist.Title,
                Album = t.Album.Title
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
            return null;

        var artist = row.Artist ?? row.AlbumArtist;
        return string.IsNullOrWhiteSpace(artist) ? row.Album : $"{artist} - {row.Album}";
    }

    private static string? Fit(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }
}
