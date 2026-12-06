using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>The other titles of the catalog a person directed or created.</summary>
public sealed record SamePersonTitles(Guid PersonId, string PersonName, IReadOnlyList<Guid> MediaIds);

/// <summary>
/// Finds the titles of the catalog to show on the page of a movie or a serie. Unlike the home
/// rows, it starts from one title, not from a user, and keeps what the user already played.
/// </summary>
public sealed class MediaSimilarityService(
    IApplicationDbContext context,
    IRecommendationEngine engine,
    ProviderRecommendationSource providerSource,
    ServerActivityPrivacy privacy)
{
    private const int MaxCandidates = 300;
    private const double RankSmoothing = 20;

    // The lists of the metadata provider are curated: they lead. The two others fill the row
    // when the catalog holds few of the listed titles.
    private const double ProviderWeight = 2;
    private const double ContentWeight = 1;
    private const double CoWatchWeight = 1;

    private const double PersonFactor = 1.5;
    private const double LeadCrewWeight = 1;
    private const double WriterWeight = 0.5;
    private const double LeadRoleWeight = 0.6;
    private const double SupportingRoleWeight = 0.3;
    private const int LeadRoleMaxOrder = 2;
    private const int SupportingRoleMaxOrder = 7;
    private const double SameDecadeBonus = 0.3;

    /// <summary>A row with a single title says little: it is not shown.</summary>
    private const int MinSamePersonTitles = 2;

    private static readonly HashSet<string> _leadCrewJobs = new(StringComparer.OrdinalIgnoreCase) { "Director", "Creator" };
    private static readonly HashSet<string> _writerCrewJobs = new(StringComparer.OrdinalIgnoreCase) { "Writer", "Screenplay" };

    /// <summary>
    /// Returns the movies and series closest to the given one, closest first: the lists of the
    /// metadata provider, what the users who finished it also finished, and the titles that
    /// share its genres, studios, people and decade.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> GetSimilarMediaIdsAsync(
        Guid mediaId,
        Guid userId,
        Guid? sharedProfileId,
        int count,
        CancellationToken cancellationToken = default)
    {
        var isMovieOrSerie = await context.Medias
            .AsNoTracking()
            .AnyAsync(m => m.Id == mediaId && (m is Movie || m is Serie), cancellationToken);
        if (!isMovieOrSerie)
            return [];

        var provider = await providerSource.GetCandidatesForSeedsAsync([new RecommendationSeed(mediaId, 1)], cancellationToken);
        var coWatched = await GetCoWatchedAsync(mediaId, cancellationToken);
        var content = await GetContentNeighboursAsync(mediaId, cancellationToken);

        var scores = new Dictionary<Guid, double>();
        AddRanks(scores, provider.Select(c => c.MediaId), ProviderWeight);
        AddRanks(scores, coWatched, CoWatchWeight);
        AddRanks(scores, content, ContentWeight);
        scores.Remove(mediaId);

        var ordered = scores
            .OrderByDescending(s => s.Value)
            .ThenBy(s => s.Key)
            .Select(s => s.Key)
            .ToList();

        return await engine.FilterAsync(ordered, Query(userId, sharedProfileId, count), cancellationToken);
    }

    /// <summary>
    /// Returns the other titles of the director of a movie, or of the creator of a serie, most
    /// recent first. Null when the title has none, or when the catalog holds too few of them.
    /// </summary>
    public async Task<SamePersonTitles?> GetSamePersonTitlesAsync(
        Guid mediaId,
        Guid userId,
        Guid? sharedProfileId,
        int count,
        CancellationToken cancellationToken = default)
    {
        var crew = await context.PersonRoles
            .AsNoTracking()
            .OfType<CrewMember>()
            .Where(r => r.MediaId == mediaId && (r.Media is Movie || r.Media is Serie))
            .Select(r => new { r.PersonId, r.Person.Name, r.Job, r.Order })
            .ToListAsync(cancellationToken);

        var lead = crew
            .Where(r => r.Job is not null && _leadCrewJobs.Contains(r.Job))
            .OrderBy(r => r.Order ?? int.MaxValue)
            .ThenBy(r => r.Name)
            .FirstOrDefault();
        if (lead is null)
            return null;

        var titles = await context.PersonRoles
            .AsNoTracking()
            .OfType<CrewMember>()
            .Where(r => r.PersonId == lead.PersonId && r.MediaId != mediaId)
            .Where(r => r.Media is Movie || r.Media is Serie)
            .Select(r => new { r.MediaId, r.Job, r.Media.ReleaseDate })
            .ToListAsync(cancellationToken);

        var ordered = titles
            .Where(t => t.Job is not null && _leadCrewJobs.Contains(t.Job))
            .GroupBy(t => t.MediaId)
            .Select(g => g.First())
            .OrderByDescending(t => t.ReleaseDate ?? DateOnly.MinValue)
            .ThenBy(t => t.MediaId)
            .Select(t => t.MediaId)
            .ToList();

        // The row needs enough titles to exist, however few of them the caller asks for.
        var visible = await engine.FilterAsync(
            ordered, Query(userId, sharedProfileId, Math.Max(count, MinSamePersonTitles)), cancellationToken);
        return visible.Count < MinSamePersonTitles
            ? null
            : new SamePersonTitles(lead.PersonId, lead.Name, [.. visible.Take(count)]);
    }

    private static RecommendationQuery Query(Guid userId, Guid? sharedProfileId, int count) =>
        new(userId, sharedProfileId, null, [MediaType.Movie, MediaType.Serie], 1, count) { IncludePlayed = true };

    private static void AddRanks(Dictionary<Guid, double> scores, IEnumerable<Guid> rankedMediaIds, double weight)
    {
        var rank = 0;
        foreach (var mediaId in rankedMediaIds)
        {
            rank++;
            scores[mediaId] = scores.GetValueOrDefault(mediaId) + (weight / (RankSmoothing + rank));
        }
    }

    /// <summary>
    /// What the users who finished this title also finished. As for the home rows, a title is
    /// only named once two users support it, and opted-out users are ignored.
    /// </summary>
    private async Task<List<Guid>> GetCoWatchedAsync(Guid mediaId, CancellationToken cancellationToken)
    {
        var optedOut = await privacy.GetOptedOutUserIdsAsync(cancellationToken);
        var viewerIds = (await context.UserMediaStates
                .AsNoTracking()
                .Where(s => s.IsCompleted)
                .Where(s => s.MediaId == mediaId
                    || (s.Media is SerieEpisode && ((SerieEpisode)s.Media).SerieId == mediaId))
                .Select(s => s.UserId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .Where(id => !optedOut.Contains(id))
            .ToList();

        if (viewerIds.Count < ServerActivityPrivacy.MinSupportingUsers)
            return [];

        var finished = await context.UserMediaStates
            .AsNoTracking()
            .Where(s => viewerIds.Contains(s.UserId) && s.IsCompleted)
            .Where(s => s.Media is Movie || s.Media is SerieEpisode)
            .Select(s => new { s.UserId, MediaId = (Guid?)((SerieEpisode)s.Media).SerieId ?? s.MediaId })
            .Distinct()
            .ToListAsync(cancellationToken);

        return finished
            .Where(f => f.MediaId != mediaId)
            .GroupBy(f => f.MediaId)
            .Where(g => g.Count() >= ServerActivityPrivacy.MinSupportingUsers)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Take(MaxCandidates)
            .Select(g => g.Key)
            .ToList();
    }

    /// <summary>The movies and series that share genres, studios, people or the decade of the title.</summary>
    private async Task<List<Guid>> GetContentNeighboursAsync(Guid mediaId, CancellationToken cancellationToken)
    {
        var scores = new Dictionary<Guid, double>();
        await AddTagScoresAsync(mediaId, scores, cancellationToken);
        await AddPersonScoresAsync(mediaId, scores, cancellationToken);
        await AddDecadeBonusAsync(mediaId, scores, cancellationToken);
        scores.Remove(mediaId);

        return scores
            .Where(s => s.Value > 0)
            .OrderByDescending(s => s.Value)
            .ThenBy(s => s.Key)
            .Take(MaxCandidates)
            .Select(s => s.Key)
            .ToList();
    }

    private async Task AddTagScoresAsync(Guid mediaId, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        var tagIds = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => mt.MediaId == mediaId && mt.MetadataTag.Kind != MetadataTagKind.ContentRating)
            .Select(mt => mt.MetadataTagId)
            .ToListAsync(cancellationToken);
        if (tagIds.Count == 0)
            return;

        var assignments = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => tagIds.Contains(mt.MetadataTagId))
            .Where(mt => mt.Media is Movie || mt.Media is Serie)
            .Select(mt => new { mt.MediaId, mt.MetadataTagId })
            .ToListAsync(cancellationToken);

        // A genre carried by most of the catalog says little: sharing it counts less.
        var total = await context.Medias.AsNoTracking().CountAsync(m => m is Movie || m is Serie, cancellationToken);
        var rarityByTagId = assignments
            .GroupBy(a => a.MetadataTagId)
            .ToDictionary(g => g.Key, g => Math.Log(1 + ((double)Math.Max(total, g.Count()) / g.Count())));

        foreach (var assignment in assignments)
            scores[assignment.MediaId] = scores.GetValueOrDefault(assignment.MediaId) + rarityByTagId[assignment.MetadataTagId];
    }

    private async Task AddPersonScoresAsync(Guid mediaId, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        var ownRoles = await context.PersonRoles
            .AsNoTracking()
            .Where(r => r.MediaId == mediaId)
            .Where(r => r.Type == PersonRoleType.CrewMember
                || (r.Type == PersonRoleType.Actor && r.Order != null && r.Order <= SupportingRoleMaxOrder))
            .Select(r => new { r.PersonId, r.Type, r.Order, Job = ((CrewMember)r).Job })
            .ToListAsync(cancellationToken);

        // A person with several roles on the title counts once, for the strongest role.
        var weightByPersonId = ownRoles
            .Select(r => new { r.PersonId, Weight = RoleWeight(r.Type, r.Order, r.Job) })
            .Where(r => r.Weight > 0)
            .GroupBy(r => r.PersonId)
            .ToDictionary(g => g.Key, g => g.Max(r => r.Weight));
        if (weightByPersonId.Count == 0)
            return;

        var personIds = weightByPersonId.Keys.ToList();
        var shared = await context.PersonRoles
            .AsNoTracking()
            .Where(r => personIds.Contains(r.PersonId))
            .Where(r => r.Media is Movie || r.Media is Serie)
            .Select(r => new { r.MediaId, r.PersonId })
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var role in shared)
            scores[role.MediaId] = scores.GetValueOrDefault(role.MediaId) + (weightByPersonId[role.PersonId] * PersonFactor);
    }

    /// <summary>The decade alone links nothing: it only lifts titles that already share something.</summary>
    private async Task AddDecadeBonusAsync(Guid mediaId, Dictionary<Guid, double> scores, CancellationToken cancellationToken)
    {
        if (scores.Count == 0)
            return;

        var releaseDate = await context.Medias
            .AsNoTracking()
            .Where(m => m.Id == mediaId)
            .Select(m => m.ReleaseDate)
            .FirstOrDefaultAsync(cancellationToken);
        if (releaseDate is not { } date)
            return;

        var decadeStart = new DateOnly(date.Year / 10 * 10, 1, 1);
        var decadeEnd = decadeStart.AddYears(10);
        var sameDecade = await context.Medias
            .AsNoTracking()
            .Where(m => m is Movie || m is Serie)
            .Where(m => m.ReleaseDate >= decadeStart && m.ReleaseDate < decadeEnd)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

        foreach (var id in sameDecade)
        {
            if (scores.TryGetValue(id, out var score))
                scores[id] = score + SameDecadeBonus;
        }
    }

    private static double RoleWeight(PersonRoleType type, int? order, string? job)
    {
        if (type == PersonRoleType.Actor)
        {
            return order switch
            {
                <= LeadRoleMaxOrder => LeadRoleWeight,
                <= SupportingRoleMaxOrder => SupportingRoleWeight,
                _ => 0
            };
        }

        if (job is null)
            return 0;

        return _leadCrewJobs.Contains(job) ? LeadCrewWeight : _writerCrewJobs.Contains(job) ? WriterWeight : 0;
    }
}
