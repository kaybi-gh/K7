using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Common;

/// <summary>What a line of a table shows next to the title of a media.</summary>
/// <param name="Title">Title of the media alone, without its serie or its artist.</param>
/// <param name="Detail">Artist, serie and episode code, or year.</param>
/// <param name="WideImageUrl">Backdrop of a movie or a serie, when it has one.</param>
internal sealed record MediaRowDetails(string? Title, string? Detail, string? WideImageUrl);

internal static class MediaRowDetailsResolver
{
    internal static async Task<Dictionary<Guid, MediaRowDetails>> GetByMediaIdAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        if (mediaIds.Count == 0)
            return [];

        var medias = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                m.Title,
                m.Type,
                m.ReleaseDate,
                BackdropId = m.Pictures
                    .Where(p => p.Type == MetadataPictureType.Backdrop)
                    .Select(p => (Guid?)p.Id)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var episodes = await context.Medias
            .AsNoTracking()
            .OfType<SerieEpisode>()
            .Where(e => mediaIds.Contains(e.Id))
            .Select(e => new { e.Id, SerieTitle = e.Serie!.Title, e.Season.SeasonNumber, e.EpisodeNumber })
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        var trackArtists = await context.Medias
            .AsNoTracking()
            .OfType<MusicTrack>()
            .Where(t => mediaIds.Contains(t.Id))
            .Select(t => new { t.Id, Artist = t.Artist != null ? t.Artist.Title : t.Album!.Artist!.Title })
            .ToDictionaryAsync(t => t.Id, t => t.Artist, cancellationToken);

        var albumArtists = await context.Medias
            .AsNoTracking()
            .OfType<MusicAlbum>()
            .Where(a => mediaIds.Contains(a.Id))
            .Select(a => new { a.Id, Artist = a.Artist != null ? a.Artist.Title : null })
            .ToDictionaryAsync(a => a.Id, a => a.Artist, cancellationToken);

        return medias.ToDictionary(
            m => m.Id,
            m => new MediaRowDetails(
                m.Title,
                m.Type switch
                {
                    MediaType.SerieEpisode when episodes.TryGetValue(m.Id, out var episode) =>
                        FormatEpisodeDetail(episode.SerieTitle, episode.SeasonNumber, episode.EpisodeNumber),
                    MediaType.MusicTrack => trackArtists.GetValueOrDefault(m.Id),
                    MediaType.MusicAlbum => albumArtists.GetValueOrDefault(m.Id),
                    MediaType.Movie or MediaType.Serie => m.ReleaseDate?.Year.ToString(),
                    _ => null
                },
                m.Type is MediaType.Movie or MediaType.Serie
                    ? MediaCoverPictureResolver.ToSmallPictureUrl(m.BackdropId)
                    : null));
    }

    private static string FormatEpisodeDetail(string? serieTitle, int seasonNumber, int episodeNumber)
    {
        var code = $"S{seasonNumber:D2}E{episodeNumber:D2}";
        return string.IsNullOrWhiteSpace(serieTitle) ? code : $"{serieTitle}, {code}";
    }
}
