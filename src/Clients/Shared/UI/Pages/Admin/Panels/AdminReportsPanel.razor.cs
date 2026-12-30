using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminReportsPanel
{
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver Saver { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private IPageFilterStorage FilterStorage { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private PagedListLoader<ClientDiagnosticReportListItemDto>? _loader;
    private ClientDiagnosticReportFiltersDto? _choices;
    private AdminReportsFilterState _filters = new();
    private string _searchText = "";
    private int _totalCount;
    private bool _loading = true;
    private bool _loadFailed;
    private bool _busy;

    private bool HasActiveFilter => _filters with { Sort = default } != new AdminReportsFilterState();

    protected override async Task OnInitializedAsync()
    {
        // The filters of a link win over the remembered ones, and do not replace them.
        var linked = FromQuery();
        _filters = linked ?? await LoadFiltersAsync() ?? new();
        _searchText = _filters.Search ?? "";
        await Task.WhenAll(ReloadAsync(), LoadChoicesAsync());
        if (linked is null)
            SyncQuery();
    }

    private async Task ReloadAsync()
    {
        var request = new ClientDiagnosticReportsPageRequest
        {
            UserId = _filters.UserId,
            DeviceId = _filters.DeviceId,
            Platform = _filters.Platform,
            Search = _filters.Search,
            Sort = _filters.Sort
        };
        var loader = new PagedListLoader<ClientDiagnosticReportListItemDto>(
            async (number, size) => await Diagnostics.GetDiagnosticReportsPageAsync(request, number, size),
            report => report.Id.ToString("N"),
            reports => Task.FromResult(DiagnosticReportListFilter.Apply(reports, request)));
        _loader = loader;
        _loading = true;
        _loadFailed = false;
        try
        {
            await loader.GetRangeAsync(0, PagedListLoader<ClientDiagnosticReportListItemDto>.PageSize);
        }
        catch
        {
            if (loader == _loader)
                _loadFailed = true;
        }

        // Another filter was picked meanwhile: its own answer is the one to show.
        if (loader != _loader)
            return;

        _totalCount = loader.TotalCount;
        _loading = false;
    }

    private async Task LoadChoicesAsync()
    {
        try
        {
            _choices = await Diagnostics.GetDiagnosticReportFiltersAsync();
        }
        catch
        {
            // The list still works without its filters.
            _choices = null;
        }
    }

    private async Task<K7DataTableResult<ClientDiagnosticReportListItemDto>> ReadRowsAsync(
        K7DataTableState<ClientDiagnosticReportListItemDto> state, CancellationToken cancellationToken)
    {
        if (_loader is not { } loader)
            return new([], 0);

        try
        {
            var rows = await loader.GetRangeAsync(state.StartIndex, state.Count);
            return new([.. rows], loader.TotalCount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Snackbar.Add(L["LoadFailed"], K7Severity.Error);
            return new([], loader.TotalCount);
        }
    }

    private async Task ApplyFiltersAsync(AdminReportsFilterState filters)
    {
        if (filters == _filters)
            return;

        _filters = filters;
        SyncQuery();
        await SaveFiltersAsync();
        await ReloadAsync();
    }

    private Task ResetFiltersAsync()
    {
        _searchText = "";
        return ApplyFiltersAsync(new(Sort: _filters.Sort));
    }

    private Task OnSearchTextChangedAsync(string? value)
    {
        _searchText = value ?? "";
        return string.IsNullOrWhiteSpace(_searchText) ? ApplyFiltersAsync(_filters with { Search = null }) : Task.CompletedTask;
    }

    private Task OnSearchDebouncedAsync(string? value) =>
        ApplyFiltersAsync(_filters with { Search = NullIfBlank(_searchText) });

    private AdminReportsFilterState? FromQuery()
    {
        var query = PageFilterUrlSync.GetQuery(Navigation);
        var filters = new AdminReportsFilterState(
            ParseGuid(query.GetValueOrDefault("userId")),
            ParseGuid(query.GetValueOrDefault("deviceId")),
            NullIfBlank(query.GetValueOrDefault("platform")),
            Enum.TryParse<ClientDiagnosticReportsOrderingOption>(query.GetValueOrDefault("sort"), ignoreCase: true, out var sort) ? sort : default,
            NullIfBlank(query.GetValueOrDefault("q")));
        return filters == new AdminReportsFilterState() ? null : filters;
    }

    private void SyncQuery() => PageFilterUrlSync.SetQuery(Navigation, new Dictionary<string, string?>
    {
        ["userId"] = _filters.UserId?.ToString(),
        ["deviceId"] = _filters.DeviceId?.ToString(),
        ["platform"] = _filters.Platform,
        ["sort"] = _filters.Sort == default ? null : _filters.Sort.ToString(),
        ["q"] = _filters.Search
    });

    private async Task<AdminReportsFilterState?> LoadFiltersAsync()
    {
        try
        {
            return await FilterStorage.LoadAsync(ListFilterKeys.AdminReports, UiPageFilterJsonContext.Default.AdminReportsFilterState);
        }
        catch
        {
            return null;
        }
    }

    private async Task SaveFiltersAsync()
    {
        try
        {
            await FilterStorage.SaveAsync(ListFilterKeys.AdminReports, _filters, UiPageFilterJsonContext.Default.AdminReportsFilterState);
        }
        catch
        {
            // Only the next visit misses them.
        }
    }

    private string UserLabel(string name) => SystemUserLabel.ForName(name, S) ?? name;

    private static IEnumerable<(Guid Id, string Name)> Sorted(
        IEnumerable<ClientDiagnosticReportFilterOptionDto> options, Func<string, string> label) =>
        options
            .Select(option => (option.Id, Name: label(option.Name) is { Length: > 0 } name ? name : "-"))
            .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase);

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task DownloadAsync(ClientDiagnosticReportListItemDto report)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var bytes = await Diagnostics.DownloadDiagnosticReportAsync(report.Id);
            await Saver.SaveAsync(bytes, "k7-report-" + report.Id.ToString("N") + ".zip");
        }
        catch
        {
            Snackbar.Add(L["DownloadFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DownloadServerAsync()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var bytes = await Diagnostics.DownloadServerDiagnosticReportAsync();
            await Saver.SaveAsync(bytes, "k7-server-report.zip");
        }
        catch
        {
            Snackbar.Add(L["DownloadFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DeleteAsync(ClientDiagnosticReportListItemDto report)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await Diagnostics.DeleteDiagnosticReportAsync(report.Id);
            await Task.WhenAll(ReloadAsync(), LoadChoicesAsync());
        }
        catch
        {
            Snackbar.Add(L["DeleteFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Deletes what the list shows: every report, or only the ones the filters keep.</summary>
    private async Task DeleteAllAsync()
    {
        if (_busy || _loader is not { } loader)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            HasActiveFilter ? L["DeleteResults"] : L["DeleteAll"],
            string.Format(HasActiveFilter ? L["DeleteResultsConfirm"] : L["DeleteAllConfirm"], _totalCount),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);
        if (confirmed is not true)
            return;

        _busy = true;
        try
        {
            foreach (var report in await loader.GetAllAsync())
                await Diagnostics.DeleteDiagnosticReportAsync(report.Id);
        }
        catch
        {
            Snackbar.Add(L["DeleteFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }

        await Task.WhenAll(ReloadAsync(), LoadChoicesAsync());
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024 * 1024)
            return (bytes / (1024d * 1024d)).ToString("0.0") + " MB";

        if (bytes >= 1024)
            return (bytes / 1024d).ToString("0") + " KB";

        return bytes + " B";
    }
}
