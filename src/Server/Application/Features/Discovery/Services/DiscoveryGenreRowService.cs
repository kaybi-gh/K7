using System.Globalization;
using System.Text;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Builds the row of genre shortcuts of one tab of the Discover page: genres of the provider,
/// each a way into the Browse view, and no title. The genres of what the account watched or
/// listened to lately on this server come first, the most played first, then the other genres
/// of the provider in its own order.
/// </summary>
public sealed class DiscoveryGenreRowService(IApplicationDbContext context, ExternalCatalogService catalog)
{
    /// <summary>The cards of the row, at most.</summary>
    public const int MaxGenres = 12;

    // What the account played lately: its last titles of the kind, not its whole history.
    private const int RecentTitles = 60;
    private const int PartsPerTitle = 20;

    /// <summary>
    /// The row of one kind of title (movies, series or albums), or null when the provider gives
    /// no genre for it, which is when it cannot be reached. Albums have no row under an age
    /// restriction that hides unrated titles: music has no certification, so the Browse view
    /// would list nothing.
    /// </summary>
    public async Task<DiscoveryRowDto?> GetRowAsync(
        Guid userId, MediaType mediaType, AgeRestrictionGate? ageGate, CancellationToken cancellationToken = default)
    {
        if (!ExternalBrowseRules.IsBrowsable(mediaType))
            return null;

        if (mediaType == MediaType.MusicAlbum && ageGate is { HideUnratedTitles: true })
            return null;

        var genres = await catalog.GetGenresAsync(mediaType, cancellationToken);
        if (genres.Count == 0)
            return null;

        var played = await ReadPlayedGenresAsync(userId, mediaType, cancellationToken);
        return new DiscoveryRowDto
        {
            Kind = DiscoveryRowKinds.GenreShortcuts,
            Genres = [.. Order(played, genres, MaxGenres).Select(g => new ExternalGenreDto { Id = g.Id, Name = g.Name })]
        };
    }

    /// <summary>
    /// Puts the row of genres among the rows of titles where the order of the kinds chosen
    /// places it: before the first row of a kind that comes after it, last when none does.
    /// </summary>
    public static void Insert(List<DiscoveryRowDto> rows, DiscoveryRowDto genreRow, List<string> kinds)
    {
        var position = kinds.IndexOf(DiscoveryRowKinds.GenreShortcuts);
        var before = rows.FindIndex(row => kinds.IndexOf(row.Kind) > position);
        rows.Insert(before < 0 ? rows.Count : before, genreRow);
    }

    /// <summary>
    /// The genres of the provider that match the catalog genres <paramref name="played"/> (in
    /// that order), then the others in the order of the provider, up to <paramref name="max"/>.
    /// A catalog genre matches a genre of the provider by its name, or by its identifier (the
    /// tag of a music genre), whatever the case, the accents and the dashes, as the catalog
    /// stores the name the provider gave.
    /// </summary>
    public static IReadOnlyList<ExternalGenre> Order(IReadOnlyList<string> played, IReadOnlyList<ExternalGenre> genres, int max)
    {
        var ordered = new List<ExternalGenre>(Math.Min(max, genres.Count));
        foreach (var name in played)
        {
            var key = Key(name);
            var match = genres.FirstOrDefault(g => Key(g.Name) == key || Key(g.Id) == key);
            if (match is not null && !ordered.Contains(match))
                ordered.Add(match);
        }

        ordered.AddRange(genres.Where(g => !ordered.Contains(g)));
        return ordered.Take(max).ToList();
    }

    /// <summary>
    /// The genres of the titles of one kind the account played lately, the genre of the most
    /// titles first, then the one played the most recently. An episode counts for its series
    /// and a track for its album.
    /// </summary>
    private async Task<IReadOnlyList<string>> ReadPlayedGenresAsync(
        Guid userId, MediaType mediaType, CancellationToken cancellationToken)
    {
        var states = context.UserMediaStates
            .AsNoTracking()
            .Where(s => s.UserId == userId && (s.IsCompleted || s.PlayCount > 0) && s.LastInteractedAt != null)
            .OrderByDescending(s => s.LastInteractedAt);

        // An episode or a track is one part of its title: more of them are read to find as many titles.
        var recent = mediaType switch
        {
            MediaType.Serie => await states
                .Where(s => s.Media is SerieEpisode)
                .Take(RecentTitles * PartsPerTitle)
                .Select(s => new { MediaId = ((SerieEpisode)s.Media).SerieId, At = s.LastInteractedAt!.Value })
                .ToListAsync(cancellationToken),
            MediaType.MusicAlbum => await states
                .Where(s => s.Media is MusicTrack)
                .Take(RecentTitles * PartsPerTitle)
                .Select(s => new { MediaId = ((MusicTrack)s.Media).AlbumId, At = s.LastInteractedAt!.Value })
                .ToListAsync(cancellationToken),
            _ => await states
                .Where(s => s.Media is Movie)
                .Take(RecentTitles)
                .Select(s => new { s.MediaId, At = s.LastInteractedAt!.Value })
                .ToListAsync(cancellationToken)
        };

        // The last time each title was played, the most recent first.
        var titles = recent
            .GroupBy(p => p.MediaId)
            .Select(g => new Played(g.Key, g.Max(p => p.At)))
            .OrderByDescending(p => p.At)
            .Take(RecentTitles)
            .ToList();
        if (titles.Count == 0)
            return [];

        var ids = titles.Select(t => t.MediaId).ToList();
        var tags = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => ids.Contains(mt.MediaId) && mt.MetadataTag.Kind == MetadataTagKind.Genre)
            .Select(mt => new { mt.MediaId, mt.MetadataTag.DisplayName })
            .ToListAsync(cancellationToken);

        var lastPlayed = titles.ToDictionary(t => t.MediaId, t => t.At);
        return tags
            .Where(t => !string.IsNullOrWhiteSpace(t.DisplayName))
            .GroupBy(t => t.DisplayName.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Select(t => t.MediaId).Distinct().Count())
            .ThenByDescending(g => g.Max(t => lastPlayed[t.MediaId]))
            .Select(g => g.Key)
            .ToList();
    }

    // Lower case, without accents, dashes as spaces: "Science-Fiction" is "science fiction".
    private static string Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(c is '-' or '_' ? ' ' : char.ToLowerInvariant(c));
        }

        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private sealed record Played(Guid MediaId, DateTime At);
}
