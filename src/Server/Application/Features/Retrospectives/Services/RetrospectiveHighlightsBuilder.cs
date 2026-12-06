using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.Retrospectives.Services;

public interface IRetrospectiveHighlightsBuilder
{
    /// <summary>
    /// Adds to a retrospective what was rated and reviewed over the period, the distinctions
    /// that earns, and the facts that set this period apart from anyone else's.
    /// </summary>
    Task<RetrospectiveDto> AddAsync(
        RetrospectiveDto dto,
        Guid userId,
        RetrospectivePeriod period,
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks,
        CancellationToken cancellationToken = default);
}

public sealed class RetrospectiveHighlightsBuilder(
    IApplicationDbContext context,
    TimeProvider timeProvider) : IRetrospectiveHighlightsBuilder
{
    private const int RatedItemCount = 5;
    private const double HighestMinStars = 4;
    private const double LowestMaxStars = 2;

    private const int CriticReviews = 10;
    private const int RaterRatings = 30;
    private const int JudgeMinRatings = 10;
    private const double ToughJudgeMaxAverage = 2.5;
    private const double GenerousMinAverage = 4.25;

    // "Nobody else" among two or three users is said of nearly everything.
    private const int OnlyOneMinOtherUsers = 4;
    private const int OnlyOneArtistPlays = 10;
    private const int OnlyOneSerieEpisodes = 5;
    private const int OnlyOneMoviePlays = 2;

    private const int ObsessionPlays = 15;
    private const int ObsessionMaxDays = 14;
    private const int ObsessionQuietDays = 30;

    private const int NewFavoritePlays = 10;
    private const int CompletedSerieEpisodes = 8;
    private const double AgainstTheGrainStars = 2;
    private const int RitualDays = 8;
    private const int RewatchPlays = 3;
    private const int TimeTravelYears = 40;
    private const int FaithfulMonths = 10;
    private const int DiscographyTracks = 40;

    public async Task<RetrospectiveDto> AddAsync(
        RetrospectiveDto dto,
        Guid userId,
        RetrospectivePeriod period,
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks,
        CancellationToken cancellationToken = default)
    {
        if (plays.Count == 0)
            return dto;

        var ratings = await LoadRatingsAsync(userId, period, cancellationToken);
        var reviews = await BuildReviewsAsync(userId, period, ratings, cancellationToken);
        var facts = await BuildFactsAsync(dto, userId, period, plays, tracks, ratings, cancellationToken);

        return dto with
        {
            Reviews = reviews,
            Distinctions = ResolveDistinctions(reviews),
            Facts = facts
        };
    }

    /// <summary>The second titles a period of ratings and reviews earns, the most telling first.</summary>
    public static IReadOnlyList<RetrospectiveDistinction> ResolveDistinctions(RetrospectiveReviewsDto? reviews)
    {
        if (reviews is null)
            return [];

        var distinctions = new List<RetrospectiveDistinction>();
        if (reviews.Reviews >= CriticReviews)
            distinctions.Add(RetrospectiveDistinction.Critic);

        if (reviews.Ratings >= JudgeMinRatings && reviews.AverageStars <= ToughJudgeMaxAverage)
            distinctions.Add(RetrospectiveDistinction.ToughJudge);
        else if (reviews.Ratings >= JudgeMinRatings && reviews.AverageStars >= GenerousMinAverage)
            distinctions.Add(RetrospectiveDistinction.Generous);

        if (reviews.Ratings >= RaterRatings)
            distinctions.Add(RetrospectiveDistinction.Rater);

        return distinctions;
    }

    private async Task<List<PeriodRating>> LoadRatingsAsync(
        Guid userId,
        RetrospectivePeriod period,
        CancellationToken cancellationToken)
    {
        // A user has few ratings, and dates with an offset do not compare in every database:
        // the period is applied here.
        var rows = await context.Ratings
            .AsNoTracking()
            .OfType<UserRating>()
            .Where(r => r.UserId == userId)
            .Select(r => new { r.MediaId, r.Value, r.MinimumValue, r.MaximumValue, r.Created, r.LastModified })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => (
                r.MediaId,
                Stars: ToStars(r.Value, r.MinimumValue, r.MaximumValue),
                At: (r.LastModified == default ? r.Created : r.LastModified).UtcDateTime))
            .Where(r => r.Stars.HasValue && r.At >= period.FromUtc && r.At < period.ToUtcExclusive)
            .Select(r => new PeriodRating(r.MediaId, r.Stars!.Value, r.At))
            .ToList();
    }

    private async Task<RetrospectiveReviewsDto?> BuildReviewsAsync(
        Guid userId,
        RetrospectivePeriod period,
        IReadOnlyList<PeriodRating> ratings,
        CancellationToken cancellationToken)
    {
        var reviewDates = await context.MediaReviews
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => r.Created)
            .ToListAsync(cancellationToken);

        var reviews = reviewDates.Count(d => d.UtcDateTime >= period.FromUtc && d.UtcDateTime < period.ToUtcExclusive);
        if (ratings.Count == 0 && reviews == 0)
            return null;

        if (ratings.Count == 0)
            return new RetrospectiveReviewsDto { Reviews = reviews };

        var best = ratings.Max(r => r.Stars);
        var worst = ratings.Min(r => r.Stars);
        var highest = best >= HighestMinStars ? ratings.Where(r => r.Stars == best).ToList() : [];
        var lowest = worst <= LowestMaxStars && worst < best ? ratings.Where(r => r.Stars == worst).ToList() : [];

        var shown = highest.OrderByDescending(r => r.At).Take(RatedItemCount)
            .Concat(lowest.OrderByDescending(r => r.At).Take(RatedItemCount))
            .Select(r => r.MediaId)
            .ToList();
        var items = await LoadItemsAsync(shown, cancellationToken);

        RetrospectiveRatedGroupDto? Group(List<PeriodRating> group, double stars) =>
            group.Count == 0
                ? null
                : new RetrospectiveRatedGroupDto
                {
                    Stars = stars,
                    Count = group.Count,
                    Items = group
                        .OrderByDescending(r => r.At)
                        .Take(RatedItemCount)
                        .Where(r => items.ContainsKey(r.MediaId))
                        .Select(r => items[r.MediaId])
                        .ToList()
                };

        return new RetrospectiveReviewsDto
        {
            Ratings = ratings.Count,
            Reviews = reviews,
            AverageStars = Math.Round(ratings.Average(r => r.Stars), 1),
            Highest = Group(highest, best),
            Lowest = Group(lowest, worst)
        };
    }

    private async Task<IReadOnlyList<RetrospectiveFactDto>> BuildFactsAsync(
        RetrospectiveDto dto,
        Guid userId,
        RetrospectivePeriod period,
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks,
        IReadOnlyList<PeriodRating> ratings,
        CancellationToken cancellationToken)
    {
        var music = plays
            .Where(p => tracks.ContainsKey(p.MediaId) && tracks[p.MediaId].ArtistId.HasValue)
            .ToList();
        var byArtist = music
            .GroupBy(p => tracks[p.MediaId].ArtistId!.Value)
            .Select(g => new ArtistPlays(g.Key, tracks[g.First().MediaId].ArtistTitle ?? string.Empty, [.. g]))
            .ToList();

        var moviePlays = plays.Where(p => p.Type == MediaType.Movie).ToList();
        var episodes = await LoadEpisodesAsync(plays, cancellationToken);
        var episodePlays = plays.Where(p => episodes.ContainsKey(p.MediaId)).ToList();
        var bySerie = episodePlays
            .GroupBy(p => episodes[p.MediaId].SerieId)
            .Select(g => new SeriePlays(g.Key, episodes[g.First().MediaId].SerieTitle ?? string.Empty, [.. g]))
            .ToList();

        RetrospectiveItemDto TitleItem(RetrospectivePlay play)
        {
            if (tracks.TryGetValue(play.MediaId, out var track))
                return RetrospectiveBuilder.ToTrackItem(track, 1, play.Seconds);

            return episodes.TryGetValue(play.MediaId, out var episode)
                ? new RetrospectiveItemDto { Id = episode.SerieId, MediaType = nameof(MediaType.Serie), Name = episode.SerieTitle ?? string.Empty }
                : MovieItem(play.MediaId, play.Title, 1, play.Seconds);
        }

        var candidates = new List<RetrospectiveFactDto?>
        {
            await BuildOnlyOneAsync(userId, period, byArtist, bySerie, moviePlays, cancellationToken),
            BuildObsession(period, plays, tracks),
            await BuildNewFavoriteAsync(dto, userId, period, cancellationToken),
            await BuildSerieCompletedAsync(bySerie, cancellationToken),
            await BuildAgainstTheGrainAsync(ratings, cancellationToken),
            BuildWeeklyRitual(byArtist),
            BuildRewatch(moviePlays),
            await BuildTimeTravelAsync(plays, tracks, episodes, TitleItem, cancellationToken),
            BuildFaithful(byArtist),
            BuildDiscography(byArtist),
            BuildBookends(period, plays, TitleItem)
        };

        // The rarest kinds come first. Two facts can be about the same title: the reader keeps
        // the first one, which is not the same for the owner and for someone else.
        return candidates.Where(f => f is not null).Select(f => f!).OrderBy(f => f.Kind).ToList();
    }

    /// <summary>
    /// The artist, serie or movie the user spent the most time on that no other user played.
    /// It says something of every other user, opted out of the shared activity or not, but
    /// only that none of them played one title: it names nobody and shows no figure of theirs.
    /// </summary>
    private async Task<RetrospectiveFactDto?> BuildOnlyOneAsync(
        Guid userId,
        RetrospectivePeriod period,
        IReadOnlyList<ArtistPlays> byArtist,
        IReadOnlyList<SeriePlays> bySerie,
        IReadOnlyList<RetrospectivePlay> moviePlays,
        CancellationToken cancellationToken)
    {
        var artists = byArtist.Where(a => a.Plays.Count >= OnlyOneArtistPlays).ToList();
        var series = bySerie.Where(s => s.Plays.Count >= OnlyOneSerieEpisodes).ToList();
        var movies = moviePlays.GroupBy(p => p.MediaId).Where(g => g.Count() >= OnlyOneMoviePlays).ToList();
        if (artists.Count == 0 && series.Count == 0 && movies.Count == 0)
            return null;

        var fromUtc = period.FromUtc;
        var toUtc = period.ToUtcExclusive;
        var others = context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId != userId && s.CompletedAt != null && s.StartedAt >= fromUtc && s.StartedAt < toUtc);

        if (await others.Select(s => s.UserId).Distinct().CountAsync(cancellationToken) < OnlyOneMinOtherUsers)
            return null;

        var artistIds = artists.Select(a => (Guid?)a.ArtistId).ToList();
        var serieIds = series.Select(s => s.SerieId).ToList();
        var movieIds = movies.Select(g => g.Key).ToList();

        var sharedArtists = artistIds.Count == 0
            ? []
            : await others
                .Join(context.Medias.OfType<MusicTrack>(), s => s.MediaId, t => t.Id, (s, t) => t.ArtistId ?? t.Album!.ArtistId)
                .Where(id => artistIds.Contains(id))
                .Distinct()
                .ToListAsync(cancellationToken);
        var sharedSeries = serieIds.Count == 0
            ? []
            : await others
                .Join(context.Medias.OfType<SerieEpisode>(), s => s.MediaId, e => e.Id, (s, e) => e.SerieId)
                .Where(id => serieIds.Contains(id))
                .Distinct()
                .ToListAsync(cancellationToken);
        var sharedMovies = movieIds.Count == 0
            ? []
            : await others
                .Where(s => movieIds.Contains(s.MediaId))
                .Select(s => s.MediaId)
                .Distinct()
                .ToListAsync(cancellationToken);

        var mine = artists
            .Where(a => !sharedArtists.Contains(a.ArtistId))
            .Select(a => (Item: ArtistItem(a), Seconds: a.Plays.Sum(p => p.Seconds)))
            .Concat(series
                .Where(s => !sharedSeries.Contains(s.SerieId))
                .Select(s => (Item: SerieItem(s), Seconds: s.Plays.Sum(p => p.Seconds))))
            .Concat(movies
                .Where(g => !sharedMovies.Contains(g.Key))
                .Select(g => (Item: MovieItem(g.Key, g.First().Title, g.Count(), g.Sum(p => p.Seconds)), Seconds: g.Sum(p => p.Seconds))))
            .OrderByDescending(x => x.Seconds)
            .ToList();

        return mine.Count == 0
            ? null
            : new RetrospectiveFactDto { Kind = RetrospectiveFactKind.OnlyOne, Item = mine[0].Item, Value = mine[0].Item.PlayCount };
    }

    private RetrospectiveFactDto? BuildObsession(
        RetrospectivePeriod period,
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks)
    {
        // "Then left alone" needs time to have passed since the last play.
        var today = DateOnly.FromDateTime(period.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var horizon = today < period.To ? today : period.To;

        var best = plays
            .Where(p => tracks.TryGetValue(p.MediaId, out var track) && track.AlbumId.HasValue)
            .GroupBy(p => tracks[p.MediaId].AlbumId!.Value)
            .Select(g => (
                Plays: g.ToList(),
                First: DateOnly.FromDateTime(g.Min(p => p.StartedLocal)),
                Last: DateOnly.FromDateTime(g.Max(p => p.StartedLocal))))
            .Where(x => x.Plays.Count >= ObsessionPlays
                && x.Last.DayNumber - x.First.DayNumber < ObsessionMaxDays
                && horizon.DayNumber - x.Last.DayNumber >= ObsessionQuietDays)
            .OrderByDescending(x => x.Plays.Count)
            .FirstOrDefault();

        if (best.Plays is null)
            return null;

        var track = tracks[best.Plays[0].MediaId];
        return new RetrospectiveFactDto
        {
            Kind = RetrospectiveFactKind.Obsession,
            Item = new RetrospectiveItemDto
            {
                Id = track.AlbumId,
                MediaType = nameof(MediaType.MusicAlbum),
                Name = track.AlbumTitle ?? string.Empty,
                Subtitle = track.ArtistTitle,
                PlayCount = best.Plays.Count,
                Hours = ToHours(best.Plays.Sum(p => p.Seconds))
            },
            Value = best.Plays.Count,
            OtherValue = best.Last.DayNumber - best.First.DayNumber + 1,
            Date = best.First
        };
    }

    private async Task<RetrospectiveFactDto?> BuildNewFavoriteAsync(
        RetrospectiveDto dto,
        Guid userId,
        RetrospectivePeriod period,
        CancellationToken cancellationToken)
    {
        var top = dto.Music?.TopArtists.Where(a => a.Id.HasValue).ToList() ?? [];
        if (top.Count == 0)
            return null;

        var fromUtc = period.FromUtc;
        var before = context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.CompletedAt != null && s.StartedAt < fromUtc);

        // Without anything before the period, every artist is new: that says nothing.
        if (!await before.AnyAsync(cancellationToken))
            return null;

        var topIds = top.Select(a => a.Id).ToList();
        var known = await before
            .Join(context.Medias.OfType<MusicTrack>(), s => s.MediaId, t => t.Id, (s, t) => t.ArtistId ?? t.Album!.ArtistId)
            .Where(id => topIds.Contains(id))
            .Distinct()
            .ToListAsync(cancellationToken);

        for (var rank = 0; rank < top.Count; rank++)
        {
            if (top[rank].PlayCount >= NewFavoritePlays && !known.Contains(top[rank].Id))
                return new RetrospectiveFactDto { Kind = RetrospectiveFactKind.NewFavorite, Item = top[rank], Value = rank + 1 };
        }

        return null;
    }

    private async Task<RetrospectiveFactDto?> BuildSerieCompletedAsync(
        IReadOnlyList<SeriePlays> bySerie,
        CancellationToken cancellationToken)
    {
        var watched = bySerie
            .Select(s => (Serie: s, Episodes: s.Plays.Select(p => p.MediaId).Distinct().Count()))
            .Where(x => x.Episodes >= CompletedSerieEpisodes)
            .ToList();
        if (watched.Count == 0)
            return null;

        var serieIds = watched.Select(x => x.Serie.SerieId).ToList();
        var totals = await context.Medias
            .AsNoTracking()
            .OfType<SerieEpisode>()
            .Where(e => serieIds.Contains(e.SerieId))
            .GroupBy(e => e.SerieId)
            .Select(g => new { SerieId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SerieId, x => x.Count, cancellationToken);

        var complete = watched
            .Where(x => totals.TryGetValue(x.Serie.SerieId, out var total) && x.Episodes >= total)
            .OrderByDescending(x => x.Episodes)
            .FirstOrDefault();

        return complete.Serie is null
            ? null
            : new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.SerieCompleted,
                Item = SerieItem(complete.Serie),
                Value = complete.Episodes
            };
    }

    /// <summary>
    /// The title the user rated the furthest from the rating its metadata provider gives it.
    /// Ratings of other users are not read: they have a sharing scope of their own.
    /// </summary>
    private async Task<RetrospectiveFactDto?> BuildAgainstTheGrainAsync(
        IReadOnlyList<PeriodRating> ratings,
        CancellationToken cancellationToken)
    {
        if (ratings.Count == 0)
            return null;

        var mediaIds = ratings.Select(r => r.MediaId).Distinct().ToList();
        var provided = await context.Ratings
            .AsNoTracking()
            .Where(r => r.Source == RatingSource.MetadataProvider && mediaIds.Contains(r.MediaId))
            .Select(r => new { r.MediaId, r.Value, r.MinimumValue, r.MaximumValue })
            .ToListAsync(cancellationToken);

        var publicStars = provided
            .Select(r => (r.MediaId, Stars: ToStars(r.Value, r.MinimumValue, r.MaximumValue)))
            .Where(r => r.Stars.HasValue)
            .GroupBy(r => r.MediaId)
            .ToDictionary(g => g.Key, g => RoundToHalf(g.Average(r => r.Stars!.Value)));

        var furthest = ratings
            .Where(r => publicStars.ContainsKey(r.MediaId))
            .Select(r => (Rating: r, Public: publicStars[r.MediaId]))
            .Where(x => Math.Abs(x.Rating.Stars - x.Public) >= AgainstTheGrainStars)
            .OrderByDescending(x => Math.Abs(x.Rating.Stars - x.Public))
            .ThenByDescending(x => x.Rating.At)
            .FirstOrDefault();

        if (furthest.Rating is null)
            return null;

        var items = await LoadItemsAsync([furthest.Rating.MediaId], cancellationToken);
        return items.TryGetValue(furthest.Rating.MediaId, out var item)
            ? new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.AgainstTheGrain,
                Item = item,
                Value = furthest.Rating.Stars,
                OtherValue = furthest.Public
            }
            : null;
    }

    private static RetrospectiveFactDto? BuildWeeklyRitual(IReadOnlyList<ArtistPlays> byArtist)
    {
        var best = byArtist
            .Select(a =>
            {
                var days = a.Plays.Select(p => DateOnly.FromDateTime(p.StartedLocal)).Distinct().ToList();
                var weekday = days.GroupBy(d => d.DayOfWeek).OrderByDescending(g => g.Count()).First();
                return (Artist: a, Days: days.Count, Weekday: weekday.Key, WeekdayDays: weekday.Count());
            })
            // Half of the days this artist was played fall on the same day of the week.
            .Where(x => x.WeekdayDays >= RitualDays && x.WeekdayDays * 2 >= x.Days)
            .OrderByDescending(x => x.WeekdayDays)
            .FirstOrDefault();

        return best.Artist is null
            ? null
            : new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.WeeklyRitual,
                Item = ArtistItem(best.Artist),
                // Monday first, like the plays by day of the week.
                Value = ((int)best.Weekday + 6) % 7,
                OtherValue = best.WeekdayDays
            };
    }

    private static RetrospectiveFactDto? BuildRewatch(IReadOnlyList<RetrospectivePlay> moviePlays)
    {
        var most = moviePlays
            .GroupBy(p => p.MediaId)
            .Where(g => g.Count() >= RewatchPlays)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        return most is null
            ? null
            : new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.Rewatch,
                Item = MovieItem(most.Key, most.First().Title, most.Count(), most.Sum(p => p.Seconds)),
                Value = most.Count()
            };
    }

    private async Task<RetrospectiveFactDto?> BuildTimeTravelAsync(
        IReadOnlyList<RetrospectivePlay> plays,
        IReadOnlyDictionary<Guid, RetrospectiveTrackInfo> tracks,
        IReadOnlyDictionary<Guid, EpisodeInfo> episodes,
        Func<RetrospectivePlay, RetrospectiveItemDto> titleItem,
        CancellationToken cancellationToken)
    {
        var movieIds = plays.Where(p => p.Type == MediaType.Movie).Select(p => p.MediaId).Distinct().ToList();
        var movieYears = movieIds.Count == 0
            ? []
            : await context.Medias
                .AsNoTracking()
                .Where(m => movieIds.Contains(m.Id) && m.ReleaseDate != null)
                .Select(m => new { m.Id, m.ReleaseDate!.Value.Year })
                .ToDictionaryAsync(m => m.Id, m => m.Year, cancellationToken);

        int? YearOf(RetrospectivePlay play)
        {
            if (tracks.TryGetValue(play.MediaId, out var track))
                return track.ReleaseDate?.Year;

            if (episodes.TryGetValue(play.MediaId, out var episode))
                return episode.SerieReleaseDate?.Year;

            return movieYears.TryGetValue(play.MediaId, out var year) ? year : null;
        }

        var dated = plays
            .Select(p => (Play: p, Year: YearOf(p)))
            .Where(x => x.Year.HasValue)
            .ToList();
        if (dated.Count == 0)
            return null;

        var oldest = dated.MinBy(x => x.Year);
        var newest = dated.MaxBy(x => x.Year);
        return newest.Year - oldest.Year < TimeTravelYears
            ? null
            : new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.TimeTravel,
                Item = titleItem(oldest.Play),
                OtherItem = titleItem(newest.Play),
                Value = oldest.Year!.Value,
                OtherValue = newest.Year!.Value
            };
    }

    private static RetrospectiveFactDto? BuildFaithful(IReadOnlyList<ArtistPlays> byArtist)
    {
        var best = byArtist
            .Select(a => (Artist: a, Months: a.Plays.Select(p => (p.StartedLocal.Year, p.StartedLocal.Month)).Distinct().Count()))
            .Where(x => x.Months >= FaithfulMonths)
            .OrderByDescending(x => x.Months)
            .ThenByDescending(x => x.Artist.Plays.Count)
            .FirstOrDefault();

        return best.Artist is null
            ? null
            : new RetrospectiveFactDto { Kind = RetrospectiveFactKind.Faithful, Item = ArtistItem(best.Artist), Value = best.Months };
    }

    private static RetrospectiveFactDto? BuildDiscography(IReadOnlyList<ArtistPlays> byArtist)
    {
        var best = byArtist
            .Select(a => (Artist: a, Tracks: a.Plays.Select(p => p.MediaId).Distinct().Count()))
            .Where(x => x.Tracks >= DiscographyTracks)
            .OrderByDescending(x => x.Tracks)
            .FirstOrDefault();

        return best.Artist is null
            ? null
            : new RetrospectiveFactDto { Kind = RetrospectiveFactKind.Discography, Item = ArtistItem(best.Artist), Value = best.Tracks };
    }

    private RetrospectiveFactDto BuildBookends(
        RetrospectivePeriod period,
        IReadOnlyList<RetrospectivePlay> plays,
        Func<RetrospectivePlay, RetrospectiveItemDto> titleItem)
    {
        var first = plays.MinBy(p => p.StartedLocal)!;
        var last = plays.MaxBy(p => p.StartedLocal)!;

        // A period still running has no last play yet.
        var isClosed = period.ToUtcExclusive <= timeProvider.GetUtcNow().UtcDateTime;
        var firstItem = titleItem(first);
        var lastItem = titleItem(last);

        return new RetrospectiveFactDto
        {
            Kind = RetrospectiveFactKind.Bookends,
            Item = firstItem,
            OtherItem = isClosed && lastItem.Id != firstItem.Id ? lastItem : null,
            Date = DateOnly.FromDateTime(first.StartedLocal)
        };
    }

    private async Task<Dictionary<Guid, EpisodeInfo>> LoadEpisodesAsync(
        IReadOnlyList<RetrospectivePlay> plays,
        CancellationToken cancellationToken)
    {
        var episodeIds = plays.Where(p => p.Type == MediaType.SerieEpisode).Select(p => p.MediaId).Distinct().ToList();
        if (episodeIds.Count == 0)
            return [];

        return await context.Medias
            .AsNoTracking()
            .OfType<SerieEpisode>()
            .Where(e => episodeIds.Contains(e.Id))
            .Select(e => new EpisodeInfo(e.Id, e.SerieId, e.Serie!.Title, e.Serie!.ReleaseDate))
            .ToDictionaryAsync(e => e.EpisodeId, cancellationToken);
    }

    private async Task<Dictionary<Guid, RetrospectiveItemDto>> LoadItemsAsync(
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        if (mediaIds.Count == 0)
            return [];

        var rows = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Type, m.Title })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            m => m.Id,
            m => new RetrospectiveItemDto { Id = m.Id, MediaType = m.Type.ToString(), Name = m.Title ?? string.Empty });
    }

    private static RetrospectiveItemDto ArtistItem(ArtistPlays artist) =>
        new()
        {
            Id = artist.ArtistId,
            MediaType = nameof(MediaType.MusicArtist),
            Name = artist.Name,
            PlayCount = artist.Plays.Count,
            Hours = ToHours(artist.Plays.Sum(p => p.Seconds))
        };

    private static RetrospectiveItemDto SerieItem(SeriePlays serie) =>
        new()
        {
            Id = serie.SerieId,
            MediaType = nameof(MediaType.Serie),
            Name = serie.Name,
            PlayCount = serie.Plays.Count,
            Hours = ToHours(serie.Plays.Sum(p => p.Seconds))
        };

    private static RetrospectiveItemDto MovieItem(Guid movieId, string? title, int plays, double seconds) =>
        new()
        {
            Id = movieId,
            MediaType = nameof(MediaType.Movie),
            Name = title ?? string.Empty,
            PlayCount = plays,
            Hours = ToHours(seconds)
        };

    /// <summary>A rating on any scale as stars from 0.5 to 5, by halves. Null when the scale is unknown.</summary>
    private static double? ToStars(double value, double minimum, double maximum) =>
        maximum <= minimum
            ? null
            : Math.Clamp(RoundToHalf((value - minimum) / (maximum - minimum) * 5), 0.5, 5);

    private static double RoundToHalf(double stars) => Math.Round(stars * 2, MidpointRounding.AwayFromZero) / 2;

    private static double ToHours(double seconds) => Math.Round(seconds / 3600.0, 1);

    private sealed record PeriodRating(Guid MediaId, double Stars, DateTime At);

    private sealed record ArtistPlays(Guid ArtistId, string Name, IReadOnlyList<RetrospectivePlay> Plays);

    private sealed record SeriePlays(Guid SerieId, string Name, IReadOnlyList<RetrospectivePlay> Plays);

    private sealed record EpisodeInfo(Guid EpisodeId, Guid SerieId, string? SerieTitle, DateOnly? SerieReleaseDate);
}
