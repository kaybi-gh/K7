using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>One title of a provider that the catalog has.</summary>
public readonly record struct ExternalCatalogMatch(MediaType MediaType, string Value, Guid MediaId);

/// <summary>
/// Finds in the catalog the titles a provider names. A movie, a series or an album counts when
/// it can be played; an artist when the catalog has one of its albums.
/// </summary>
public static class ExternalCatalogMatcher
{
    public static async Task<List<ExternalCatalogMatch>> FindAsync(
        IApplicationDbContext context,
        string providerName,
        IReadOnlyCollection<string> values,
        CancellationToken cancellationToken = default)
    {
        if (values.Count == 0)
            return [];

        var medias = context.Medias
            .AsNoTracking()
            .Where(m => m is Movie || m is Serie || m is MusicAlbum)
            .Where(m => m.ExternalIds.Any(e => e.ProviderName == providerName && values.Contains(e.Value)));
        medias = CatalogMediaAvailabilityHelper.WhereHasPlayableFiles(medias);

        var titles = await medias
            .Select(m => new
            {
                m.Id,
                IsShow = m is Serie,
                IsAlbum = m is MusicAlbum,
                Values = m.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).ToList()
            })
            .ToListAsync(cancellationToken);

        var artists = await context.Medias
            .OfType<MusicArtist>()
            .AsNoTracking()
            .Where(a => a.ExternalIds.Any(e => e.ProviderName == providerName && values.Contains(e.Value)))
            .Where(a => a.Albums.Any())
            .Select(a => new
            {
                a.Id,
                Values = a.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).ToList()
            })
            .ToListAsync(cancellationToken);

        // The same number can be a movie and a show at the provider: the kind is part of the key.
        var matches = new List<ExternalCatalogMatch>();
        foreach (var title in titles)
        {
            var mediaType = title.IsShow ? MediaType.Serie : title.IsAlbum ? MediaType.MusicAlbum : MediaType.Movie;
            matches.AddRange(title.Values.Select(v => new ExternalCatalogMatch(mediaType, v, title.Id)));
        }

        foreach (var artist in artists)
            matches.AddRange(artist.Values.Select(v => new ExternalCatalogMatch(MediaType.MusicArtist, v, artist.Id)));

        return matches;
    }
}
