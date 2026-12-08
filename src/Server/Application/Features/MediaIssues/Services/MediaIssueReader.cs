using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Services;

/// <summary>
/// Turns problem reports into what the lists show: the names of the reporter and of the
/// administrator who closed them, and what the address of the media needs beside its id (the
/// series of a season or of an episode, the album of a track), read again from the catalog.
/// </summary>
public sealed class MediaIssueReader(IApplicationDbContext context)
{
    /// <summary>How many problems a list holds, latest first.</summary>
    public const int MaxIssues = 500;

    /// <summary>The problems of one account, or of everybody when <paramref name="userId"/> is null, latest first.</summary>
    public async Task<List<MediaIssueDto>> ListAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        var query = context.MediaIssues.AsNoTracking();
        if (userId is { } id)
            query = query.Where(i => i.UserId == id);

        var issues = await query
            .OrderByDescending(i => i.ReportedAt)
            .Take(MaxIssues)
            .ToListAsync(cancellationToken);

        return await ToDtosAsync(issues, cancellationToken);
    }

    public async Task<MediaIssueDto> ToDtoAsync(MediaIssue issue, CancellationToken cancellationToken = default) =>
        (await ToDtosAsync([issue], cancellationToken))[0];

    public async Task<List<MediaIssueDto>> ToDtosAsync(IReadOnlyList<MediaIssue> issues, CancellationToken cancellationToken = default)
    {
        if (issues.Count == 0)
            return [];

        var userIds = issues.Select(i => i.UserId)
            .Concat(issues.Where(i => i.ResolvedByUserId is not null).Select(i => i.ResolvedByUserId!.Value))
            .Distinct()
            .ToList();
        var names = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName })
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var mediaIds = issues.Where(i => i.MediaId is not null).Select(i => i.MediaId!.Value).Distinct().ToList();
        var places = await ReadPlacesAsync(issues, mediaIds, cancellationToken);

        return
        [
            .. issues.Select(issue =>
            {
                var place = issue.MediaId is { } mediaId ? places.GetValueOrDefault(mediaId) : null;
                return new MediaIssueDto
                {
                    Id = issue.Id,
                    MediaId = issue.MediaId,
                    MediaType = issue.MediaType,
                    Title = issue.Title,
                    Subtitle = issue.Subtitle,
                    ParentMediaId = place?.ParentId,
                    SeasonNumber = place?.SeasonNumber,
                    EpisodeNumber = place?.EpisodeNumber,
                    Category = issue.Category,
                    Problem = issue.Problem,
                    TrackIndex = issue.TrackIndex,
                    TrackLabel = issue.TrackLabel,
                    Comment = issue.Comment,
                    ClientReportId = issue.ClientReportId,
                    Status = issue.Status,
                    ReportedByUserId = issue.UserId,
                    ReportedByName = names.GetValueOrDefault(issue.UserId),
                    Created = issue.ReportedAt,
                    ResolutionNote = issue.ResolutionNote,
                    ResolvedByName = issue.ResolvedByUserId is { } by ? names.GetValueOrDefault(by) : null,
                    ResolvedAt = issue.ResolvedAt
                };
            })
        ];
    }

    private async Task<Dictionary<Guid, Place>> ReadPlacesAsync(
        IReadOnlyList<MediaIssue> issues, List<Guid> mediaIds, CancellationToken cancellationToken)
    {
        var places = new Dictionary<Guid, Place>();
        if (mediaIds.Count == 0)
            return places;

        if (issues.Any(i => i.MediaType == MediaType.SerieEpisode))
        {
            var episodes = await context.Medias.OfType<SerieEpisode>()
                .AsNoTracking()
                .Where(e => mediaIds.Contains(e.Id))
                .Select(e => new { e.Id, e.SerieId, e.Season.SeasonNumber, e.EpisodeNumber })
                .ToListAsync(cancellationToken);
            foreach (var episode in episodes)
                places[episode.Id] = new Place(episode.SerieId, episode.SeasonNumber, episode.EpisodeNumber);
        }

        if (issues.Any(i => i.MediaType == MediaType.SerieSeason))
        {
            var seasons = await context.Medias.OfType<SerieSeason>()
                .AsNoTracking()
                .Where(s => mediaIds.Contains(s.Id))
                .Select(s => new { s.Id, s.SerieId, s.SeasonNumber })
                .ToListAsync(cancellationToken);
            foreach (var season in seasons)
                places[season.Id] = new Place(season.SerieId, season.SeasonNumber, null);
        }

        if (issues.Any(i => i.MediaType == MediaType.MusicTrack))
        {
            var tracks = await context.Medias.OfType<MusicTrack>()
                .AsNoTracking()
                .Where(t => mediaIds.Contains(t.Id))
                .Select(t => new { t.Id, t.AlbumId })
                .ToListAsync(cancellationToken);
            foreach (var track in tracks)
                places[track.Id] = new Place(track.AlbumId, null, null);
        }

        return places;
    }

    private sealed record Place(Guid ParentId, int? SeasonNumber, int? EpisodeNumber);
}
