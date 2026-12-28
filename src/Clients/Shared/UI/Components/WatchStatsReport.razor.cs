using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The statistics of a period: the time spent, the period step by step, then blocks that depend
/// on what is looked at. "All" is what is common to every type, each type has its own details.
/// The same report serves an account and the administration.
/// </summary>
public partial class WatchStatsReport
{
    private const int MinutesPerHour = 60;

    // Past that, the minutes of a total say nothing.
    private const int MaxMinutesWithDetail = 100 * MinutesPerHour;

    private WatchStatsDto? _builtFor;
    private bool _groupsLoaded;
    private Guid? _studioGroupId;
    private Guid? _networkGroupId;
    private int _minutes;
    private string? _trend;
    private bool _trendUp;
    private string _summary = "";
    private string _timelineLabel = "";
    private IReadOnlyList<ChartBar> _timeline = [];
    private List<Pair> _pairs = [];

    [Inject] private ILibraryService LibraryService { get; set; } = default!;

    [Parameter, EditorRequired] public WatchStatsDto Stats { get; set; } = default!;

    /// <summary>Type looked at: MusicTrack, Movie, SerieEpisode, or empty for all.</summary>
    [Parameter] public string MediaType { get; set; } = "";

    /// <summary>week, month, year, all or custom.</summary>
    [Parameter] public string Period { get; set; } = "month";

    /// <summary>Bounds of a custom period.</summary>
    [Parameter] public DateOnly? From { get; set; }

    [Parameter] public DateOnly? To { get; set; }

    /// <summary>Speaks of the server instead of the reader.</summary>
    [Parameter] public bool Admin { get; set; }

    /// <summary>With <see cref="Admin"/>: the accounts, for their names and pictures.</summary>
    [Parameter] public IReadOnlyList<UserDto> Users { get; set; } = [];

    private string TotalCaption => MediaType switch
    {
        "MusicTrack" => L["CaptionMusic"],
        "Movie" => L["CaptionMovies"],
        "SerieEpisode" => L["CaptionShows"],
        _ => Admin ? L["CaptionServer"] : L["CaptionAll"]
    };

    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(_builtFor, Stats))
            return;

        _builtFor = Stats;
        Build();

        // The links of the studios and of the networks come after: the page does not wait for them.
        if (!_groupsLoaded && MediaType is "Movie" or "SerieEpisode" && Stats.TopStudios.Count + Stats.TopNetworks.Count > 0)
        {
            await LoadBrowseGroupsAsync();
            Build();
        }
    }

    private void Build()
    {
        // A server that does not send the minutes yet sends tenths of an hour.
        _minutes = Stats.TotalWatchTimeMinutes > 0
            ? Stats.TotalWatchTimeMinutes
            : (int)Math.Round(Stats.TotalWatchTimeHours * MinutesPerHour);

        BuildTrend();
        _summary = BuildSummary();
        BuildTimeline();

        _pairs = [];
        if (Stats.TotalPlays == 0)
        {
            // Skipped tracks are not plays: a period can hold nothing else.
            AddPair([Skipped()], []);
            return;
        }

        switch (MediaType)
        {
            case "MusicTrack":
                AddPair(
                    [Covers("Artists", Stats.TopArtists, StatsCoverShape.Round, nameof(Server.Domain.Enums.MediaType.MusicArtist))],
                    [Covers("Albums", Stats.TopAlbums, StatsCoverShape.Square, nameof(Server.Domain.Enums.MediaType.MusicAlbum))]);
                AddPair([Top("Tracks", Stats.TopItems)], [Genres(), Skipped()]);
                break;
            case "Movie":
                AddPair(
                    [Covers("Movies", Stats.TopItems, StatsCoverShape.Poster, nameof(Server.Domain.Enums.MediaType.Movie))],
                    [Credits("Directors", Stats.TopDirectors), Decades()]);
                AddPair([People("Actors", Stats.TopActors)], [Genres(), Languages("AudioLanguages", Stats.PlaybackDetails?.TopAudioLanguages), Languages("SubtitleLanguages", Stats.PlaybackDetails?.TopSubtitleLanguages)]);
                AddPair([Studios()], [Decisions(), Resolutions()]);
                break;
            case "SerieEpisode":
                AddPair(
                    [Covers("Shows", Stats.TopShows, StatsCoverShape.Poster, nameof(Server.Domain.Enums.MediaType.Serie))],
                    [Progress(), Networks(), Genres()]);
                AddPair(
                    [Top("Episodes", Stats.TopItems)],
                    [Credits("Creators", Stats.TopDirectors), Languages("AudioLanguages", Stats.PlaybackDetails?.TopAudioLanguages), Languages("SubtitleLanguages", Stats.PlaybackDetails?.TopSubtitleLanguages)]);
                AddPair([People("Actors", Stats.TopActors)], [Decisions(), Resolutions(), Decades()]);
                break;
            default:
                AddPair(
                    [Stats.TopUsers.Count > 0 ? People() : null, Top("MostPlayed", Stats.TopItems, L["AllTypes"], rows: Stats.TopUsers.Count > 0 ? 5 : 8)],
                    [Types(), Devices(), Decisions(), Admin ? Reasons() : null]);
                AddPair([Hours()], [Weekdays()]);
                break;
        }
    }

    private void AddPair(IEnumerable<RenderFragment?> left, IEnumerable<RenderFragment?> right)
    {
        var filledLeft = left.OfType<RenderFragment>().ToList();
        var filledRight = right.OfType<RenderFragment>().ToList();
        if (filledLeft.Count > 0)
            _pairs.Add(new Pair(filledLeft, filledRight));
        else if (filledRight.Count > 0)
            _pairs.Add(new Pair(filledRight, []));
    }

    private void BuildTrend()
    {
        _trend = null;
        if (Stats.PreviousWatchTimeMinutes is not { } previous || previous == _minutes)
            return;

        var before = Period switch
        {
            "week" => L["BeforeWeek"],
            "month" => L["BeforeMonth"],
            "year" => L["BeforeYear"],
            _ => L["BeforePeriod"]
        };
        _trendUp = _minutes > previous;
        _trend = string.Format(L[_trendUp ? "TrendMore" : "TrendLess"], FormatMinutes(Math.Abs(_minutes - previous)), before);
    }

    private string BuildSummary()
    {
        IEnumerable<string> parts = MediaType switch
        {
            "MusicTrack" => [Plays(), Count("Track", Stats.UniqueItemsPlayed), Count("Artist", Stats.UniqueArtistsPlayed)],
            "Movie" => [Plays(), Count("Movie", Stats.UniqueItemsPlayed)],
            "SerieEpisode" => [Count("Episode", Stats.UniqueItemsPlayed), Count("Show", Stats.UniqueShowsPlayed)],
            _ => [Plays(), Count("Title", Stats.UniqueItemsPlayed)]
        };

        return string.Join(", ", parts.Where(p => p.Length > 0));
    }

    private string PlaysText(double count) => count > 0 ? Count("Play", (int)count) : L["NoPlay"];

    /// <summary>A type keeps its colour from one period to the next, whatever its rank.</summary>
    private static int? TypeTone(string mediaType) => mediaType switch
    {
        "MusicTrack" => 1,
        "Movie" => 2,
        "SerieEpisode" => 3,
        _ => null
    };

    private string Plays() => Count("Play", Stats.TotalPlays);

    private string Count(string noun, int count) =>
        count == 0 ? "" : string.Format(L[count == 1 ? $"One{noun}" : $"Many{noun}"], count.ToString("N0", CultureInfo.CurrentCulture));

    private void BuildTimeline()
    {
        var buckets = StatsTimeline.Build(Stats.PlaysOverTime, Period, DateOnly.FromDateTime(DateTime.Now), From, To);
        var severalYears = buckets.Count > 0 && buckets[0].Start.Year != buckets[^1].Start.Year && buckets.Count > 13;
        var hasMinutes = buckets.Any(b => b.Minutes > 0);

        _timeline = buckets
            .Select(b => new ChartBar(
                b.Label(severalYears),
                hasMinutes ? b.Minutes : b.Plays,
                b.Plays == 0
                    ? L["NoPlay"]
                    : hasMinutes
                        ? $"{FormatMinutes((int)Math.Ceiling(b.Minutes))}, {Count("Play", b.Plays)}"
                        : Count("Play", b.Plays),
                b.FullLabel))
            .ToList();
        _timelineLabel = _timeline.MaxBy(b => b.Value) is { } longest
            ? string.Format(L["TimelineLabel"], $"{longest.Caption}, {longest.Text}")
            : "";
    }

    private RenderFragment? Top(string titleKey, IReadOnlyList<TopItemDto> items, string? note = null, int rows = 10) =>
        items.Count == 0 ? null : TopSection(L[titleKey], items, note, rows);

    private RenderFragment? Skipped() =>
        Stats.TopSkippedItems.Count == 0 || MediaType is "Movie" or "SerieEpisode"
            ? null
            : TopSection(L["Skipped"], Stats.TopSkippedItems, L["SkippedNote"], rows: 5);

    private RenderFragment? Covers(string titleKey, IReadOnlyList<TopItemDto> items, StatsCoverShape shape, string mediaType) =>
        items.Count == 0
            ? null
            : CoverSection(
                L[titleKey],
                items.Select(i => new StatsCover(
                    i.Title ?? i.Name,
                    Count("Play", i.PlayCount),
                    i.ImageUrl,
                    StatsMediaNavigation.GetHref(i with { MediaType = mediaType }))).ToList(),
                shape);

    private RenderFragment? People(string titleKey, IReadOnlyList<TitleCountStatDto> people) =>
        people.Count == 0
            ? null
            : CoverSection(
                L[titleKey],
                people.Select(p => new StatsCover(p.Name, TitleCount(p), p.ImageUrl, PersonHref(p))).ToList(),
                StatsCoverShape.Round);

    private RenderFragment People() => BarSection(L["People"], Stats.TopUsers.Select(ToUserRow).ToList());

    private RenderFragment? Credits(string titleKey, IReadOnlyList<TitleCountStatDto> credits, Func<TitleCountStatDto, string?>? href = null) =>
        credits.Count == 0
            ? null
            : BarSection(
                L[titleKey],
                credits.Select(c => new StatsBarRow(c.Name, c.TitleCount, TitleCount(c), (href ?? PersonHref)(c))).ToList());

    private RenderFragment? Studios() => Credits(
        "Studios",
        Stats.TopStudios,
        s => _studioGroupId is { } id ? LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(id, studio: s.Name) : null);

    // A serie without a network still has the studio behind it.
    private RenderFragment? Networks() => Stats.TopNetworks.Count == 0
        ? Studios()
        : Credits(
            "Networks",
            Stats.TopNetworks,
            s => _networkGroupId is { } id ? LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(id, network: s.Name) : null);

    private RenderFragment? Decades() => Credits(
        "Decades",
        Stats.TopDecades.Select(d => d with { Name = string.Format(L["Decade"], d.Name) }).ToList(),
        _ => null);

    private RenderFragment? Progress()
    {
        var rows = Stats.TopShows
            .Where(s => s is { EpisodeCount: > 0, WatchedEpisodes: not null })
            .Select(s => new StatsBarRow(
                s.Title ?? s.Name,
                100d * s.WatchedEpisodes!.Value / s.EpisodeCount!.Value,
                string.Format(L["ProgressText"], s.WatchedEpisodes, s.EpisodeCount),
                StatsMediaNavigation.GetHref(s with { MediaType = nameof(Server.Domain.Enums.MediaType.Serie) })))
            .ToList();

        return rows.Count == 0 ? null : BarSection(L[Admin ? "ProgressServer" : "Progress"], rows, max: 100);
    }

    private RenderFragment? Genres() => Shares(L["Genres"], Stats.TopGenres.Select(g => new ShareItem(g.Genre, g.PlayCount)));

    private RenderFragment? Devices() => Shares(L["Devices"], Stats.TopDevices.Select(d => new ShareItem(d.Name, d.PlayCount)));

    private RenderFragment? Types() => Shares(
        L[Admin ? "TypesServer" : "Types"],
        Stats.PlaysByMediaType.Select(t => new ShareItem(L[$"Type{t.MediaType}"], t.PlayCount, Tone: TypeTone(t.MediaType))));

    private RenderFragment? Languages(string titleKey, IReadOnlyList<LabelCountDto>? languages) => Shares(
        L[titleKey],
        (languages ?? []).Select(l => new ShareItem(
            SupportedLanguages.FormatSelectLabel(l.Label),
            l.Count,
            SupportedLanguages.FindByCode(l.Label)?.CountryCode)));

    private RenderFragment? Resolutions() => Shares(
        L["Resolutions"],
        (Stats.PlaybackDetails?.TopResolutions ?? []).Select(r => new ShareItem(r.Label, r.Count)));

    private RenderFragment? Decisions()
    {
        var decisions = Stats.PlaybackDetails?.PlaybackDecisions ?? [];
        var total = decisions.Sum(d => d.Count);
        if (total == 0)
            return null;

        var converted = decisions.Where(d => d.Label == "Transcode").Sum(d => d.Count);
        return Shares(
            L["Playback"],
            decisions.Select(d => new ShareItem(Translate("Decision", d.Label), d.Count)),
            string.Format(L["NotConverted"], ((total - converted) / (double)total).ToString("P0", CultureInfo.CurrentCulture)));
    }

    private RenderFragment? Reasons() => Shares(
        L["Reasons"],
        (Stats.PlaybackDetails?.TopTranscodeReasons ?? []).Select(r => new ShareItem(Translate("Reason", r.Label), r.Count)));

    private RenderFragment? Shares(string title, IEnumerable<ShareItem> items, string? note = null)
    {
        var filled = items.Where(i => i.Value > 0).ToList();
        return filled.Count == 0 ? null : ShareSection(title, filled, note);
    }

    private RenderFragment? Hours()
    {
        var hours = Stats.PlaysByHourOfDay.OrderBy(h => h.Hour).ToList();
        if (hours.All(h => h.Count == 0))
            return null;

        return ChartSection(
            L[Admin ? "HoursServer" : "Hours"],
            hours.Select(h => new ChartBar(HourLabel(h.Hour), h.Count, PlaysText(h.Count))).ToList(),
            string.Format(L["MostlyAt"], HourLabel(hours.MaxBy(h => h.Count)!.Hour)),
            labelEachBar: false);
    }

    private RenderFragment? Weekdays()
    {
        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        var first = (int)format.FirstDayOfWeek;
        var days = Stats.PlaysByDayOfWeek.OrderBy(d => (d.Day - first + 7) % 7).ToList();
        if (days.All(d => d.Count == 0))
            return null;

        return ChartSection(
            L[Admin ? "DaysServer" : "Days"],
            days.Select(d => new ChartBar(StatsAxisLabels.Weekday(d.Day), d.Count, PlaysText(d.Count), format.GetDayName((DayOfWeek)d.Day))).ToList(),
            string.Format(L["MostlyOn"], format.GetDayName((DayOfWeek)days.MaxBy(d => d.Count)!.Day)),
            labelEachBar: true);
    }

    private StatsBarRow ToUserRow(UserStatDto stat)
    {
        var user = Users.FirstOrDefault(u => u.Id == stat.UserId);
        return new StatsBarRow(
            user?.DisplayName ?? user?.UserName ?? stat.Name ?? L["UnknownUser"],
            stat.WatchTimeMinutes,
            $"{FormatMinutes(stat.WatchTimeMinutes)}, {Count("Play", stat.PlayCount)}",
            Href: Admin && (user is not null || stat.Name is not null) ? HistoryHref(stat.UserId) : null,
            UserId: stat.UserId,
            ImageUrl: user?.AvatarUrl);
    }

    /// <summary>The plays behind the figures: the history of an account, over the same period.</summary>
    private string HistoryHref(Guid userId)
    {
        var href = $"/admin/playback-history?userId={userId}";
        if (!string.IsNullOrEmpty(Period) && Period != "all")
            href += $"&period={Period}";
        return Period == "custom" ? $"{href}&from={From:yyyy-MM-dd}&to={To:yyyy-MM-dd}" : href;
    }

    private string TitleCount(TitleCountStatDto stat) =>
        Count(MediaType == "SerieEpisode" ? "Show" : "Movie", stat.TitleCount);

    private static string? PersonHref(TitleCountStatDto stat) => stat.Id is { } id ? $"/persons/{id}" : null;

    private string HourLabel(int hour) => string.Format(L["Hour"], hour);

    /// <summary>A label sent by the server, in the language of the app when it is a known one.</summary>
    private string Translate(string prefix, string label)
    {
        var text = L[prefix + label.Replace(" ", "").Replace("-", "")];
        return text.ResourceNotFound ? label : text.Value;
    }

    private string FormatMinutes(int minutes)
    {
        var hours = minutes / MinutesPerHour;
        if (hours == 0)
            return string.Format(L["Minutes"], minutes);

        return minutes >= MaxMinutesWithDetail || minutes % MinutesPerHour == 0
            ? string.Format(L["HoursOnly"], hours.ToString("N0", CultureInfo.CurrentCulture))
            : string.Format(L["HoursMinutes"], hours, (minutes % MinutesPerHour).ToString("00", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A studio or a network is browsed inside a library group: studios in the first movie
    /// group (series when there is none), networks in the first series group.
    /// </summary>
    private async Task LoadBrowseGroupsAsync()
    {
        _groupsLoaded = true;
        try
        {
            var groups = await LibraryService.GetLibraryGroupsAsync();
            _networkGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Serie)?.Id;
            var movieGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Movie)?.Id;
            _studioGroupId = movieGroupId ?? _networkGroupId;
        }
        catch
        {
            // Without the groups, studios and networks simply show without a link.
        }
    }

    private sealed record Pair(IReadOnlyList<RenderFragment> Left, IReadOnlyList<RenderFragment> Right);
}
