using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The people, studios, networks and decades behind the movies and series of a stats period.
/// Each table hides when it is empty, the whole block when they all are.
/// </summary>
public partial class StatsCreditRankings
{
    [Inject] private ILibraryService LibraryService { get; set; } = default!;

    [Parameter, EditorRequired] public WatchStatsDto Stats { get; set; } = default!;

    private WatchStatsDto? _builtFor;
    private bool _groupsLoaded;
    private Guid? _studioGroupId;
    private Guid? _networkGroupId;
    private bool _hasRows;
    private List<StatsRankRow> _directors = [];
    private List<StatsRankRow> _actors = [];
    private List<StatsRankRow> _studios = [];
    private List<StatsRankRow> _networks = [];
    private List<StatsRankRow> _decades = [];

    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(_builtFor, Stats))
            return;

        _builtFor = Stats;
        if (Stats.TopStudios.Count > 0 || Stats.TopNetworks.Count > 0)
            await LoadBrowseGroupsAsync();

        _directors = Stats.TopDirectors.Select(s => ToRow(s, PersonHref(s))).ToList();
        _actors = Stats.TopActors.Select(s => ToRow(s, PersonHref(s))).ToList();
        _studios = Stats.TopStudios
            .Select(s => ToRow(s, _studioGroupId is { } id ? LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(id, studio: s.Name) : null))
            .ToList();
        _networks = Stats.TopNetworks
            .Select(s => ToRow(s, _networkGroupId is { } id ? LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(id, network: s.Name) : null))
            .ToList();
        _decades = Stats.TopDecades
            .Select(s => ToRow(s with { Name = string.Format(L["Decade"], s.Name) }, null))
            .ToList();

        _hasRows = _directors.Count + _actors.Count + _studios.Count + _networks.Count + _decades.Count > 0;
    }

    /// <summary>
    /// A studio or a network is browsed inside a library group: studios in the first movie
    /// group (series when there is none), networks in the first series group.
    /// </summary>
    private async Task LoadBrowseGroupsAsync()
    {
        if (_groupsLoaded)
            return;

        _groupsLoaded = true;
        try
        {
            var groups = await LibraryService.GetLibraryGroupsAsync();
            _networkGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Serie)?.Id;
            _studioGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Movie)?.Id ?? _networkGroupId;
        }
        catch
        {
            // Without the groups, studios and networks simply show without a link.
        }
    }

    private static string? PersonHref(TitleCountStatDto stat) =>
        stat.Id is { } id ? $"/persons/{id}" : null;

    private StatsRankRow ToRow(TitleCountStatDto stat, string? href) =>
        new(
            stat.Name,
            string.Format(L[stat.TitleCount == 1 ? "OneTitleAndHours" : "TitlesAndHours"], stat.TitleCount, stat.WatchTimeHours.ToString("0.#")),
            Href: href);
}
