using System.Globalization;
using ApexCharts;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class DiscoveryStatsSection : IDisposable
{
    private const int HoursPerDay = 24;

    private readonly CancellationTokenSource _disposal = new();
    private readonly ApexChartOptions<ChartDataPoint> _areaChartOptions = CreateAreaChartOptions();
    private DiscoveryStatsDto? _stats;
    private List<ChartDataPoint> _timeline = [];
    private List<StatsRankRow> _statusRows = [];
    private List<StatsRankRow> _typeRows = [];
    private List<StatsRankRow> _handlingRows = [];
    private List<StatsRankRow> _requesterRows = [];
    private List<StatsRankRow> _wantedRows = [];
    private string? _loadedKey;
    private int _loadVersion;

    [Inject] private IServerInfoService ServerInfoService { get; set; } = default!;

    /// <summary>Figures of the whole server (or of <see cref="UserId"/>), with the blocks only an administrator reads.</summary>
    [Parameter] public bool Admin { get; set; }

    /// <summary>Same values as the playback figures: week, month, year, all or custom.</summary>
    [Parameter] public string Period { get; set; } = "month";

    /// <summary>With <see cref="Admin"/>: one account instead of the whole server.</summary>
    [Parameter] public Guid? UserId { get; set; }

    /// <summary>Bounds of a custom period.</summary>
    [Parameter] public DateTime? From { get; set; }

    [Parameter] public DateTime? To { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{Admin}|{Period}|{UserId}|{From:O}|{To:O}");
        if (key == _loadedKey)
            return;

        _loadedKey = key;
        var version = ++_loadVersion;

        DiscoveryStatsDto? stats;
        try
        {
            stats = Admin
                ? await ServerInfoService.GetAdminDiscoveryStatsAsync(Period, UserId, From, To, _disposal.Token)
                : await ServerInfoService.GetDiscoveryStatsAsync(Period, From, To, _disposal.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // The page keeps its playback figures: this block is left out.
            stats = null;
        }

        // A slower answer to an older period must not replace a newer one.
        if (version != _loadVersion)
            return;

        _stats = stats;
        BuildRows();
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
    }

    private void BuildRows()
    {
        if (_stats is not { } stats)
            return;

        var byMonth = stats.RequestsOverTime.Count > 1
            && stats.RequestsOverTime[1].Date.DayNumber - stats.RequestsOverTime[0].Date.DayNumber > 1;
        _timeline = stats.RequestsOverTime
            .Select(p => new ChartDataPoint(byMonth ? p.Date.ToString("MM/yyyy", CultureInfo.InvariantCulture) : StatsAxisLabels.Day(p.Date), p.Count))
            .ToList();

        _statusRows = stats.RequestsByStatus
            .Select(s => new StatsRankRow(StatusL[$"Status{s.Status}"], Count(s.Count)))
            .ToList();

        _typeRows = new[]
            {
                (Label: L["Movies"].Value, Count: stats.MovieRequests),
                (Label: L["Series"].Value, Count: stats.SerieRequests),
                (Label: L["Albums"].Value, Count: stats.AlbumRequests),
                (Label: L["Artists"].Value, Count: stats.ArtistRequests)
            }
            .Where(t => t.Count > 0)
            .OrderByDescending(t => t.Count)
            .Select(t => new StatsRankRow(t.Label, Count(t.Count)))
            .ToList();

        _handlingRows = new[] { (Label: L["HandledAutomatically"].Value, Count: stats.AutomaticRequests), (Label: L["HandledByHand"].Value, Count: stats.ManualRequests) }
            .Where(t => t.Count > 0)
            .OrderByDescending(t => t.Count)
            .Select(t => new StatsRankRow(t.Label, Count(t.Count)))
            .ToList();

        _requesterRows = stats.TopRequesters
            .Select(r => new StatsRankRow(string.IsNullOrWhiteSpace(r.Name) ? L["UnknownUser"] : r.Name, Count(r.Count)))
            .ToList();

        _wantedRows = stats.MostWanted
            .Select(t => new StatsRankRow(
                t.ReleaseYear is { } year ? $"{t.Title} ({year.ToString(CultureInfo.InvariantCulture)})" : t.Title,
                Count(t.UserCount),
                Href: ExternalTitleRoutes.Href(t.MediaType, t.ExternalId)))
            .ToList();
    }

    private string FormatDelay(double hours) => hours >= HoursPerDay
        ? string.Format(CultureInfo.CurrentCulture, L["DelayDays"], Math.Round(hours / HoursPerDay, 1))
        : string.Format(CultureInfo.CurrentCulture, L["DelayHours"], Math.Round(hours, 1));

    private static string Count(int count) => count.ToString(CultureInfo.CurrentCulture);

    // Same look as the plays over time of the page around.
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
}
