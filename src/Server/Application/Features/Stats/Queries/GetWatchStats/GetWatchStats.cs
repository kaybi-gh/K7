using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Stats.Queries.GetWatchStats;

[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetWatchStatsQuery(MediaType? MediaType = null, string Period = "month", Guid? UserId = null, bool GlobalStats = false, DateTime? From = null, DateTime? To = null, string? TimeZoneId = null) : IRequest<WatchStatsDto>;

public class GetWatchStatsQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetWatchStatsQuery, WatchStatsDto>
{
    public async Task<WatchStatsDto> Handle(GetWatchStatsQuery request, CancellationToken cancellationToken)
    {
        var sharedProfileId = request.GlobalStats
            ? null
            : await currentUser.GetSharedProfileIdAsync(cancellationToken);
        var targetUserId = request.UserId ?? (request.GlobalStats ? null : currentUser.Id);
        if (targetUserId is null && sharedProfileId is null && !request.GlobalStats)
            return new WatchStatsDto();

        // Days and hours are those of the reader, not those of the server.
        var timeZone = RetrospectivePeriod.ResolveTimeZone(request.TimeZoneId);
        var now = DateTime.UtcNow;
        var since = request.Period == "custom" ? ToUtc(request.From, request.TimeZoneId, timeZone) : GetPeriodStart(request.Period, now);
        var until = request.Period == "custom" ? ToUtc(request.To, request.TimeZoneId, timeZone) : null;
        var mediaTypes = GetMediaTypes(request.MediaType);

        var sessionsQuery = context.MediaPlaybackSessions.AsQueryable();

        if (request.GlobalStats)
        {
            if (targetUserId is not null)
                sessionsQuery = sessionsQuery.Where(s => s.UserId == targetUserId.Value);
        }
        else if (sharedProfileId is { } profileId)
        {
            sessionsQuery = sessionsQuery.Where(s => s.SharedProfileId == profileId);
        }
        else if (targetUserId is not null)
        {
            // Personal stats include sessions the user drove and sessions where they were a co-viewer
            // (shared-profile members and SyncPlay partners).
            var coViewerReferenceIds = context.MediaPlaybackSessionCoViewers
                .Where(c => c.UserId == targetUserId.Value)
                .Select(c => c.ReferenceId);

            sessionsQuery = sessionsQuery.Where(s =>
                s.UserId == targetUserId.Value
                || coViewerReferenceIds.Contains(s.ReferenceId));
        }

        // Count only sessions that met the playback completion threshold (CompletedAt).
        // Accidental opens must not inflate plays, watch time, or top lists.
        var completedSessions = sessionsQuery
            .Where(s => s.CompletedAt != null)
            .Join(
                context.Medias.Where(m => mediaTypes.Contains(m.Type)),
                s => s.MediaId,
                m => m.Id,
                (s, _) => s);
        var sessionsWithMedia = completedSessions;

        if (since.HasValue)
            sessionsWithMedia = sessionsWithMedia.Where(s => s.StartedAt >= since.Value);

        if (until.HasValue)
            sessionsWithMedia = sessionsWithMedia.Where(s => s.StartedAt <= until.Value);

        // Skip ranking is music-only (short listens). Video "incomplete" watches are not skips.
        var topSkippedItems = mediaTypes.Contains(MediaType.MusicTrack)
            ? await BuildTopSkippedItemsAsync(
                sessionsQuery,
                [MediaType.MusicTrack],
                since,
                until,
                cancellationToken)
            : [];

        var sessions = await sessionsWithMedia
            .Select(s => new SessionRow(
                s.UserId,
                s.MediaId,
                s.ReferenceId,
                s.StartedAt,
                s.WatchedDurationSeconds,
                s.DurationSeconds,
                s.DeviceId,
                s.Device != null ? s.Device.DeviceName : null))
            .ToListAsync(cancellationToken);
        sessions = sessions.ConvertAll(s => s with { StartedAt = ToLocal(s.StartedAt, timeZone) });

        if (sessions.Count == 0)
        {
            if (topSkippedItems.Count > 0)
            {
                var skipImages = await MediaCoverPictureResolver.GetCoverImageUrlsByMediaIdAsync(
                    context,
                    topSkippedItems.Select(i => i.Id).ToList(),
                    cancellationToken);
                topSkippedItems = topSkippedItems
                    .Select(i => i with { ImageUrl = skipImages.GetValueOrDefault(i.Id) })
                    .ToList();
                topSkippedItems = await AttachTopItemNavigationAsync(topSkippedItems, cancellationToken);
            }

            return new WatchStatsDto
            {
                Period = request.Period,
                TopSkippedItems = topSkippedItems,
                PlaysByDayOfWeek = BuildEmptyDayOfWeek(),
                PlaysByHourOfDay = BuildEmptyHourOfDay()
            };
        }

        var totalPlays = sessions.Select(s => s.ReferenceId).Distinct().Count();
        var uniqueItems = sessions.Select(s => s.MediaId).Distinct().Count();
        var totalSeconds = sessions.Sum(s => s.Seconds);
        var previousSeconds = since is { } start
            ? await SumPreviousSecondsAsync(completedSessions, start, until ?? now, cancellationToken)
            : 0;

        var mediaIds = sessions.Select(s => s.MediaId).Distinct().ToList();
        var mediaLookup = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new MediaInfo(m.Id, m.Title, m.Type))
            .ToDictionaryAsync(m => m.Id, cancellationToken);

        var topItems = sessions
            .GroupBy(s => s.MediaId)
            .Select(g =>
            {
                var media = mediaLookup[g.Key];
                return new TopItemDto
                {
                    Id = g.Key,
                    Name = media.Title ?? "Unknown",
                    MediaType = media.Type.ToString(),
                    PlayCount = g.Select(x => x.ReferenceId).Distinct().Count()
                };
            })
            .OrderByDescending(x => x.PlayCount)
            .Take(10)
            .ToList();

        // Genres, people, studios and networks are set on the serie, not on its episodes.
        var episodeIds = mediaLookup.Values
            .Where(m => m.Type == MediaType.SerieEpisode)
            .Select(m => m.Id)
            .ToList();
        var episodeRelations = episodeIds.Count == 0
            ? []
            : await context.Medias
                .AsNoTracking()
                .OfType<SerieEpisode>()
                .Where(e => episodeIds.Contains(e.Id))
                .Select(e => new EpisodeRelation(e.Id, e.SerieId, e.Serie!.Title))
                .ToDictionaryAsync(e => e.EpisodeId, cancellationToken);

        var topGenres = await BuildTopGenresAsync(sessions, episodeRelations, cancellationToken);

        var titleSeconds = sessions
            .Where(s => mediaLookup[s.MediaId].Type is MediaType.Movie or MediaType.SerieEpisode)
            .Where(s => mediaLookup[s.MediaId].Type == MediaType.Movie || episodeRelations.ContainsKey(s.MediaId))
            .GroupBy(s => episodeRelations.TryGetValue(s.MediaId, out var relation) ? relation.SerieId : s.MediaId)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Seconds));
        var credits = await WatchStatsCreditRankingsBuilder.BuildAsync(context, titleSeconds, cancellationToken);

        var playsByMediaType = sessions
            .GroupBy(s => mediaLookup[s.MediaId].Type)
            .Select(g => new MediaTypeStatDto
            {
                MediaType = g.Key.ToString(),
                PlayCount = g.Select(s => s.ReferenceId).Distinct().Count()
            })
            .OrderByDescending(x => x.PlayCount)
            .ToList();

        var uniqueArtists = 0;
        var topArtists = new List<TopItemDto>();
        var topAlbums = new List<TopItemDto>();
        var topShows = new List<TopItemDto>();

        if (request.MediaType is null or MediaType.MusicTrack)
        {
            var trackIds = mediaLookup.Values
                .Where(m => m.Type == MediaType.MusicTrack)
                .Select(m => m.Id)
                .ToList();

            if (trackIds.Count > 0)
            {
                var trackRelations = await context.Medias
                    .AsNoTracking()
                    .OfType<MusicTrack>()
                    .Where(t => trackIds.Contains(t.Id))
                    .Select(t => new TrackRelation(
                        t.Id,
                        t.ArtistId ?? t.Album!.ArtistId,
                        t.Artist != null ? t.Artist.Title : t.Album!.Artist!.Title,
                        t.AlbumId,
                        t.Album!.Title))
                    .ToDictionaryAsync(t => t.TrackId, cancellationToken);

                uniqueArtists = trackRelations.Values
                    .Where(t => t.ArtistId.HasValue)
                    .Select(t => t.ArtistId)
                    .Distinct()
                    .Count();

                topArtists = sessions
                    .Where(s => trackRelations.ContainsKey(s.MediaId))
                    .Select(s => new { s.ReferenceId, Relation = trackRelations[s.MediaId] })
                    .Where(x => x.Relation.ArtistId.HasValue)
                    .GroupBy(x => new { ArtistId = x.Relation.ArtistId!.Value, x.Relation.ArtistTitle })
                    .Select(g => new TopItemDto
                    {
                        Id = g.Key.ArtistId,
                        Name = g.Key.ArtistTitle ?? "Unknown artist",
                        MediaType = nameof(MediaType.MusicArtist),
                        PlayCount = g.Select(x => x.ReferenceId).Distinct().Count()
                    })
                    .OrderByDescending(x => x.PlayCount)
                    .Take(10)
                    .ToList();

                topAlbums = sessions
                    .Where(s => trackRelations.ContainsKey(s.MediaId))
                    .Select(s => new { s.ReferenceId, Relation = trackRelations[s.MediaId] })
                    .Where(x => x.Relation.AlbumId.HasValue)
                    .GroupBy(x => new { AlbumId = x.Relation.AlbumId!.Value, x.Relation.AlbumTitle })
                    .Select(g => new TopItemDto
                    {
                        Id = g.Key.AlbumId,
                        Name = g.Key.AlbumTitle ?? "Unknown album",
                        MediaType = nameof(MediaType.MusicAlbum),
                        PlayCount = g.Select(x => x.ReferenceId).Distinct().Count()
                    })
                    .OrderByDescending(x => x.PlayCount)
                    .Take(10)
                    .ToList();
            }
        }

        if (request.MediaType is null or MediaType.SerieEpisode)
        {
            if (episodeRelations.Count > 0)
            {
                topShows = sessions
                    .Where(s => episodeRelations.ContainsKey(s.MediaId))
                    .Select(s => new { s.ReferenceId, Relation = episodeRelations[s.MediaId] })
                    .GroupBy(x => new { x.Relation.SerieId, x.Relation.SerieTitle })
                    .Select(g => new TopItemDto
                    {
                        Id = g.Key.SerieId,
                        Name = g.Key.SerieTitle ?? "Unknown show",
                        MediaType = nameof(MediaType.Serie),
                        PlayCount = g.Select(x => x.ReferenceId).Distinct().Count()
                    })
                    .OrderByDescending(x => x.PlayCount)
                    .Take(10)
                    .ToList();
            }
        }

        var timeSeries = BuildTimeSeries(sessions);
        var byDayOfWeek = BuildByDayOfWeek(sessions);
        var byHourOfDay = BuildByHourOfDay(sessions);

        var topDevices = sessions
            .Where(s => s.DeviceId.HasValue)
            .GroupBy(s => new { s.DeviceId, s.DeviceName })
            .Select(g => new TopItemDto
            {
                Id = g.Key.DeviceId!.Value,
                Name = g.Key.DeviceName ?? "Unknown device",
                PlayCount = g.Select(s => s.ReferenceId).Distinct().Count()
            })
            .OrderByDescending(x => x.PlayCount)
            .Take(10)
            .ToList();

        var imageUrls = await MediaCoverPictureResolver.GetCoverImageUrlsByMediaIdAsync(
            context,
            topItems.Select(i => i.Id)
                .Concat(topSkippedItems.Select(i => i.Id))
                .Concat(topArtists.Select(i => i.Id))
                .Concat(topAlbums.Select(i => i.Id))
                .Concat(topShows.Select(i => i.Id))
                .Distinct()
                .ToList(),
            cancellationToken);

        topItems = topItems.Select(i => i with { ImageUrl = imageUrls.GetValueOrDefault(i.Id) }).ToList();
        topSkippedItems = topSkippedItems.Select(i => i with { ImageUrl = imageUrls.GetValueOrDefault(i.Id) }).ToList();
        topArtists = topArtists.Select(i => i with { ImageUrl = imageUrls.GetValueOrDefault(i.Id) }).ToList();
        topAlbums = topAlbums.Select(i => i with { ImageUrl = imageUrls.GetValueOrDefault(i.Id) }).ToList();
        topShows = topShows.Select(i => i with { ImageUrl = imageUrls.GetValueOrDefault(i.Id) }).ToList();

        topItems = await AttachTopItemNavigationAsync(topItems, cancellationToken);
        topSkippedItems = await AttachTopItemNavigationAsync(topSkippedItems, cancellationToken);
        topAlbums = await AttachRowDetailsAsync(topAlbums, cancellationToken);
        topShows = await AttachRowDetailsAsync(topShows, cancellationToken);

        // Where someone stands in a serie has no meaning for a whole server or a shared profile.
        if (targetUserId is { } viewerId && sharedProfileId is null)
            topShows = await AttachShowProgressAsync(topShows, viewerId, cancellationToken);

        var topUsers = request.GlobalStats && targetUserId is null
            ? await BuildTopUsersAsync(sessions, cancellationToken)
            : [];

        var playbackDetails = request.MediaType == MediaType.MusicTrack
            ? null
            : await BuildPlaybackDetailsStatsAsync(sessionsWithMedia, cancellationToken);

        return new WatchStatsDto
        {
            Period = request.Period,
            TotalWatchTimeHours = Math.Round(totalSeconds / 3600.0, 1),
            TotalWatchTimeMinutes = ToMinutes(totalSeconds),
            PreviousWatchTimeMinutes = previousSeconds > 0 ? ToMinutes(previousSeconds) : null,
            TotalPlays = totalPlays,
            UniqueItemsPlayed = uniqueItems,
            UniqueArtistsPlayed = uniqueArtists,
            UniqueShowsPlayed = episodeRelations.Values.Select(e => e.SerieId).Distinct().Count(),
            PlaysByMediaType = playsByMediaType,
            TopUsers = topUsers,
            TopItems = topItems,
            TopSkippedItems = topSkippedItems,
            TopArtists = topArtists,
            TopAlbums = topAlbums,
            TopShows = topShows,
            TopGenres = topGenres,
            TopDirectors = credits.Directors,
            TopActors = credits.Actors,
            TopStudios = credits.Studios,
            TopNetworks = credits.Networks,
            TopDecades = credits.Decades,
            TopDevices = topDevices,
            PlaysOverTime = timeSeries,
            PlaysByDayOfWeek = byDayOfWeek,
            PlaysByHourOfDay = byHourOfDay,
            PlaybackDetails = playbackDetails
        };
    }

    private async Task<List<TopItemDto>> BuildTopSkippedItemsAsync(
        IQueryable<MediaPlaybackSession> sessionsQuery,
        MediaType[] mediaTypes,
        DateTime? since,
        DateTime? until,
        CancellationToken cancellationToken)
    {
        var skipSessions = sessionsQuery
            .Where(s => s.CompletedAt == null
                        && (s.State == PlaybackState.Ended
                            || s.State == PlaybackState.Idle
                            || s.StoppedAt != null))
            .Join(
                context.Medias.Where(m => mediaTypes.Contains(m.Type)),
                s => s.MediaId,
                m => m.Id,
                (s, m) => new { Session = s, Media = m });

        if (since.HasValue)
            skipSessions = skipSessions.Where(x => x.Session.StartedAt >= since.Value);

        if (until.HasValue)
            skipSessions = skipSessions.Where(x => x.Session.StartedAt <= until.Value);

        var rows = await skipSessions
            .Select(x => new
            {
                x.Session.MediaId,
                x.Session.ReferenceId,
                x.Session.WatchedDurationSeconds,
                x.Session.PositionSeconds,
                x.Session.DurationSeconds,
                Title = x.Media.Title,
                MediaType = x.Media.Type
            })
            .ToListAsync(cancellationToken);

        var skipped = rows
            .Where(r =>
            {
                var watched = PlaybackSkipRules.EffectiveWatchedSeconds(r.WatchedDurationSeconds, r.PositionSeconds);
                var ratioComplete = r.DurationSeconds > 0
                    && Math.Max(r.PositionSeconds, r.WatchedDurationSeconds) / r.DurationSeconds >= 0.9;
                return !ratioComplete
                       && PlaybackSkipRules.IsSkippedListen(isCompleted: false, isFinished: true, watched);
            })
            .GroupBy(r => r.MediaId)
            .Select(g =>
            {
                var sample = g.First();
                return new TopItemDto
                {
                    Id = g.Key,
                    Name = sample.Title ?? "Unknown",
                    MediaType = sample.MediaType.ToString(),
                    PlayCount = g.Select(x => x.ReferenceId).Distinct().Count()
                };
            })
            .OrderByDescending(x => x.PlayCount)
            .Take(10)
            .ToList();

        return skipped;
    }

    private async Task<List<GenreStatDto>> BuildTopGenresAsync(
        IReadOnlyList<SessionRow> sessions,
        IReadOnlyDictionary<Guid, EpisodeRelation> episodeRelations,
        CancellationToken cancellationToken)
    {
        // An episode has the genres of its serie.
        Guid GenreOwner(Guid mediaId) =>
            episodeRelations.TryGetValue(mediaId, out var relation) ? relation.SerieId : mediaId;

        var ownerIds = sessions.Select(s => GenreOwner(s.MediaId)).Distinct().ToList();
        var mediaGenres = await context.Medias
            .AsNoTracking()
            .Where(m => ownerIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                Genres = m.MetadataTags
                    .Where(mt => mt.MetadataTag.Kind == MetadataTagKind.Genre)
                    .Select(mt => mt.MetadataTag.DisplayName)
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var genreLookup = mediaGenres.ToDictionary(x => x.Id, x => (IList<string>)x.Genres);

        return sessions
            .SelectMany(s => genreLookup.GetValueOrDefault(GenreOwner(s.MediaId), []),
                (s, genre) => new { s.ReferenceId, Genre = genre })
            .GroupBy(x => x.Genre)
            .Select(g => new GenreStatDto
            {
                Genre = g.Key,
                PlayCount = g.DistinctBy(x => x.ReferenceId).Count()
            })
            .OrderByDescending(x => x.PlayCount)
            .Take(10)
            .ToList();
    }

    /// <summary>Time played over the period of the same length that ends where this one starts.</summary>
    private static async Task<double> SumPreviousSecondsAsync(
        IQueryable<MediaPlaybackSession> completedSessions,
        DateTime since,
        DateTime until,
        CancellationToken cancellationToken)
    {
        if (until <= since)
            return 0;

        var previousStart = since - (until - since);
        return await completedSessions
            .Where(s => s.StartedAt >= previousStart && s.StartedAt < since)
            .SumAsync(s => s.WatchedDurationSeconds > 0 ? s.WatchedDurationSeconds : s.DurationSeconds, cancellationToken);
    }

    private async Task<List<TopItemDto>> AttachShowProgressAsync(
        List<TopItemDto> shows,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (shows.Count == 0)
            return shows;

        var serieIds = shows.Select(s => s.Id).ToList();
        var progress = await context.Medias
            .AsNoTracking()
            .OfType<SerieEpisode>()
            .Where(e => serieIds.Contains(e.SerieId) && e.Season.SeasonNumber > 0)
            .Where(e => e.IndexedFiles.Any() || e.RemoteIndexedFiles.Any())
            .Select(e => new
            {
                e.SerieId,
                Watched = context.UserMediaStates.Any(s => s.UserId == userId && s.MediaId == e.Id && s.IsCompleted)
            })
            .GroupBy(e => e.SerieId)
            .Select(g => new { SerieId = g.Key, Total = g.Count(), Watched = g.Count(e => e.Watched) })
            .ToDictionaryAsync(x => x.SerieId, cancellationToken);

        return shows
            .Select(show => progress.TryGetValue(show.Id, out var row)
                ? show with { WatchedEpisodes = row.Watched, EpisodeCount = row.Total }
                : show)
            .ToList();
    }

    private async Task<List<UserStatDto>> BuildTopUsersAsync(
        IReadOnlyList<SessionRow> sessions,
        CancellationToken cancellationToken)
    {
        var users = sessions
            .GroupBy(s => s.UserId)
            .Select(g => new UserStatDto
            {
                UserId = g.Key,
                PlayCount = g.Select(s => s.ReferenceId).Distinct().Count(),
                WatchTimeMinutes = ToMinutes(g.Sum(s => s.Seconds))
            })
            .OrderByDescending(u => u.WatchTimeMinutes)
            .ThenByDescending(u => u.PlayCount)
            .Take(10)
            .ToList();

        var userIds = users.Select(u => u.UserId).ToList();
        var names = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName })
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return users.Select(u => u with { Name = names.GetValueOrDefault(u.UserId) }).ToList();
    }

    private static int ToMinutes(double seconds) => (int)Math.Round(seconds / 60);

    private static DateTime ToLocal(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone);

    /// <summary>A bound without an offset is a date picked by the reader, in the reader's time zone.</summary>
    private static DateTime? ToUtc(DateTime? bound, string? timeZoneId, TimeZoneInfo timeZone)
    {
        if (bound is not { Kind: DateTimeKind.Unspecified } local || string.IsNullOrWhiteSpace(timeZoneId))
            return bound?.ToUniversalTime();

        // Midnight can fall in the hour a daylight saving change skips.
        if (timeZone.IsInvalidTime(local))
            local = local.AddHours(1);

        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    private static DateTime? GetPeriodStart(string period, DateTime now) => period switch
    {
        "week" => now.AddDays(-7),
        "month" => now.AddMonths(-1),
        "year" => now.AddYears(-1),
        _ => null
    };

    private static MediaType[] GetMediaTypes(MediaType? filter) => filter switch
    {
        MediaType.MusicTrack => [MediaType.MusicTrack],
        MediaType.Movie => [MediaType.Movie],
        MediaType.SerieEpisode => [MediaType.SerieEpisode],
        _ => [MediaType.MusicTrack, MediaType.Movie, MediaType.SerieEpisode]
    };

    private static List<TimeSeriesPointDto> BuildTimeSeries(IReadOnlyList<SessionRow> sessions) =>
        sessions
            .GroupBy(s => s.StartedAt.Date)
            .Select(g => new TimeSeriesPointDto
            {
                Date = g.Key,
                Count = g.Select(s => s.ReferenceId).Distinct().Count(),
                WatchTimeMinutes = Math.Round(g.Sum(s => s.Seconds) / 60, 1)
            })
            .OrderBy(x => x.Date)
            .ToList();

    private static List<DayOfWeekPointDto> BuildByDayOfWeek(IReadOnlyList<SessionRow> sessions)
    {
        var dayNames = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        var data = sessions
            .GroupBy(s => (int)s.StartedAt.DayOfWeek)
            .Select(g => new { Day = g.Key, Count = g.Select(s => s.ReferenceId).Distinct().Count() })
            .ToList();

        return Enumerable.Range(0, 7)
            .Select(d => new DayOfWeekPointDto
            {
                Day = d,
                Name = dayNames[d],
                Count = data.FirstOrDefault(x => x.Day == d)?.Count ?? 0
            })
            .ToList();
    }

    private static List<HourOfDayPointDto> BuildByHourOfDay(IReadOnlyList<SessionRow> sessions)
    {
        var data = sessions
            .GroupBy(s => s.StartedAt.Hour)
            .Select(g => new { Hour = g.Key, Count = g.Select(s => s.ReferenceId).Distinct().Count() })
            .ToList();

        return Enumerable.Range(0, 24)
            .Select(h => new HourOfDayPointDto
            {
                Hour = h,
                Count = data.FirstOrDefault(x => x.Hour == h)?.Count ?? 0
            })
            .ToList();
    }

    private static List<DayOfWeekPointDto> BuildEmptyDayOfWeek()
    {
        var dayNames = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        return Enumerable.Range(0, 7)
            .Select(d => new DayOfWeekPointDto { Day = d, Name = dayNames[d], Count = 0 })
            .ToList();
    }

    private static List<HourOfDayPointDto> BuildEmptyHourOfDay() =>
        Enumerable.Range(0, 24)
            .Select(h => new HourOfDayPointDto { Hour = h, Count = 0 })
            .ToList();

    private static async Task<PlaybackDetailsStatsDto?> BuildPlaybackDetailsStatsAsync(
        IQueryable<MediaPlaybackSession> sessions, CancellationToken cancellationToken)
    {
        var detailsQuery = sessions
            .Where(s => s.Details != null)
            .Select(s => s.Details!);

        var totalWithDetails = await detailsQuery.CountAsync(cancellationToken);
        if (totalWithDetails == 0)
            return null;

        var decisions = await detailsQuery
            .GroupBy(d => d.VideoDecision ?? "Unknown")
            .Select(g => new LabelCountDto { Label = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ToListAsync(cancellationToken);

        var audioLanguages = await detailsQuery
            .Where(d => d.AudioTrackLanguage != null)
            .GroupBy(d => d.AudioTrackLanguage!)
            .Select(g => new LabelCountDto { Label = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync(cancellationToken);

        var subtitleLanguages = await detailsQuery
            .Where(d => d.SubtitleTrackLanguage != null)
            .GroupBy(d => d.SubtitleTrackLanguage!)
            .Select(g => new LabelCountDto { Label = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync(cancellationToken);

        var resolutions = await detailsQuery
            .Where(d => d.SourceVideoWidth != null && d.SourceVideoHeight != null)
            .GroupBy(d => d.SourceVideoHeight!.Value)
            .Select(g => new { Height = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync(cancellationToken);

        var resolutionLabels = resolutions
            .Select(r => new LabelCountDto
            {
                Label = r.Height >= 2160 ? "4K" : r.Height >= 1080 ? "1080p" : r.Height >= 720 ? "720p" : $"{r.Height}p",
                Count = r.Count
            })
            .GroupBy(r => r.Label)
            .Select(g => new LabelCountDto { Label = g.Key, Count = g.Sum(x => x.Count) })
            .OrderByDescending(x => x.Count)
            .ToList();

        var transcodeReasons = await detailsQuery
            .Where(d => d.TranscodeReason != null && d.TranscodeReason != TranscodeReason.None)
            .GroupBy(d => d.TranscodeReason!.Value)
            .Select(g => new { Reason = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ToListAsync(cancellationToken);

        var transcodeReasonLabels = transcodeReasons
            .Select(r => new LabelCountDto { Label = FormatTranscodeReason(r.Reason), Count = r.Count })
            .ToList();

        return new PlaybackDetailsStatsDto
        {
            PlaybackDecisions = decisions,
            TopAudioLanguages = audioLanguages,
            TopSubtitleLanguages = subtitleLanguages,
            TopResolutions = resolutionLabels,
            TopTranscodeReasons = transcodeReasonLabels
        };
    }

    private static string FormatTranscodeReason(TranscodeReason reason) => reason switch
    {
        TranscodeReason.VideoCodecNotSupported => "Video codec",
        TranscodeReason.AudioCodecNotSupported => "Audio codec",
        TranscodeReason.ContainerNotSupported => "Container",
        TranscodeReason.HlsSegmentsUnavailable => "HLS segments",
        TranscodeReason.SubtitlesBurnIn => "Subtitles burn-in",
        TranscodeReason.ResolutionNotSupported => "Resolution",
        TranscodeReason.QualityDownscale => "Quality downscale",
        _ => reason.ToString()
    };

    private async Task<List<TopItemDto>> AttachTopItemNavigationAsync(
        List<TopItemDto> items,
        CancellationToken cancellationToken)
    {
        var trackIds = items
            .Where(i => i.MediaType == nameof(MediaType.MusicTrack))
            .Select(i => i.Id)
            .ToList();
        var episodeIds = items
            .Where(i => i.MediaType == nameof(MediaType.SerieEpisode))
            .Select(i => i.Id)
            .ToList();

        Dictionary<Guid, TrackNav> trackNav = [];
        if (trackIds.Count > 0)
        {
            trackNav = await context.Medias
                .AsNoTracking()
                .OfType<MusicTrack>()
                .Where(t => trackIds.Contains(t.Id))
                .Select(t => new TrackNav(
                    t.Id,
                    t.AlbumId,
                    t.Artist != null ? t.Artist.Title : t.Album!.Artist!.Title))
                .ToDictionaryAsync(t => t.TrackId, cancellationToken);
        }

        Dictionary<Guid, EpisodeNav> episodeNav = [];
        if (episodeIds.Count > 0)
        {
            episodeNav = await context.Medias
                .AsNoTracking()
                .OfType<SerieEpisode>()
                .Where(e => episodeIds.Contains(e.Id))
                .Select(e => new EpisodeNav(
                    e.Id,
                    e.SerieId,
                    e.Serie!.Title,
                    e.Season.SeasonNumber,
                    e.EpisodeNumber))
                .ToDictionaryAsync(e => e.EpisodeId, cancellationToken);
        }

        var detailed = await AttachRowDetailsAsync(items, cancellationToken);

        return detailed.Select(item =>
        {
            if (item.MediaType == nameof(MediaType.MusicTrack)
                && trackNav.TryGetValue(item.Id, out var track))
            {
                return item with
                {
                    ParentId = track.AlbumId != Guid.Empty ? track.AlbumId : item.ParentId,
                    Name = MediaDisplayTitles.FormatTrack(track.ArtistTitle, item.Name)
                };
            }

            if (item.MediaType == nameof(MediaType.SerieEpisode)
                && episodeNav.TryGetValue(item.Id, out var nav))
            {
                return item with
                {
                    ParentId = nav.SerieId,
                    SeasonNumber = nav.SeasonNumber,
                    EpisodeNumber = nav.EpisodeNumber,
                    Name = MediaDisplayTitles.FormatEpisode(
                        nav.SerieTitle,
                        item.Name,
                        nav.SeasonNumber,
                        nav.EpisodeNumber)
                };
            }

            return item;
        }).ToList();
    }

    private async Task<List<TopItemDto>> AttachRowDetailsAsync(
        List<TopItemDto> items,
        CancellationToken cancellationToken)
    {
        var details = await MediaRowDetailsResolver.GetByMediaIdAsync(
            context,
            items.Select(i => i.Id).ToList(),
            cancellationToken);

        return items
            .Select(item => details.TryGetValue(item.Id, out var row)
                ? item with { Title = row.Title, Detail = row.Detail }
                : item)
            .ToList();
    }

    private sealed record EpisodeNav(
        Guid EpisodeId,
        Guid SerieId,
        string? SerieTitle,
        int SeasonNumber,
        int EpisodeNumber);

    private sealed record SessionRow(
        Guid UserId,
        Guid MediaId,
        Guid ReferenceId,
        DateTime StartedAt,
        double WatchedDurationSeconds,
        double DurationSeconds,
        Guid? DeviceId,
        string? DeviceName)
    {
        public double Seconds => WatchedDurationSeconds > 0 ? WatchedDurationSeconds : DurationSeconds;
    }

    private sealed record MediaInfo(Guid Id, string? Title, MediaType Type);

    private sealed record TrackRelation(
        Guid TrackId,
        Guid? ArtistId,
        string? ArtistTitle,
        Guid? AlbumId,
        string? AlbumTitle);

    private sealed record EpisodeRelation(Guid EpisodeId, Guid SerieId, string? SerieTitle);

    private sealed record TrackNav(Guid TrackId, Guid AlbumId, string? ArtistTitle);
}
