using K7.Server.Application.Common;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Stats.Queries.GetWatchStats;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using Microsoft.Extensions.Caching.Memory;

namespace K7.Server.Application.Features.Retrospectives.Services;

public interface IRetrospectiveBuilder
{
    /// <summary>
    /// Builds the retrospective of a user over a period, as its owner sees it. Nothing is
    /// stored: it is computed from the playback history and kept in memory for a while.
    /// </summary>
    Task<RetrospectiveDto> BuildAsync(Guid userId, RetrospectivePeriod period, CancellationToken cancellationToken = default);
}

public sealed class RetrospectiveBuilder(
    IApplicationDbContext context,
    ITasteProfileService tasteProfileService,
    IRetrospectiveHighlightsBuilder highlightsBuilder,
    ServerActivityPrivacy serverActivityPrivacy,
    IBoundedMemoryCache cache,
    TimeProvider timeProvider) : IRetrospectiveBuilder
{
    private const int TopCount = 5;
    private const int UsualGenreCount = 3;

    // Under three, "on repeat" and "binge" would be said of an ordinary day.
    private const int MinNotableRepeat = 3;

    // Hours counted as night for the late night track: midnight to five.
    private const int LateNightEndHour = 5;

    // A rank among two or three users would tell who the others are.
    private const int MinRankedUsers = 5;

    // A finished period only changes when history is edited; the current one moves all day.
    private static readonly TimeSpan _closedPeriodCacheDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan _openPeriodCacheDuration = TimeSpan.FromMinutes(10);

    private static readonly MediaType[] _playedTypes = [MediaType.MusicTrack, MediaType.Movie, MediaType.SerieEpisode];

    public async Task<RetrospectiveDto> BuildAsync(
        Guid userId,
        RetrospectivePeriod period,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"retrospective|{userId}|{period.From:O}|{period.To:O}|{period.TimeZone.Id}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is RetrospectiveDto cachedDto)
            return cachedDto;

        var dto = await ComputeAsync(userId, period, cancellationToken);

        var isClosed = period.ToUtcExclusive <= timeProvider.GetUtcNow().UtcDateTime;
        cache.SetWithSize(cacheKey, dto, isClosed ? _closedPeriodCacheDuration : _openPeriodCacheDuration);
        return dto;
    }

    private async Task<RetrospectiveDto> ComputeAsync(
        Guid userId,
        RetrospectivePeriod period,
        CancellationToken cancellationToken)
    {
        var fromUtc = period.FromUtc;
        var toUtc = period.ToUtcExclusive;

        var header = new RetrospectiveDto
        {
            From = period.From,
            To = period.To,
            Year = period.Year,
            TimeZoneId = period.TimeZone.Id,
            GeneratedAt = timeProvider.GetUtcNow(),
            PlaysByHour = new int[24],
            PlaysByDayOfWeek = new int[7]
        };

        // Like the stats page: what the user played, and what they watched with someone else.
        var coViewedReferenceIds = context.MediaPlaybackSessionCoViewers
            .Where(c => c.UserId == userId)
            .Select(c => c.ReferenceId);

        var rows = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId || coViewedReferenceIds.Contains(s.ReferenceId))
            .Where(s => s.CompletedAt != null && s.StartedAt >= fromUtc && s.StartedAt < toUtc)
            .Join(
                context.Medias.Where(m => _playedTypes.Contains(m.Type)),
                s => s.MediaId,
                m => m.Id,
                (s, m) => new
                {
                    s.MediaId,
                    m.Type,
                    m.Title,
                    s.ReferenceId,
                    s.StartedAt,
                    Seconds = s.WatchedDurationSeconds > 0 ? s.WatchedDurationSeconds : s.DurationSeconds,
                    Shared = s.SharedProfileId != null
                        || s.CoWatchingWithSnapshot != null
                        || context.MediaPlaybackSessionCoViewers.Any(c => c.ReferenceId == s.ReferenceId)
                })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return header;

        // One play can span several sessions (resumed after a restart): count it once.
        var plays = rows
            .GroupBy(r => r.ReferenceId)
            .Select(g =>
            {
                var first = g.MinBy(r => r.StartedAt)!;
                return new RetrospectivePlay(
                    first.MediaId,
                    first.Type,
                    first.Title,
                    period.ToLocal(first.StartedAt),
                    g.Sum(r => r.Seconds),
                    g.Any(r => r.Shared));
            })
            .ToList();

        var byHour = new int[24];
        var byDayOfWeek = new int[7];
        foreach (var play in plays)
        {
            byHour[play.StartedLocal.Hour]++;
            // Monday first.
            byDayOfWeek[((int)play.StartedLocal.DayOfWeek + 6) % 7]++;
        }

        var days = plays
            .GroupBy(p => DateOnly.FromDateTime(p.StartedLocal))
            .Select(g => new RetrospectiveDayDto
            {
                Date = g.Key,
                Hours = ToHours(g.Sum(p => p.Seconds)),
                Plays = g.Count()
            })
            .OrderBy(d => d.Date)
            .ToList();

        var musicPlays = plays.Where(p => p.Type == MediaType.MusicTrack).ToList();
        var videoPlays = plays.Where(p => p.Type != MediaType.MusicTrack).ToList();

        var tracks = await LoadTracksAsync(musicPlays, cancellationToken);
        var music = await BuildMusicAsync(userId, fromUtc, musicPlays, tracks, cancellationToken);
        var video = await BuildVideoAsync(videoPlays, cancellationToken);

        var dto = header with
        {
            TotalHours = ToHours(plays.Sum(p => p.Seconds)),
            TotalPlays = plays.Count,
            UniqueItems = plays.Select(p => p.MediaId).Distinct().Count(),
            ActiveDays = days.Count,
            LongestStreakDays = LongestStreak(days.Select(d => d.Date)),
            BusiestDay = days.MaxBy(d => d.Hours),
            PlaysByHour = byHour,
            PlaysByDayOfWeek = byDayOfWeek,
            Months = BuildMonths(plays, tracks),
            Music = music,
            Video = video,
            Taste = await BuildTasteAsync(userId, cancellationToken),
            ServerRank = await BuildServerRankAsync(userId, fromUtc, toUtc, cancellationToken)
        };

        dto = dto with { Personality = RetrospectivePersonalityResolver.Resolve(dto) };
        dto = await highlightsBuilder.AddAsync(dto, userId, period, plays, tracks, cancellationToken);

        return await AttachImagesAsync(dto, cancellationToken);
    }

    private async Task<Dictionary<Guid, RetrospectiveTrackInfo>> LoadTracksAsync(
        IReadOnlyList<RetrospectivePlay> musicPlays,
        CancellationToken cancellationToken)
    {
        var trackIds = musicPlays.Select(p => p.MediaId).Distinct().ToList();
        if (trackIds.Count == 0)
            return [];

        return await context.Medias
            .AsNoTracking()
            .OfType<MusicTrack>()
            .Where(t => trackIds.Contains(t.Id))
            .Select(t => new RetrospectiveTrackInfo(
                t.Id,
                t.Title,
                t.ArtistId ?? t.Album!.ArtistId,
                t.Artist != null ? t.Artist.Title : t.Album!.Artist!.Title,
                t.AlbumId,
                t.Album!.Title,
                t.ReleaseDate ?? t.Album!.ReleaseDate))
            .ToDictionaryAsync(t => t.TrackId, cancellationToken);
    }

    private async Task<RetrospectiveMusicDto?> BuildMusicAsync(
        Guid userId,
        DateTime fromUtc,
        IReadOnlyList<RetrospectivePlay> musicPlays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks,
        CancellationToken cancellationToken)
    {
        if (musicPlays.Count == 0)
            return null;

        var trackIds = tracks.Keys.ToList();
        var known = musicPlays.Where(p => tracks.ContainsKey(p.MediaId)).ToList();

        var topTracks = known
            .GroupBy(p => p.MediaId)
            .Select(g => ToTrackItem(tracks[g.Key], g.Count(), g.Sum(p => p.Seconds)))
            .OrderByDescending(i => i.PlayCount)
            .ThenByDescending(i => i.Hours)
            .Take(TopCount)
            .ToList();

        var artistGroups = known
            .Where(p => tracks[p.MediaId].ArtistId.HasValue)
            .GroupBy(p => tracks[p.MediaId].ArtistId!.Value)
            .ToList();

        var topArtists = artistGroups
            .Select(g => new RetrospectiveItemDto
            {
                Id = g.Key,
                MediaType = nameof(MediaType.MusicArtist),
                Name = tracks[g.First().MediaId].ArtistTitle ?? string.Empty,
                PlayCount = g.Count(),
                Hours = ToHours(g.Sum(p => p.Seconds))
            })
            .OrderByDescending(i => i.PlayCount)
            .ThenByDescending(i => i.Hours)
            .Take(TopCount)
            .ToList();

        var topAlbums = known
            .Where(p => tracks[p.MediaId].AlbumId.HasValue)
            .GroupBy(p => tracks[p.MediaId].AlbumId!.Value)
            .Select(g =>
            {
                var track = tracks[g.First().MediaId];
                return new RetrospectiveItemDto
                {
                    Id = g.Key,
                    MediaType = nameof(MediaType.MusicAlbum),
                    Name = track.AlbumTitle ?? string.Empty,
                    Subtitle = track.ArtistTitle,
                    PlayCount = g.Count(),
                    Hours = ToHours(g.Sum(p => p.Seconds))
                };
            })
            .OrderByDescending(i => i.PlayCount)
            .ThenByDescending(i => i.Hours)
            .Take(TopCount)
            .ToList();

        // A track without a genre of its own takes the genres of its album.
        var albumIds = tracks.Values.Where(t => t.AlbumId.HasValue).Select(t => t.AlbumId!.Value).Distinct().ToList();
        var genres = await LoadGenresAsync(trackIds.Concat(albumIds).ToList(), cancellationToken);
        IReadOnlyList<string> GenresOf(Guid trackId)
        {
            if (genres.TryGetValue(trackId, out var own) && own.Count > 0)
                return own;

            return tracks[trackId].AlbumId is { } albumId && genres.TryGetValue(albumId, out var fromAlbum)
                ? fromAlbum
                : [];
        }

        var topGenres = ToShares(known.SelectMany(p => GenresOf(p.MediaId)), known.Count);
        var topDecades = ToShares(
            known
                .Where(p => tracks[p.MediaId].ReleaseDate.HasValue)
                .Select(p => DecadeName(tracks[p.MediaId].ReleaseDate!.Value.Year)),
            known.Count);

        // A track is discovered when nothing before the period shows the user finishing it.
        var playedBefore = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.CompletedAt != null && s.StartedAt < fromUtc)
            .Where(s => trackIds.Contains(s.MediaId))
            .Select(s => s.MediaId)
            .Distinct()
            .CountAsync(cancellationToken);

        var repeat = known
            .GroupBy(p => (p.MediaId, Date: DateOnly.FromDateTime(p.StartedLocal)))
            .Select(g => (g.Key.MediaId, g.Key.Date, Count: g.Count()))
            .Where(x => x.Count >= MinNotableRepeat)
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Date)
            .FirstOrDefault();

        var lateNight = known
            .Where(p => p.StartedLocal.Hour < LateNightEndHour)
            .GroupBy(p => p.MediaId)
            .Select(g => (MediaId: g.Key, Count: g.Count(), Seconds: g.Sum(p => p.Seconds)))
            .Where(x => x.Count >= MinNotableRepeat)
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();

        return new RetrospectiveMusicDto
        {
            Hours = ToHours(musicPlays.Sum(p => p.Seconds)),
            Plays = musicPlays.Count,
            UniqueTracks = musicPlays.Select(p => p.MediaId).Distinct().Count(),
            UniqueArtists = artistGroups.Count,
            DiscoveredTracks = Math.Max(0, trackIds.Count - playedBefore),
            TopTracks = topTracks,
            TopArtists = topArtists,
            TopAlbums = topAlbums,
            TopGenres = topGenres,
            TopDecades = topDecades,
            MostRepeated = repeat.Count == 0
                ? null
                : new RetrospectiveRepeatDto
                {
                    Track = ToTrackItem(tracks[repeat.MediaId], repeat.Count, 0),
                    Date = repeat.Date,
                    PlayCount = repeat.Count
                },
            LateNightTrack = lateNight.Count == 0
                ? null
                : ToTrackItem(tracks[lateNight.MediaId], lateNight.Count, lateNight.Seconds)
        };
    }

    private async Task<RetrospectiveVideoDto?> BuildVideoAsync(
        IReadOnlyList<RetrospectivePlay> videoPlays,
        CancellationToken cancellationToken)
    {
        if (videoPlays.Count == 0)
            return null;

        var episodeIds = videoPlays
            .Where(p => p.Type == MediaType.SerieEpisode)
            .Select(p => p.MediaId)
            .Distinct()
            .ToList();

        var episodes = episodeIds.Count == 0
            ? []
            : await context.Medias
                .AsNoTracking()
                .OfType<SerieEpisode>()
                .Where(e => episodeIds.Contains(e.Id))
                .Select(e => new { e.Id, e.SerieId, SerieTitle = e.Serie!.Title })
                .ToDictionaryAsync(e => e.Id, cancellationToken);

        // A title is a movie or a serie: an episode counts for its serie.
        Guid TitleOf(RetrospectivePlay play) =>
            episodes.TryGetValue(play.MediaId, out var episode) ? episode.SerieId : play.MediaId;

        var moviePlays = videoPlays.Where(p => p.Type == MediaType.Movie).ToList();
        var episodePlays = videoPlays.Where(p => episodes.ContainsKey(p.MediaId)).ToList();

        var topMovies = moviePlays
            .GroupBy(p => p.MediaId)
            .Select(g => new RetrospectiveItemDto
            {
                Id = g.Key,
                MediaType = nameof(MediaType.Movie),
                Name = g.First().Title ?? string.Empty,
                PlayCount = g.Count(),
                Hours = ToHours(g.Sum(p => p.Seconds))
            })
            .OrderByDescending(i => i.PlayCount)
            .ThenByDescending(i => i.Hours)
            .Take(TopCount)
            .ToList();

        var topSeries = episodePlays
            .GroupBy(p => episodes[p.MediaId].SerieId)
            .Select(g => new RetrospectiveItemDto
            {
                Id = g.Key,
                MediaType = nameof(MediaType.Serie),
                Name = episodes[g.First().MediaId].SerieTitle ?? string.Empty,
                PlayCount = g.Count(),
                Hours = ToHours(g.Sum(p => p.Seconds))
            })
            .OrderByDescending(i => i.Hours)
            .ThenByDescending(i => i.PlayCount)
            .Take(TopCount)
            .ToList();

        var titlePlays = moviePlays.Concat(episodePlays).ToList();
        var titleSeconds = titlePlays
            .GroupBy(TitleOf)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Seconds));
        var titleIds = titleSeconds.Keys.ToList();

        var genres = await LoadGenresAsync(titleIds, cancellationToken);
        var topGenres = ToShares(
            titlePlays.SelectMany(p => genres.GetValueOrDefault(TitleOf(p), [])),
            titlePlays.Count);

        var credits = await WatchStatsCreditRankingsBuilder.BuildAsync(context, titleSeconds, cancellationToken);

        var releaseYears = await context.Medias
            .AsNoTracking()
            .Where(m => titleIds.Contains(m.Id) && m.ReleaseDate != null)
            .Select(m => m.ReleaseDate!.Value.Year)
            .ToListAsync(cancellationToken);

        var binge = episodePlays
            .GroupBy(p => (episodes[p.MediaId].SerieId, Date: DateOnly.FromDateTime(p.StartedLocal)))
            .Select(g => (g.Key.SerieId, g.Key.Date, Count: g.Count(), Seconds: g.Sum(p => p.Seconds), First: g.First()))
            .Where(x => x.Count >= MinNotableRepeat)
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Date)
            .FirstOrDefault();

        return new RetrospectiveVideoDto
        {
            Hours = ToHours(videoPlays.Sum(p => p.Seconds)),
            Movies = moviePlays.Select(p => p.MediaId).Distinct().Count(),
            Episodes = episodePlays.Count,
            Series = episodePlays.Select(p => episodes[p.MediaId].SerieId).Distinct().Count(),
            SharedPercent = Percent(videoPlays.Count(p => p.Shared), videoPlays.Count),
            AverageReleaseYear = releaseYears.Count == 0 ? null : (int)Math.Round(releaseYears.Average()),
            TopMovies = topMovies,
            TopSeries = topSeries,
            TopGenres = topGenres,
            TopDirectors = credits.Directors.Take(TopCount).ToList(),
            TopActors = credits.Actors.Take(TopCount).ToList(),
            TopDecades = credits.Decades.Take(TopCount).ToList(),
            BiggestBinge = binge.Count == 0
                ? null
                : new RetrospectiveBingeDto
                {
                    Serie = new RetrospectiveItemDto
                    {
                        Id = binge.SerieId,
                        MediaType = nameof(MediaType.Serie),
                        Name = episodes[binge.First.MediaId].SerieTitle ?? string.Empty,
                        PlayCount = binge.Count,
                        Hours = ToHours(binge.Seconds)
                    },
                    Date = binge.Date,
                    Episodes = binge.Count
                }
        };
    }

    private static List<RetrospectiveMonthDto> BuildMonths(
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks) =>
        plays
            .GroupBy(p => (p.StartedLocal.Year, p.StartedLocal.Month))
            .OrderBy(g => g.Key.Year)
            .ThenBy(g => g.Key.Month)
            .Select(g =>
            {
                var topTrack = g
                    .Where(p => tracks.ContainsKey(p.MediaId))
                    .GroupBy(p => p.MediaId)
                    .Select(t => (MediaId: t.Key, Count: t.Count(), Seconds: t.Sum(p => p.Seconds)))
                    .OrderByDescending(t => t.Count)
                    .ThenByDescending(t => t.Seconds)
                    .FirstOrDefault();

                return new RetrospectiveMonthDto
                {
                    Year = g.Key.Year,
                    Month = g.Key.Month,
                    Hours = ToHours(g.Sum(p => p.Seconds)),
                    Plays = g.Count(),
                    TopTrack = topTrack.Count == 0
                        ? null
                        : ToTrackItem(tracks[topTrack.MediaId], topTrack.Count, topTrack.Seconds)
                };
            })
            .ToList();

    private async Task<RetrospectiveTasteDto?> BuildTasteAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await tasteProfileService.GetAsync(userId, cancellationToken);

        List<string> Usual(TasteDomain domain) =>
            profile.Affinities
                .Where(a => a.Kind == TasteAffinityKind.Genre && a.Domain == domain && a.Weight > 0)
                .OrderByDescending(a => a.Weight)
                .Take(UsualGenreCount)
                .Select(a => a.DisplayName)
                .ToList();

        var video = Usual(TasteDomain.Video);
        var music = Usual(TasteDomain.Music);
        return video.Count == 0 && music.Count == 0
            ? null
            : new RetrospectiveTasteDto { UsualVideoGenres = video, UsualMusicGenres = music };
    }

    /// <summary>
    /// Where the user stands by time played. Only a share comes out, and users who keep their
    /// activity out of what the server shows to others are not counted.
    /// </summary>
    private async Task<RetrospectiveServerRankDto?> BuildServerRankAsync(
        Guid userId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        var totals = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.CompletedAt != null && s.StartedAt >= fromUtc && s.StartedAt < toUtc)
            .GroupBy(s => s.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                Seconds = g.Sum(s => s.WatchedDurationSeconds > 0 ? s.WatchedDurationSeconds : s.DurationSeconds)
            })
            .ToListAsync(cancellationToken);

        var mine = totals.FirstOrDefault(t => t.UserId == userId);
        if (mine is null)
            return null;

        var optedOut = await serverActivityPrivacy.GetOptedOutUserIdsAsync(cancellationToken);
        var others = totals.Where(t => t.UserId != userId && !optedOut.Contains(t.UserId)).ToList();
        if (others.Count < MinRankedUsers - 1)
            return null;

        return new RetrospectiveServerRankDto
        {
            Percentile = (int)Math.Floor(100.0 * others.Count(o => o.Seconds < mine.Seconds) / others.Count)
        };
    }

    private async Task<Dictionary<Guid, List<string>>> LoadGenresAsync(
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        if (mediaIds.Count == 0)
            return [];

        var rows = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                Genres = m.MetadataTags
                    .Where(t => t.MetadataTag.Kind == MetadataTagKind.Genre)
                    .Select(t => t.MetadataTag.DisplayName)
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.Id, r => r.Genres);
    }

    private async Task<RetrospectiveDto> AttachImagesAsync(RetrospectiveDto dto, CancellationToken cancellationToken)
    {
        var items = RetrospectiveItems.Enumerate(dto).Where(i => i.Id.HasValue).ToList();
        if (items.Count == 0)
            return dto;

        var images = await MediaCoverPictureResolver.GetCoverImageUrlsByMediaIdAsync(
            context,
            items.Select(i => i.Id!.Value).Distinct().ToList(),
            cancellationToken);

        return RetrospectiveItems.Map(
            dto,
            item => item.Id is { } id && images.TryGetValue(id, out var url) ? item with { ImageUrl = url } : item);
    }

    internal static RetrospectiveItemDto ToTrackItem(RetrospectiveTrackInfo track, int playCount, double seconds) =>
        new()
        {
            Id = track.TrackId,
            MediaType = nameof(MediaType.MusicTrack),
            Name = track.Title ?? string.Empty,
            Subtitle = track.ArtistTitle,
            PlayCount = playCount,
            Hours = ToHours(seconds)
        };

    private static List<RetrospectiveShareDto> ToShares(IEnumerable<string> names, int totalPlays) =>
        names
            .GroupBy(n => n)
            .Select(g => new RetrospectiveShareDto
            {
                Name = g.Key,
                PlayCount = g.Count(),
                Percent = Percent(g.Count(), totalPlays)
            })
            .OrderByDescending(s => s.PlayCount)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .Take(TopCount)
            .ToList();

    private static int LongestStreak(IEnumerable<DateOnly> orderedDays)
    {
        var longest = 0;
        var current = 0;
        DateOnly? previous = null;
        foreach (var day in orderedDays)
        {
            current = previous is { } p && day.DayNumber == p.DayNumber + 1 ? current + 1 : 1;
            longest = Math.Max(longest, current);
            previous = day;
        }

        return longest;
    }

    private static string DecadeName(int year) => $"{year / 10 * 10}";

    private static double ToHours(double seconds) => Math.Round(seconds / 3600.0, 1);

    private static double Percent(int part, int total) =>
        total == 0 ? 0 : Math.Round(100.0 * part / total, 1);
}

/// <summary>One play of the period: its sessions merged, its start in the time zone of the owner.</summary>
public sealed record RetrospectivePlay(
    Guid MediaId,
    MediaType Type,
    string? Title,
    DateTime StartedLocal,
    double Seconds,
    bool Shared);

public sealed record RetrospectiveTrackInfo(
    Guid TrackId,
    string? Title,
    Guid? ArtistId,
    string? ArtistTitle,
    Guid? AlbumId,
    string? AlbumTitle,
    DateOnly? ReleaseDate);
