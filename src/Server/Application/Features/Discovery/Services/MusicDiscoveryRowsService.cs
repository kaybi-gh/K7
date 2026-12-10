using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Builds the music carousels of the Discover page: artists and albums the server does not
/// have. Three of them start from the artists the account listens to, which the taste profile
/// gives: what they released lately, artists close to them, and the albums the server misses
/// from them. The others are the same for everybody, and come first when nothing was chosen.
/// </summary>
public sealed class MusicDiscoveryRowsService(
    IApplicationDbContext context,
    ITasteProfileService tasteProfileService,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
    ExternalTitleStateResolver stateResolver,
    DiscoveryGenreRowService genreRows,
    TimeProvider timeProvider)
{
    /// <summary>The albums the server must have from an artist before the missing ones are suggested.</summary>
    public const int MinOwnedAlbums = 3;

    private const int ListenedArtists = 40;
    private const int SimilarRows = 2;
    private const int GapArtists = 5;

    public async Task<IReadOnlyList<DiscoveryRowDto>> GetRowsAsync(
        Guid userId,
        Guid? sharedProfileId,
        AgeRestrictionGate? ageGate,
        DiscoveryPreferencesDto? preferences = null,
        CancellationToken cancellationToken = default)
    {
        // The kinds the account wants, in its order. A kind it turned off is not even asked
        // to the provider.
        var chosen = DiscoveryPreferencesRules.Normalize(preferences);
        var kinds = chosen.MusicRows
            .Where(r => r.Enabled)
            .Select(r => r.Kind)
            .ToList();
        if (kinds.Count == 0)
            return [];

        var personal = kinds.Any(k => k is DiscoveryRowKinds.MusicFromYourArtists
            or DiscoveryRowKinds.MusicSimilarArtists or DiscoveryRowKinds.MusicGaps);
        var artists = personal ? await ReadListenedArtistsAsync(userId, cancellationToken) : [];

        // Every row has its own source, and none is fast: they are all asked at once.
        var planned = await Task.WhenAll(kinds.Select(kind => PlanAsync(kind, artists, cancellationToken)));
        // The rows follow the chosen order of the kinds; the rows of personal kinds next to each
        // other come in turn (see DiscoveryRowsService.Arrange).
        var plans = DiscoveryRowsService.Arrange(planned.SelectMany(p => p), p => p.Kind, kinds);

        var keys = plans
            .SelectMany(p => p.Titles)
            .Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId))
            .Distinct()
            .ToList();
        var states = await stateResolver.ResolveAsync(
            music.ProviderName, keys, userId, sharedProfileId, cancellationToken, requestOffers: true);

        var rows = new List<DiscoveryRowDto>();
        var shown = new HashSet<ExternalTitleKey>();
        foreach (var plan in plans)
        {
            // A title shows once on the page, and never when the server has it.
            var candidates = plan.Titles
                .Where(t => !states.IsInCatalog(new ExternalTitleKey(t.MediaType, t.ExternalId)))
                .Where(t => !chosen.HideRequested || states.GetRequestStatus(new ExternalTitleKey(t.MediaType, t.ExternalId)) is null)
                .Where(t => !shown.Contains(new ExternalTitleKey(t.MediaType, t.ExternalId)))
                .DistinctBy(t => new ExternalTitleKey(t.MediaType, t.ExternalId));

            // The first missing album of each artist, then the second of each: one artist with
            // a long discography does not fill the row.
            if (plan.SpreadByArtist)
            {
                candidates = candidates
                    .GroupBy(t => t.ParentExternalId)
                    .SelectMany(g => g.Select((title, index) => (title, index)))
                    .OrderBy(x => x.index)
                    .Select(x => x.title);
            }

            var allowed = await catalog.FilterAsync(candidates, ageGate, DiscoveryRowsService.RowSize, cancellationToken);
            if (allowed.Count < DiscoveryRowsService.MinRowSize)
                continue;

            shown.UnionWith(allowed.Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId)));
            rows.Add(new DiscoveryRowDto
            {
                Kind = plan.Kind,
                Subject = plan.Subject,
                Items = allowed.Select(t => ExternalTitleStateResolver.ToDto(t, states)).ToList()
            });
        }

        // A row too short goes, and the turn is taken again on the rows that are left.
        rows = DiscoveryRowsService.Arrange(rows, r => r.Kind, kinds);

        if (kinds.Contains(DiscoveryRowKinds.GenreShortcuts)
            && await genreRows.GetRowAsync(userId, MediaType.MusicAlbum, ageGate, cancellationToken) is { } genreRow)
        {
            DiscoveryGenreRowService.Insert(rows, genreRow, kinds);
        }

        return rows;
    }

    private async Task<IReadOnlyList<RowPlan>> PlanAsync(
        string kind, List<ListenedArtist> artists, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case DiscoveryRowKinds.MusicFromYourArtists when artists.Count > 0:
                var theirs = artists.Select(a => a.ExternalId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return
                [
                    new RowPlan(
                        kind,
                        null,
                        (await music.GetFreshReleasesAsync(cancellationToken))
                            .Where(r => r.ParentExternalId is not null && theirs.Contains(r.ParentExternalId))
                            .ToList())
                ];

            case DiscoveryRowKinds.MusicSimilarArtists:
                var similar = await Task.WhenAll(artists
                    .Take(SimilarRows)
                    .Select(async artist => new RowPlan(
                        kind, artist.Name, await music.GetSimilarArtistsAsync(artist.ExternalId, cancellationToken))));
                return similar;

            case DiscoveryRowKinds.MusicGaps:
                return [new RowPlan(kind, null, await ReadGapsAsync(artists, cancellationToken), SpreadByArtist: true)];

            case DiscoveryRowKinds.MusicNewReleases:
                return [new RowPlan(kind, null, await ReadNewReleasesAsync(cancellationToken))];

            case DiscoveryRowKinds.MusicTrendingAlbums:
                return [new RowPlan(kind, null, await music.GetTrendingAlbumsAsync(cancellationToken))];

            case DiscoveryRowKinds.MusicTrendingArtists:
                return [new RowPlan(kind, null, await music.GetTrendingArtistsAsync(cancellationToken))];

            default:
                return [];
        }
    }

    // Thousands of albums come out in a month, most of them by artists nobody heard of, and
    // the list does not say which are listened to. The ones kept are by the artists listened
    // to the most these days, the most listened first.
    private async Task<IReadOnlyList<ExternalTitle>> ReadNewReleasesAsync(CancellationToken cancellationToken)
    {
        var freshTask = music.GetFreshReleasesAsync(cancellationToken);
        var popularTask = music.GetPopularArtistsAsync(cancellationToken);
        var fresh = await freshTask;
        var rank = (await popularTask)
            .Select((artist, index) => (artist.ExternalId, index))
            .DistinctBy(x => x.ExternalId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.ExternalId, x => x.index, StringComparer.OrdinalIgnoreCase);

        return fresh
            .Where(r => r.ReleaseKind is MusicReleaseKinds.Album or MusicReleaseKinds.Ep)
            .Where(r => r.ParentExternalId is not null && rank.ContainsKey(r.ParentExternalId))
            .OrderBy(r => rank[r.ParentExternalId!])
            .ToList();
    }

    /// <summary>
    /// The artists of the catalog the account listens to, the ones it likes the most first,
    /// with the identifier the music provider knows them by.
    /// </summary>
    private async Task<List<ListenedArtist>> ReadListenedArtistsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await tasteProfileService.GetAsync(userId, cancellationToken);
        var liked = profile.Affinities
            .Where(a => a is { Domain: TasteDomain.Music, Kind: TasteAffinityKind.Artist, EntityId: not null, Weight: > 0 })
            .OrderByDescending(a => a.Weight)
            .Select(a => a.EntityId!.Value)
            .Distinct()
            .Take(ListenedArtists)
            .ToList();
        if (liked.Count == 0)
            return [];

        var providerName = music.ProviderName;
        var found = await context.Medias
            .OfType<MusicArtist>()
            .AsNoTracking()
            .Where(a => liked.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                a.Title,
                ExternalId = a.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).FirstOrDefault(),
                Albums = a.Albums.Count
            })
            .ToListAsync(cancellationToken);

        return found
            .Where(a => ExternalMusicCatalogService.IsIdentifier(a.ExternalId) && !string.IsNullOrWhiteSpace(a.Title))
            .OrderBy(a => liked.IndexOf(a.Id))
            .Select(a => new ListenedArtist(a.ExternalId!, a.Title!, a.Albums))
            .ToList();
    }

    // Studio albums only, already out: a discography is not "to complete" with every single
    // and every live recording.
    private async Task<IReadOnlyList<ExternalTitle>> ReadGapsAsync(
        List<ListenedArtist> artists, CancellationToken cancellationToken)
    {
        var thisYear = timeProvider.GetUtcNow().Year;
        var chosen = artists.Where(a => a.AlbumCount >= MinOwnedAlbums).Take(GapArtists).ToList();
        var discographies = await Task.WhenAll(
            chosen.Select(artist => music.GetArtistReleasesAsync(artist.ExternalId, cancellationToken: cancellationToken)));

        return chosen
            .SelectMany((artist, index) => discographies[index]
                .Where(r => r.MediaType == MediaType.MusicAlbum && r.ReleaseKind == MusicReleaseKinds.Album)
                .Where(r => r.ReleaseYear is { } year && year <= thisYear)
                .Select(r => r with { Subtitle = r.Subtitle ?? artist.Name, ParentExternalId = r.ParentExternalId ?? artist.ExternalId }))
            .ToList();
    }

    private sealed record ListenedArtist(string ExternalId, string Name, int AlbumCount);

    private sealed record RowPlan(string Kind, string? Subject, IReadOnlyList<ExternalTitle> Titles, bool SpreadByArtist = false);
}
