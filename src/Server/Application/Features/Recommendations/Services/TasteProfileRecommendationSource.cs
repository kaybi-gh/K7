using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>A genre that stands out in the taste of a user, used for the "Because you like" row.</summary>
public sealed record SignatureGenre(Guid TagId, string DisplayName);

/// <summary>
/// Proposes titles of the whole catalog that match the taste profile of the user: their genres,
/// studios, networks, people and artists. Unlike the provider lists, it does not need the title
/// to be listed by anyone, so it also works on a niche catalog and on music.
/// </summary>
public sealed class TasteProfileRecommendationSource(
    IApplicationDbContext context,
    ITasteProfileService tasteProfileService) : IRecommendationSource
{
    private const int MaxCandidates = 300;
    private const int MaxGenres = 12;
    private const int MaxDislikedGenres = 5;
    private const int MaxStudiosAndNetworks = 8;
    private const int MaxPersons = 40;
    private const int MaxArtists = 30;
    private const int SignatureGenreCandidates = 8;

    // A genre must rest on a few titles before a whole row is named after it.
    private const int SignatureGenreMinItems = 3;

    // People and artists are more specific than a genre, so a match counts more.
    private const double PersonFactor = 1.5;
    private const double ArtistFactor = 2;

    public string Name => "taste";

    public double Weight => 1;

    public Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        GetCandidatesAsync(userId, requiredTagId: null, cancellationToken);

    /// <summary>
    /// Same as <see cref="GetCandidatesAsync(Guid, CancellationToken)"/>, restricted to the titles
    /// that carry the given tag when one is given.
    /// </summary>
    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        Guid userId,
        Guid? requiredTagId,
        CancellationToken cancellationToken = default)
    {
        var profile = await tasteProfileService.GetAsync(userId, cancellationToken);
        if (profile.Affinities.Count == 0)
            return [];

        var scores = new Dictionary<Guid, double>();
        await AddTagScoresAsync(profile, scores, cancellationToken);
        await AddPersonScoresAsync(profile, scores, cancellationToken);
        await AddArtistScoresAsync(profile, scores, cancellationToken);

        IEnumerable<KeyValuePair<Guid, double>> candidates = scores.Where(x => x.Value > 0);
        if (requiredTagId is { } tagId)
        {
            var taggedIds = await context.MediaMetadataTags
                .AsNoTracking()
                .Where(mt => mt.MetadataTagId == tagId)
                .Select(mt => mt.MediaId)
                .ToHashSetAsync(cancellationToken);
            candidates = candidates.Where(x => taggedIds.Contains(x.Key));
        }

        return candidates
            .Where(x => !profile.ConsumedMediaIds.Contains(x.Key))
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key)
            .Take(MaxCandidates)
            .Select(x => new RecommendationCandidate(x.Key, x.Value))
            .ToList();
    }

    /// <summary>
    /// Returns the genre that most sets the user apart: one they play a lot and that is not
    /// everywhere in the catalog. Null when the profile is too thin to name one.
    /// </summary>
    public async Task<SignatureGenre?> GetSignatureGenreAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var profile = await tasteProfileService.GetAsync(userId, cancellationToken);
        // The row mixes video and music, so a genre followed in both counts as one here.
        var genres = profile.Affinities
            .Where(a => a.Kind == TasteAffinityKind.Genre && a.EntityId.HasValue)
            .GroupBy(a => a.EntityId!.Value)
            .Select(g => g.First() with { Weight = g.Sum(a => a.Weight), ItemCount = g.Sum(a => a.ItemCount) })
            .Where(a => a.Weight > 0 && a.ItemCount >= SignatureGenreMinItems)
            .OrderByDescending(a => a.Weight)
            .Take(SignatureGenreCandidates)
            .ToList();

        if (genres.Count == 0)
            return null;

        var tagIds = genres.Select(g => g.EntityId!.Value).ToList();
        var usage = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => tagIds.Contains(mt.MetadataTagId))
            .Where(mt => mt.Media is Movie || mt.Media is Serie || mt.Media is MusicAlbum)
            .GroupBy(mt => mt.MetadataTagId)
            .Select(g => new { TagId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TagId, x => x.Count, cancellationToken);

        var total = await CountCatalogAsync(cancellationToken);
        var best = genres
            .OrderByDescending(g => g.Weight * Rarity(total, usage.GetValueOrDefault(g.EntityId!.Value)))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First();

        return new SignatureGenre(best.EntityId!.Value, best.DisplayName);
    }

    private async Task AddTagScoresAsync(TasteProfile profile, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        // A genre liked in music says nothing about movies, and the other way round: each
        // domain scores its own titles.
        var videoWeights = TagWeights(profile, TasteDomain.Video);
        var musicWeights = TagWeights(profile, TasteDomain.Music);
        if (videoWeights.Count == 0 && musicWeights.Count == 0)
            return;

        var tagIds = videoWeights.Keys.Concat(musicWeights.Keys).Distinct().ToList();
        var assignments = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => tagIds.Contains(mt.MetadataTagId))
            .Where(mt => mt.Media is Movie || mt.Media is Serie || mt.Media is MusicAlbum)
            .Select(mt => new { mt.MediaId, mt.MetadataTagId, IsAlbum = mt.Media is MusicAlbum })
            .ToListAsync(cancellationToken);

        // A genre carried by most of the catalog says little: its matches count less.
        var total = await CountCatalogAsync(cancellationToken);
        var rarityByTagId = assignments
            .GroupBy(a => a.MetadataTagId)
            .ToDictionary(g => g.Key, g => Rarity(total, g.Count()));

        foreach (var assignment in assignments)
        {
            var weights = assignment.IsAlbum ? musicWeights : videoWeights;
            if (!weights.TryGetValue(assignment.MetadataTagId, out var weight))
                continue;

            var contribution = weight * rarityByTagId[assignment.MetadataTagId];
            scores[assignment.MediaId] = scores.GetValueOrDefault(assignment.MediaId) + contribution;
        }
    }

    private static Dictionary<Guid, double> TagWeights(TasteProfile profile, TasteDomain domain)
    {
        var affinities = profile.Affinities.Where(a => a.Domain == domain && a.EntityId.HasValue).ToList();
        var genres = affinities.Where(a => a.Kind == TasteAffinityKind.Genre).ToList();
        var liked = Normalize(genres.Where(a => a.Weight > 0).OrderByDescending(a => a.Weight).Take(MaxGenres));
        var disliked = Normalize(genres.Where(a => a.Weight < 0).OrderBy(a => a.Weight).Take(MaxDislikedGenres));
        var studios = Normalize(affinities
            .Where(a => a.Kind is TasteAffinityKind.Studio or TasteAffinityKind.Network && a.Weight > 0)
            .OrderByDescending(a => a.Weight)
            .Take(MaxStudiosAndNetworks));

        return liked.Concat(disliked).Concat(studios).ToDictionary(x => x.Id, x => x.Weight);
    }

    private async Task AddPersonScoresAsync(TasteProfile profile, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        var weightByPersonId = Normalize(profile.Affinities
                .Where(a => a.Kind == TasteAffinityKind.Person && a.EntityId.HasValue && a.Weight > 0)
                .OrderByDescending(a => a.Weight)
                .Take(MaxPersons))
            .ToDictionary(x => x.Id, x => x.Weight);
        if (weightByPersonId.Count == 0)
            return;

        var personIds = weightByPersonId.Keys.ToList();
        var roles = await context.PersonRoles
            .AsNoTracking()
            .Where(r => personIds.Contains(r.PersonId))
            .Where(r => r.Media is Movie || r.Media is Serie)
            .Select(r => new { r.MediaId, r.PersonId })
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var role in roles)
            scores[role.MediaId] = scores.GetValueOrDefault(role.MediaId) + (weightByPersonId[role.PersonId] * PersonFactor);
    }

    private async Task AddArtistScoresAsync(TasteProfile profile, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        var weightByArtistId = Normalize(profile.Affinities
                .Where(a => a.Kind == TasteAffinityKind.Artist && a.EntityId.HasValue && a.Weight > 0)
                .OrderByDescending(a => a.Weight)
                .Take(MaxArtists))
            .ToDictionary(x => x.Id, x => x.Weight);
        if (weightByArtistId.Count == 0)
            return;

        var artistIds = weightByArtistId.Keys.ToList();
        var albums = await context.Medias
            .AsNoTracking()
            .OfType<MusicAlbum>()
            .Where(a => a.ArtistId != null && artistIds.Contains(a.ArtistId.Value))
            .Select(a => new { a.Id, ArtistId = a.ArtistId!.Value })
            .ToListAsync(cancellationToken);

        foreach (var album in albums)
            scores[album.Id] = scores.GetValueOrDefault(album.Id) + (weightByArtistId[album.ArtistId] * ArtistFactor);
    }

    private Task<int> CountCatalogAsync(CancellationToken cancellationToken) =>
        context.Medias
            .AsNoTracking()
            .CountAsync(m => m is Movie || m is Serie || m is MusicAlbum, cancellationToken);

    /// <summary>Scales the weights so the strongest of the group is 1 (or -1 for a disliked group).</summary>
    private static List<(Guid Id, double Weight)> Normalize(IEnumerable<TasteAffinity> affinities)
    {
        var list = affinities.ToList();
        if (list.Count == 0)
            return [];

        var max = list.Max(a => Math.Abs(a.Weight));
        return list.Select(a => (a.EntityId!.Value, a.Weight / max)).ToList();
    }

    private static double Rarity(int total, int usage) =>
        usage <= 0 ? 0 : Math.Log(1 + ((double)Math.Max(total, usage) / usage));
}
