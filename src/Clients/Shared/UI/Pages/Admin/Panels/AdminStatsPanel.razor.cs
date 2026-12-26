using K7.Clients.Shared.UI.Serialization;
using ApexCharts;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminStatsPanel
{
    private const string FilterStorageKey = ListFilterKeys.AdminStats;

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilterStorage { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "period")]
    public string? QueryPeriod { get; set; }

    [SupplyParameterFromQuery(Name = "mediaType")]
    public string? QueryMediaType { get; set; }

    [SupplyParameterFromQuery(Name = "userId")]
    public string? QueryUserId { get; set; }

    [SupplyParameterFromQuery(Name = "from")]
    public string? QueryFrom { get; set; }

    [SupplyParameterFromQuery(Name = "to")]
    public string? QueryTo { get; set; }

    private WatchStatsDto? _stats;
    private bool _loading = true;
    private bool _isTv;
    private string _selectedPeriod = "month";
    private string _selectedMediaType = "";
    private Guid? _selectedUserId;
    private DateOnly _fromDate = DateOnly.FromDateTime(DateTime.Now.AddMonths(-1));
    private DateOnly _toDate = DateOnly.FromDateTime(DateTime.Now);
    private List<UserDto> _users = [];
    private bool _pendingQuerySync;

    private List<ChartDataPoint> _playsOverTimeData = [];
    private List<ChartDataPoint> _hourData = [];
    private List<ChartDataPoint> _dowData = [];
    private List<ChartDataPoint> _genreData = [];
    private List<ChartDataPoint> _deviceData = [];
    private List<ChartDataPoint> _decisionData = [];
    private List<ChartDataPoint> _resolutionData = [];

    private List<StatsRankRow> _hourRankRows = [];
    private List<StatsRankRow> _dowRankRows = [];
    private List<StatsRankRow> _genreRankRows = [];
    private List<StatsRankRow> _deviceRankRows = [];
    private List<StatsRankRow> _decisionRankRows = [];
    private List<StatsRankRow> _resolutionRankRows = [];
    private List<StatsRankRow> _audioLangRankRows = [];
    private List<StatsRankRow> _subtitleLangRankRows = [];
    private List<StatsRankRow> _transcodeRankRows = [];

    private readonly ApexChartOptions<ChartDataPoint> _areaChartOptions = CreateAreaChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _barChartOptionsHour = CreateBarChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _barChartOptionsDow = CreateBarChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _donutChartOptionsGenre = CreateDonutChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _donutChartOptionsDevice = CreateDonutChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _donutChartOptionsDecision = CreateDonutChartOptions();
    private readonly ApexChartOptions<ChartDataPoint> _donutChartOptionsResolution = CreateDonutChartOptions();

    private IReadOnlyList<ButtonGroupOption<string>> _periodOptions = [];
    private IReadOnlyList<ButtonGroupOption<string>> _mediaTypeOptions = [];

    private string TopItemsLabel => _selectedMediaType switch
    {
        "MusicTrack" => L["TopTracks"],
        "Movie" => L["TopMovies"],
        "SerieEpisode" => L["TopEpisodes"],
        _ => L["TopItems"]
    };

    private bool IsMusicOnly => _selectedMediaType == "MusicTrack";

    // The figures of the requests and the wishes follow the same custom period as the rest of the page.
    private DateTime? DiscoveryFrom => _selectedPeriod == "custom" ? _fromDate.ToDateTime(TimeOnly.MinValue) : null;
    private DateTime? DiscoveryTo => _selectedPeriod == "custom" ? _toDate.ToDateTime(TimeOnly.MaxValue) : null;
    private bool ShowMusicRankings => _selectedMediaType is "" or "MusicTrack";
    private bool ShowShowRankings => _selectedMediaType is "" or "SerieEpisode";

    protected override void OnInitialized()
    {
        _isTv = DeviceService.CachedDeviceType == DeviceType.TV;
        _periodOptions =
        [
            new("week", Label: L["WeekShort"]),
            new("month", Label: L["MonthShort"]),
            new("year", Label: L["YearShort"]),
            new("all", Label: L["AllTime"]),
            new("custom", Label: L["CustomShort"])
        ];
        _mediaTypeOptions =
        [
            new("", Label: L["All"]),
            new("MusicTrack", Label: L["Music"]),
            new("Movie", Label: L["Movies"]),
            new("SerieEpisode", Label: L["TVShows"])
        ];
    }

    protected override async Task OnInitializedAsync()
    {
        _isTv = await DeviceService.GetDeviceTypeAsync() == DeviceType.TV;

        try
        {
            _users = await UserAdminService.GetUsersAsync();
        }
        catch
        {
            _users = [];
        }

        if (PageFilterUrlSync.HasAnyQuery(Navigation, "period", "mediaType", "userId", "from", "to"))
        {
            ApplyFiltersFromQuery();
            await SaveFiltersToStorageAsync();
        }
        else if (await LoadPersistedFiltersAsync())
        {
            _pendingQuerySync = true;
        }

        await FetchStatsAsync();
    }

    protected override void OnAfterRender(bool firstRender) =>
        PageFilterUrlSync.SyncAfterRender(Navigation, firstRender, ref _pendingQuerySync, BuildFilterQuery());

    private void ApplyFiltersFromQuery()
    {
        _selectedPeriod = QueryPeriod ?? PageFilterUrlSync.GetQueryValue(Navigation, "period") ?? "month";
        _selectedMediaType = QueryMediaType ?? PageFilterUrlSync.GetQueryValue(Navigation, "mediaType") ?? "";

        var userIdValue = QueryUserId ?? PageFilterUrlSync.GetQueryValue(Navigation, "userId");
        Guid? userId = Guid.TryParse(userIdValue, out var parsedUserId) ? parsedUserId : null;
        if (userId.HasValue && _users.Count > 0 && _users.All(u => u.Id != userId.Value))
        {
            userId = null;
        }

        _selectedUserId = userId;

        var from = QueryFrom ?? PageFilterUrlSync.GetQueryValue(Navigation, "from");
        var to = QueryTo ?? PageFilterUrlSync.GetQueryValue(Navigation, "to");
        if (DateOnly.TryParse(from, out var fromDate))
        {
            _fromDate = fromDate;
        }

        if (DateOnly.TryParse(to, out var toDate))
        {
            _toDate = toDate;
        }
    }

    private void SyncFiltersToQuery() =>
        PageFilterUrlSync.SetQuery(Navigation, BuildFilterQuery());

    private Dictionary<string, string?> BuildFilterQuery() => new()
    {
        ["period"] = _selectedPeriod is "month" ? null : _selectedPeriod,
        ["mediaType"] = string.IsNullOrEmpty(_selectedMediaType) ? null : _selectedMediaType,
        ["userId"] = _selectedUserId?.ToString(),
        ["from"] = _selectedPeriod == "custom" ? _fromDate.ToString("yyyy-MM-dd") : null,
        ["to"] = _selectedPeriod == "custom" ? _toDate.ToString("yyyy-MM-dd") : null
    };

    private async Task<bool> LoadPersistedFiltersAsync()
    {
        try
        {
            var state = await PageFilterStorage.LoadAsync(FilterStorageKey, UiPageFilterJsonContext.Default.AdminWatchStatsFilterState, CancellationToken.None);
            if (state is null)
            {
                return false;
            }

            _selectedMediaType = state.MediaType ?? "";
            _selectedPeriod = string.IsNullOrWhiteSpace(state.Period) ? "month" : state.Period;
            _selectedUserId = state.UserId;
            if (_selectedUserId.HasValue && _users.Count > 0 && _users.All(u => u.Id != _selectedUserId.Value))
            {
                _selectedUserId = null;
            }

            if (DateOnly.TryParse(state.From, out var from))
            {
                _fromDate = from;
            }

            if (DateOnly.TryParse(state.To, out var to))
            {
                _toDate = to;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task SaveFiltersToStorageAsync()
    {
        try
        {
            await PageFilterStorage.SaveAsync(
                FilterStorageKey,
                new AdminWatchStatsFilterState(
                    _selectedUserId,
                    _selectedMediaType,
                    _selectedPeriod,
                    _selectedPeriod == "custom" ? _fromDate.ToString("yyyy-MM-dd") : null,
                    _selectedPeriod == "custom" ? _toDate.ToString("yyyy-MM-dd") : null),
                    UiPageFilterJsonContext.Default.AdminWatchStatsFilterState,
                CancellationToken.None);
        }
        catch
        {
            // Non-critical
        }
    }

    private async Task PersistFiltersAsync()
    {
        await SaveFiltersToStorageAsync();
        SyncFiltersToQuery();
    }

    private async Task OnUserChanged(Guid? userId)
    {
        _selectedUserId = userId;
        await PersistFiltersAsync();
        await FetchStatsAsync();
    }

    private async Task OnPeriodChanged(string period)
    {
        _selectedPeriod = period ?? "month";
        await PersistFiltersAsync();
        if (_selectedPeriod != "custom")
        {
            await FetchStatsAsync();
        }
    }

    private async Task OnMediaTypeChanged(string mediaType)
    {
        _selectedMediaType = mediaType ?? "";
        await PersistFiltersAsync();
        await FetchStatsAsync();
    }

    private async Task OnDateRangeChanged((DateOnly? From, DateOnly? To) range)
    {
        if (range.From is not null) _fromDate = range.From.Value;
        if (range.To is not null) _toDate = range.To.Value;
        await PersistFiltersAsync();
        await FetchStatsAsync();
    }

    private async Task FetchStatsAsync()
    {
        _loading = true;
        StateHasChanged();

        try
        {
            var mediaTypeParam = string.IsNullOrEmpty(_selectedMediaType) ? null : _selectedMediaType;
            DateTime? from = null;
            DateTime? to = null;

            if (_selectedPeriod == "custom")
            {
                from = _fromDate.ToDateTime(TimeOnly.MinValue);
                to = _toDate.ToDateTime(TimeOnly.MaxValue);
            }

            _stats = await K7ServerService.GetAdminWatchStatsAsync(mediaTypeParam, _selectedPeriod, _selectedUserId, from, to);
            BuildChartData();
        }
        catch
        {
            _stats = null;
        }

        _loading = false;
        StateHasChanged();
    }

    private void BuildChartData()
    {
        if (_stats is null) return;

        _playsOverTimeData = _isTv
            ? []
            : _stats.PlaysOverTime
                .Select(p => new ChartDataPoint(p.Date.ToString("MM/dd"), p.Count))
                .ToList();

        _hourData = _stats.PlaysByHourOfDay
            .Select(p => new ChartDataPoint($"{p.Hour}h", p.Count))
            .ToList();

        _dowData = _stats.PlaysByDayOfWeek
            .Select(p => new ChartDataPoint(p.Name[..3], p.Count))
            .ToList();

        _genreData = _stats.TopGenres
            .Take(8)
            .Select(g => new ChartDataPoint(g.Genre, g.PlayCount))
            .ToList();

        _deviceData = _stats.TopDevices
            .Take(6)
            .Select(d => new ChartDataPoint(d.Name, d.PlayCount))
            .ToList();

        if (_stats.PlaybackDetails is { } pd)
        {
            _decisionData = pd.PlaybackDecisions
                .Select(d => new ChartDataPoint(d.Label, d.Count))
                .ToList();

            _resolutionData = pd.TopResolutions
                .Select(r => new ChartDataPoint(r.Label, r.Count))
                .ToList();

            _audioLangRankRows = pd.TopAudioLanguages
                .Select(l => ToLanguageRankRow(l.Label, l.Count))
                .ToList();
            _subtitleLangRankRows = pd.TopSubtitleLanguages
                .Select(l => ToLanguageRankRow(l.Label, l.Count))
                .ToList();
            _transcodeRankRows = pd.TopTranscodeReasons
                .Select(r => new StatsRankRow(r.Label, r.Count.ToString()))
                .ToList();
        }
        else
        {
            _decisionData = [];
            _resolutionData = [];
            _audioLangRankRows = [];
            _subtitleLangRankRows = [];
            _transcodeRankRows = [];
        }

        _hourRankRows = _hourData
            .Where(d => d.Value > 0)
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
        _dowRankRows = _dowData
            .Where(d => d.Value > 0)
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
        _genreRankRows = _genreData
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
        _deviceRankRows = _deviceData
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
        _decisionRankRows = _decisionData
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
        _resolutionRankRows = _resolutionData
            .Select(d => new StatsRankRow(d.Label, d.Value.ToString("0")))
            .ToList();
    }

    private static bool HasNonZeroData(List<ChartDataPoint> data) =>
        data.Count > 0 && data.Any(d => d.Value > 0);

    private static ApexChartOptions<ChartDataPoint> CreateAreaChartOptions() => new()
    {
        Chart = new Chart
        {
            Background = "transparent",
            Toolbar = new Toolbar { Show = false },
            Sparkline = new ChartSparkline { Enabled = false }
        },
        Stroke = new Stroke { Curve = Curve.Smooth, Width = 2 },
        Fill = new Fill { Opacity = new Opacity(0.2) },
        DataLabels = new DataLabels { Enabled = false },
        Xaxis = new XAxis { Labels = new XAxisLabels { RotateAlways = false } },
        Grid = new Grid { Show = false },
        Theme = new Theme { Mode = Mode.Dark }
    };

    private static ApexChartOptions<ChartDataPoint> CreateBarChartOptions() => new()
    {
        Chart = new Chart
        {
            Background = "transparent",
            Toolbar = new Toolbar { Show = false }
        },
        PlotOptions = new PlotOptions
        {
            Bar = new PlotOptionsBar { BorderRadius = 3, ColumnWidth = "60%" }
        },
        DataLabels = new DataLabels { Enabled = false },
        Grid = new Grid { Show = false },
        Yaxis = [new YAxis { Min = 0 }],
        Theme = new Theme { Mode = Mode.Dark }
    };

    private static ApexChartOptions<ChartDataPoint> CreateDonutChartOptions() => new()
    {
        Chart = new Chart
        {
            Background = "transparent"
        },
        DataLabels = new DataLabels { Enabled = false },
        Legend = new Legend { Position = LegendPosition.Bottom },
        Theme = new Theme { Mode = Mode.Dark }
    };

    private static StatsRankRow ToLanguageRankRow(string code, int count) =>
        new(
            SupportedLanguages.FormatSelectLabel(code),
            count.ToString(),
            SupportedLanguages.FindByCode(code)?.CountryCode);

    private string? GetUserLabel(UserDto user) =>
        SystemUserLabel.ForUser(user, S) ?? user.DisplayName ?? user.UserName ?? user.Email;

    private string? GetUserLabel(Guid? userId) =>
        _users.FirstOrDefault(u => u.Id == userId) is { } user ? GetUserLabel(user) : null;
}
