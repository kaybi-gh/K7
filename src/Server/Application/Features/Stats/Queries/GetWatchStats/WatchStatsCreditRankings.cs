using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Stats.Queries.GetWatchStats;

/// <summary>
/// Who and what stands behind the movies and series played over a period: directors and
/// creators, actors, studios, networks and decades.
/// </summary>
internal sealed record WatchStatsCreditRankings(
    IReadOnlyList<TitleCountStatDto> Directors,
    IReadOnlyList<TitleCountStatDto> Actors,
    IReadOnlyList<TitleCountStatDto> Studios,
    IReadOnlyList<TitleCountStatDto> Networks,
    IReadOnlyList<TitleCountStatDto> Decades)
{
    public static WatchStatsCreditRankings Empty { get; } = new([], [], [], [], []);
}

internal static class WatchStatsCreditRankingsBuilder
{
    private const int MaxRows = 10;

    // Same cast depth as the taste profile: further down, the same faces come back by chance.
    private const int MaxActorOrder = 7;

    private static readonly HashSet<string> _directorJobs = new(StringComparer.OrdinalIgnoreCase) { "Director", "Creator" };

    /// <param name="titleSeconds">
    /// Seconds played per title, a title being a movie or a serie: episodes count for their
    /// serie, so that one binged serie stays one title.
    /// </param>
    public static async Task<WatchStatsCreditRankings> BuildAsync(
        IApplicationDbContext context,
        IReadOnlyDictionary<Guid, double> titleSeconds,
        CancellationToken cancellationToken)
    {
        if (titleSeconds.Count == 0)
            return WatchStatsCreditRankings.Empty;

        var titleIds = titleSeconds.Keys.ToList();

        var roles = await context.PersonRoles
            .AsNoTracking()
            .Where(r => titleIds.Contains(r.MediaId))
            .Where(r => r.Type == PersonRoleType.CrewMember
                || (r.Type == PersonRoleType.Actor && r.Order != null && r.Order <= MaxActorOrder))
            .Select(r => new
            {
                r.MediaId,
                r.PersonId,
                r.Type,
                r.Person.Name,
                PortraitId = r.Person.PortraitPicture != null ? r.Person.PortraitPicture.Id : (Guid?)null,
                Job = ((CrewMember)r).Job
            })
            .ToListAsync(cancellationToken);

        var directors = roles
            .Where(r => r.Type == PersonRoleType.CrewMember && r.Job is not null && _directorJobs.Contains(r.Job))
            .Select(r => new Credit(r.PersonId, r.PersonId.ToString(), r.Name, r.MediaId, r.PortraitId));
        var actors = roles
            .Where(r => r.Type == PersonRoleType.Actor)
            .Select(r => new Credit(r.PersonId, r.PersonId.ToString(), r.Name, r.MediaId, r.PortraitId));

        var tags = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => titleIds.Contains(mt.MediaId)
                && (mt.MetadataTag.Kind == MetadataTagKind.Studio || mt.MetadataTag.Kind == MetadataTagKind.Network))
            .Select(mt => new { mt.MediaId, mt.MetadataTagId, mt.MetadataTag.Kind, mt.MetadataTag.DisplayName })
            .ToListAsync(cancellationToken);

        var studios = tags
            .Where(t => t.Kind == MetadataTagKind.Studio)
            .Select(t => new Credit(t.MetadataTagId, t.MetadataTagId.ToString(), t.DisplayName, t.MediaId));
        var networks = tags
            .Where(t => t.Kind == MetadataTagKind.Network)
            .Select(t => new Credit(t.MetadataTagId, t.MetadataTagId.ToString(), t.DisplayName, t.MediaId));

        var releaseDates = await context.Medias
            .AsNoTracking()
            .Where(m => titleIds.Contains(m.Id) && m.ReleaseDate != null)
            .Select(m => new { m.Id, m.ReleaseDate })
            .ToListAsync(cancellationToken);

        var decades = releaseDates.Select(m =>
        {
            var decade = (m.ReleaseDate!.Value.Year / 10 * 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new Credit(null, decade, decade, m.Id);
        });

        return new WatchStatsCreditRankings(
            Rank(directors, titleSeconds),
            Rank(actors, titleSeconds),
            Rank(studios, titleSeconds),
            Rank(networks, titleSeconds),
            Rank(decades, titleSeconds));
    }

    /// <summary>
    /// Ranks on the number of titles, then on the time spent on them: three movies of one
    /// director say more than forty episodes of one serie.
    /// </summary>
    private static List<TitleCountStatDto> Rank(IEnumerable<Credit> credits, IReadOnlyDictionary<Guid, double> titleSeconds) =>
        credits
            .GroupBy(c => c.Key)
            .Select(g =>
            {
                var titles = g.Select(c => c.TitleId).Distinct().ToList();
                var first = g.First();
                return new
                {
                    first.Id,
                    first.Name,
                    first.PictureId,
                    TitleCount = titles.Count,
                    Seconds = titles.Sum(id => titleSeconds[id])
                };
            })
            .OrderByDescending(x => x.TitleCount)
            .ThenByDescending(x => x.Seconds)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxRows)
            .Select(x => new TitleCountStatDto
            {
                Id = x.Id,
                Name = x.Name,
                ImageUrl = MediaCoverPictureResolver.ToSmallPictureUrl(x.PictureId),
                TitleCount = x.TitleCount,
                WatchTimeHours = Math.Round(x.Seconds / 3600.0, 1)
            })
            .ToList();

    private sealed record Credit(Guid? Id, string Key, string Name, Guid TitleId, Guid? PictureId = null);
}
