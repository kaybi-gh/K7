using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Stats;

public partial class WatchStats : IDisposable
{
    private const string FilterStorageKey = ListFilterKeys.MyStats;

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilterStorage { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "period")]
    public string? QueryPeriod { get; set; }

    [SupplyParameterFromQuery(Name = "mediaType")]
    public string? QueryMediaType { get; set; }

    [SupplyParameterFromQuery(Name = "type")]
    public string? QueryType { get; set; }

    [SupplyParameterFromQuery(Name = "tab")]
    public string? QueryTab { get; set; }

    [SupplyParameterFromQuery(Name = "from")]
    public string? QueryFrom { get; set; }

    [SupplyParameterFromQuery(Name = "to")]
    public string? QueryTo { get; set; }

    private WatchStatsDto? _stats;
    private bool _loading = true;
    private string _shownPeriod = "month";
    private string _shownMediaType = "";
    private int _loadVersion;
    private string _selectedPeriod = "month";
    private string _selectedMediaType = "";
    private Timer? _debounceTimer;
    private DateOnly _fromDate = DateOnly.FromDateTime(DateTime.Now.AddMonths(-1));
    private DateOnly _toDate = DateOnly.FromDateTime(DateTime.Now);
    private bool _pendingQuerySync;

    private List<ButtonGroupOption<string>> _periodOptions = [];
    private List<ButtonGroupOption<string>> _mediaTypeOptions = [];

    // The figures of the requests and the wishes follow the same custom period as the rest of the page.
    private DateTime? DiscoveryFrom => _selectedPeriod == "custom" ? _fromDate.ToDateTime(TimeOnly.MinValue) : null;
    private DateTime? DiscoveryTo => _selectedPeriod == "custom" ? _toDate.ToDateTime(TimeOnly.MaxValue) : null;

    protected override void OnInitialized()
    {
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
        K7HubClient.ProgressUpdated += OnProgressUpdated;

        if (PageFilterUrlSync.HasAnyQuery(Navigation, "period", "mediaType", "type", "tab", "from", "to"))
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
        _selectedMediaType = ResolveMediaTypeFromQuery();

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

    private string ResolveMediaTypeFromQuery()
    {
        var mediaType = QueryMediaType
            ?? PageFilterUrlSync.GetQueryValue(Navigation, "mediaType")
            ?? QueryType
            ?? PageFilterUrlSync.GetQueryValue(Navigation, "type");

        if (!string.IsNullOrEmpty(mediaType))
        {
            return mediaType;
        }

        var tab = QueryTab ?? PageFilterUrlSync.GetQueryValue(Navigation, "tab");
        return tab == "music" ? "MusicTrack" : "";
    }

    private void SyncFiltersToQuery() =>
        PageFilterUrlSync.SetQuery(Navigation, BuildFilterQuery());

    private Dictionary<string, string?> BuildFilterQuery() => new()
    {
        ["period"] = _selectedPeriod is "month" ? null : _selectedPeriod,
        ["mediaType"] = string.IsNullOrEmpty(_selectedMediaType) ? null : _selectedMediaType,
        ["type"] = null,
        ["tab"] = null,
        ["from"] = _selectedPeriod == "custom" ? _fromDate.ToString("yyyy-MM-dd") : null,
        ["to"] = _selectedPeriod == "custom" ? _toDate.ToString("yyyy-MM-dd") : null
    };

    private async Task<bool> LoadPersistedFiltersAsync()
    {
        try
        {
            var state = await PageFilterStorage.LoadAsync(FilterStorageKey, UiPageFilterJsonContext.Default.UserWatchStatsFilterState, CancellationToken.None);
            if (state is null)
            {
                return false;
            }

            _selectedMediaType = state.MediaType ?? "";
            _selectedPeriod = string.IsNullOrWhiteSpace(state.Period) ? "month" : state.Period;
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
                new UserWatchStatsFilterState(
                    _selectedMediaType,
                    _selectedPeriod,
                    _selectedPeriod == "custom" ? _fromDate.ToString("yyyy-MM-dd") : null,
                    _selectedPeriod == "custom" ? _toDate.ToString("yyyy-MM-dd") : null),
                    UiPageFilterJsonContext.Default.UserWatchStatsFilterState,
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

    private void OnProgressUpdated(Guid mediaId, double progress, bool isCompleted, MediaType mediaType)
    {
        if (!isCompleted) return;
        if (mediaType is MediaType.MusicTrack or MediaType.MusicAlbum or MediaType.MusicArtist)
            return;

        _debounceTimer?.Dispose();
        _debounceTimer = new Timer(async _ =>
        {
            await InvokeAsync(async () =>
            {
                await FetchStatsAsync();
                StateHasChanged();
            });
        }, null, 2000, Timeout.Infinite);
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
        // What is on screen stays there until the new figures come.
        var version = ++_loadVersion;
        var period = _selectedPeriod;
        var mediaType = _selectedMediaType;
        WatchStatsDto? stats;

        try
        {
            var mediaTypeParam = string.IsNullOrEmpty(mediaType) ? null : mediaType;
            DateTime? from = null;
            DateTime? to = null;

            if (period == "custom")
            {
                from = _fromDate.ToDateTime(TimeOnly.MinValue);
                to = _toDate.ToDateTime(TimeOnly.MaxValue);
            }

            stats = await K7ServerService.GetWatchStatsAsync(mediaTypeParam, period, from, to, RetrospectiveLinks.GetLocalTimeZoneId());
        }
        catch
        {
            stats = null;
        }

        // A slower answer to older filters must not replace a newer one.
        if (version != _loadVersion)
            return;

        _stats = stats;
        _shownPeriod = period;
        _shownMediaType = mediaType;
        _loading = false;
        StateHasChanged();
    }

    public void Dispose()
    {
        K7HubClient.ProgressUpdated -= OnProgressUpdated;
        _debounceTimer?.Dispose();
    }
}
