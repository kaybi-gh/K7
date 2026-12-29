using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// Second page of the diagnostics: the issues on the left, what one of them concerns on the right.
/// </summary>
public partial class AdminDiagnosticsDetailsPanel : IDisposable
{
    private const string OpenNavId = "diagnostics-open-issue";
    private const string FilterStorageKey = ListFilterKeys.AdminDiagnosticsDetails;
    private static readonly TimeSpan ScrollSettleDelay = TimeSpan.FromMilliseconds(120);

    private readonly CancellationTokenSource _cts = new();
    private List<LibraryHealthSummaryDto>? _summaries;
    private PagedListLoader<DiagnosticItemDto>? _loader;
    private DiagnosticIssue? _issue;
    private Guid? _libraryId;
    private string? _searchText;
    private string? _search;
    private bool _isLoadingSummary = true;
    private bool _tableLoaded;
    private bool _isQueueing;
    private int _tableKey;
    private int _tableLoadGeneration;
    private int _totalCount;
    private List<DuplicateGroupDto>? _groups;
    private bool _groupsFailed;
    private int _hiddenGroupCount;
    private bool _ignored;
    private int _ignoredCount;
    private K7DataTable<DiagnosticItemDto>? _table;

    [Inject] private IDiagnosticsService DiagnosticsService { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilterStorage { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    /// <summary>Copies only make sense together: this issue lists groups, not lines.</summary>
    private bool IsGrouped => !_ignored && _issue == DiagnosticIssue.DuplicateExternalId;

    private string? ListTitle => _ignored ? L["Ignored"].Value : _issue is { } issue ? DiagnosticIssueText.Label(L, issue) : null;

    private List<DuplicateGroupDto> ShownGroups => !HasSearch
        ? _groups ?? []
        : (_groups ?? []).FindAll(g => g.Entries.Any(e => e.Name.Contains(_search!.Trim(), StringComparison.CurrentCultureIgnoreCase)));

    private bool HasSearch => !string.IsNullOrWhiteSpace(_search);

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    protected override async Task OnInitializedAsync()
    {
        _libraryId = Guid.TryParse(PageFilterUrlSync.GetQueryValue(Navigation, "libraryId"), out var id) ? id : null;
        _ignored = bool.TryParse(PageFilterUrlSync.GetQueryValue(Navigation, "ignored"), out var ignored) && ignored;
        if (_ignored)
            _issue = null;
        else if (Enum.TryParse<DiagnosticIssue>(PageFilterUrlSync.GetQueryValue(Navigation, "issue"), ignoreCase: true, out var issue))
            _issue = DiagnosticIssueTaxonomy.Canonicalize(issue);
        else if (!PageFilterUrlSync.HasAnyQuery(Navigation, "libraryId", "severity", "entityType", "workClass"))
            await LoadPersistedFiltersAsync();

        await LoadAsync();
    }

    private async Task LoadPersistedFiltersAsync()
    {
        try
        {
            var state = await PageFilterStorage.LoadAsync(
                FilterStorageKey, UiPageFilterJsonContext.Default.DiagnosticsFilterState, _cts.Token);
            _libraryId = state?.LibraryId;
            _issue = state?.Issue is { } issue ? DiagnosticIssueTaxonomy.Canonicalize(issue) : null;
        }
        catch
        {
            // Non-critical: the first issue opens.
        }
    }

    private async Task LoadAsync()
    {
        _isLoadingSummary = true;
        try
        {
            _summaries = await DiagnosticsService.GetDiagnosticsSummaryAsync(_cts.Token);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _isLoadingSummary = false;
        }

        // A library that is gone, from an old link or the last visit.
        if (_summaries is not null && _libraryId is { } id && _summaries.TrueForAll(s => s.LibraryId != id))
            _libraryId = null;
        if (!_ignored)
            _issue ??= FindIssueFromQuery();
        await SaveFiltersAsync();
        await ReloadItemsAsync();
        await LoadIgnoredCountAsync();
    }

    private async Task LoadIgnoredCountAsync()
    {
        var libraryId = _libraryId;
        try
        {
            var page = await DiagnosticsService.GetDiagnosticItemsAsync(
                libraryId, pageNumber: 1, pageSize: 1, ignored: true, cancellationToken: _cts.Token);
            if (libraryId == _libraryId)
                _ignoredCount = page?.TotalCount ?? 0;
        }
        catch (Exception)
        {
            // Non-critical: the list of the ignored lines says it when it opens.
        }
    }

    /// <summary>The first issue that has something, among the ones an older link asked for.</summary>
    private DiagnosticIssue? FindIssueFromQuery()
    {
        IEnumerable<DiagnosticIssue> issues = [.. ListIssues(needsYou: true), .. ListIssues(needsYou: false)];
        if (Enum.TryParse<DiagnosticSeverity>(PageFilterUrlSync.GetQueryValue(Navigation, "severity"), true, out var severity))
            issues = issues.Where(i => DiagnosticIssueTaxonomy.GetSeverity(i) == severity);
        if (Enum.TryParse<DiagnosticWorkClass>(PageFilterUrlSync.GetQueryValue(Navigation, "workClass"), true, out var workClass))
            issues = issues.Where(i => DiagnosticIssueTaxonomy.IssuesForWorkClass(workClass).Contains(i));
        if (Enum.TryParse<DiagnosticEntityType>(PageFilterUrlSync.GetQueryValue(Navigation, "entityType"), true, out var entityType))
            issues = issues.Where(i => DiagnosticIssueTaxonomy.GetEntityType(i) == entityType);
        return issues.Select(i => (DiagnosticIssue?)i).FirstOrDefault();
    }

    private async Task SaveFiltersAsync()
    {
        PageFilterUrlSync.SetQuery(Navigation, new Dictionary<string, string?>
        {
            ["issue"] = _issue?.ToString(),
            ["libraryId"] = _libraryId?.ToString(),
            ["ignored"] = _ignored ? "true" : null,
            ["severity"] = null,
            ["entityType"] = null,
            ["workClass"] = null
        });
        try
        {
            await PageFilterStorage.SaveAsync(
                FilterStorageKey,
                new DiagnosticsFilterState(null, _libraryId, null, _issue),
                UiPageFilterJsonContext.Default.DiagnosticsFilterState,
                CancellationToken.None);
        }
        catch
        {
            // Non-critical
        }
    }

    /// <summary>The issues that have something, and the open one even once it is empty.</summary>
    private List<DiagnosticIssue> ListIssues(bool needsYou) =>
        DiagnosticIssueTaxonomy.SurfacedIssues
            .Where(issue => DiagnosticIssueTaxonomy.NeedsAdministrator(issue) == needsYou)
            .Where(issue => issue == _issue || GetIssueCount(issue) > 0)
            .OrderByDescending(DiagnosticIssueTaxonomy.GetSeverity)
            .ThenByDescending(issue => issue == DiagnosticIssue.InaccessiblePath)
            .ThenByDescending(GetIssueCount)
            .ToList();

    private int GetIssueCount(DiagnosticIssue issue) =>
        LibraryHealthSummaryCounts.SumIssue(
            (_summaries ?? []).Where(s => _libraryId is null || s.LibraryId == _libraryId).ToList(), issue);

    private string BuildHref(string path, DiagnosticIssue? issue)
    {
        var query = new List<string>();
        if (issue is not null)
            query.Add($"issue={issue}");
        if (_libraryId is { } id)
            query.Add($"libraryId={id}");
        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }

    private async Task SelectIssueAsync(DiagnosticIssue issue)
    {
        if (IsOpen(issue))
            return;

        _ignored = false;
        _issue = issue;
        _search = _searchText = null;
        await SaveFiltersAsync();
        await ReloadItemsAsync();
    }

    private bool IsOpen(DiagnosticIssue issue) => !_ignored && issue == _issue;

    private async Task OpenIgnoredAsync()
    {
        if (_ignored)
            return;

        _ignored = true;
        _issue = null;
        _search = _searchText = null;
        await SaveFiltersAsync();
        await ReloadItemsAsync();
    }

    private async Task OnLibraryChangedAsync(string? value)
    {
        _libraryId = Guid.TryParse(value, out var id) ? id : null;
        await SaveFiltersAsync();
        await ReloadItemsAsync();
        await LoadIgnoredCountAsync();
    }

    private void OnSearchAsync()
    {
        if (_search == _searchText)
            return;

        _search = _searchText;
        // The groups are all here already.
        if (!IsGrouped)
            ReloadItems();
    }

    private Task ReloadItemsAsync()
    {
        if (IsGrouped)
            return LoadGroupsAsync();

        ReloadItems();
        return Task.CompletedTask;
    }

    private async Task LoadGroupsAsync()
    {
        var libraryId = _libraryId;
        _groups = null;
        _groupsFailed = false;
        try
        {
            var result = await DiagnosticsService.GetDuplicateGroupsAsync(libraryId, _cts.Token);
            if (libraryId != _libraryId)
                return;

            _groups = [.. result.Groups];
            _hiddenGroupCount = Math.Max(0, result.TotalCount - _groups.Count);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            _groupsFailed = true;
        }
    }

    /// <summary>
    /// Mounts the table again so that Virtualize reads from the start. The table keeps its room while
    /// it loads, out of sight: Virtualize could not measure it otherwise.
    /// </summary>
    private void ReloadItems()
    {
        _loader = null;
        _totalCount = 0;
        _tableLoaded = false;
        _tableLoadGeneration++;
        _tableKey++;
        StateHasChanged();
    }

    private string? GetTableHostClass() => (_tableLoaded, _totalCount) switch
    {
        (false, _) => "diagnostics-table-host--measuring",
        (true, 0) => "diagnostics-table-host--hidden",
        _ => null
    };

    private async Task<K7DataTableResult<DiagnosticItemDto>> LoadServerDataAsync(
        K7DataTableState<DiagnosticItemDto> state, CancellationToken cancellationToken)
    {
        var startIndex = state.StartIndex;
        var count = state.Count;
        if (count <= 0) return new K7DataTableResult<DiagnosticItemDto>([], 0);

        try
        {
            // Every page a fast scroll goes past would be asked, and the server reads all the ones
            // before it each time. Only where the list stops counts.
            if (_loader is not null && _totalCount > 0)
                await Task.Delay(ScrollSettleDelay, cancellationToken);

            var loader = _loader ??= CreateLoader();
            var items = await loader.GetRangeAsync(startIndex, count);
            cancellationToken.ThrowIfCancellationRequested();
            var totalCount = loader.TotalCount;

            // Return items to Virtualize first; only then drop the loading overlay.
            // StateHasChanged inside ProvideItems cancels the request and flashes an empty table.
            ScheduleTableLoaded(totalCount, cancellationToken);

            return new K7DataTableResult<DiagnosticItemDto>([.. items], totalCount);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // A page that failed further down must not empty the list: the next scroll asks for it again.
            var known = _loader?.TotalCount ?? 0;
            ScheduleTableLoaded(known, CancellationToken.None);
            return new K7DataTableResult<DiagnosticItemDto>([], known);
        }
    }

    /// <summary>
    /// Reads each page once, and lets it finish when the list moves on: a request canceled at every step
    /// of a scroll left the lines unloaded on a slow server.
    /// </summary>
    private PagedListLoader<DiagnosticItemDto> CreateLoader()
    {
        var (issue, libraryId, search, ignored) = (_issue, _libraryId, _search, _ignored);
        return new PagedListLoader<DiagnosticItemDto>(
            async (number, size) => await DiagnosticsService.GetDiagnosticItemsAsync(
                libraryId, issue: issue, pageNumber: number, pageSize: size, search: search, ignored: ignored),
            GetRowKey);
    }

    private void ScheduleTableLoaded(int totalCount, CancellationToken cancellationToken)
    {
        _totalCount = totalCount;
        var generation = _tableLoadGeneration;
        _ = FinishTableLoadAsync(generation, cancellationToken);
    }

    private async Task FinishTableLoadAsync(int generation, CancellationToken cancellationToken)
    {
        try
        {
            // Let Virtualize commit the provider result before we re-render the parent.
            await Task.Yield();
            if (cancellationToken.IsCancellationRequested || generation != _tableLoadGeneration)
                return;

            _tableLoaded = true;
            await InvokeAsync(StateHasChanged);
        }
        catch (OperationCanceledException)
        {
            // Refresh / filter change superseded this page fetch.
        }
    }

    private string? GetPictureUrl(DiagnosticItemDto item) =>
        ApiClient.GetAbsoluteUri(item.Picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;

    /// <summary>The type that shapes the picture: the one of the library for a file.</summary>
    private MediaType? GetPictureType(DiagnosticItemDto item) => item.MediaType ?? GetReIdentifyMediaType(item.LibraryId);

    private string? GetDetail(DiagnosticItemDto item, DiagnosticIssue issue) => GetIssueDetail(item, issue);

    private string? GetIssueDetail(DiagnosticItemDto item, DiagnosticIssue issue) => issue switch
    {
        DiagnosticIssue.MissingPictures when item.MissingPictureTypes is { Count: > 0 }
            => string.Format(L["DetailMissingPictures"], string.Join(", ", item.MissingPictureTypes)),
        DiagnosticIssue.MissingIntroOutro when item.MissingIntroOutroTypes is { Count: > 0 }
            => string.Format(L["DetailMissingIntroOutro"], string.Join(", ", item.MissingIntroOutroTypes)),
        DiagnosticIssue.StaleMetadata when item.LastMetadataRefreshedAt is not null
            => string.Format(L["DetailStaleRefreshed"],
                item.LastMetadataRefreshedAt.Value.LocalDateTime.ToString("d"),
                item.MetadataRefreshIntervalDays),
        DiagnosticIssue.StaleMetadata => L["DetailNeverRefreshed"].Value,
        DiagnosticIssue.MusicIdentificationReview when item.MusicIdentificationReview is { } review
            => Dialogs.MusicIdentificationReviewDialog.GetReasonLabel(L, review.Reason),
        DiagnosticIssue.SuspectedDuplicateMedia when item.SpecialTwin is { } twin
            => string.Format(L[twin.IsSpecial ? "TwinSpecial" : "TwinMovie"], twin.Name),
        _ => item.DetailText
    };

    private string GetIgnoredDetail(DiagnosticItemDto item) =>
        string.Join(", ", item.Issues.Select(issue => DiagnosticIssueText.Label(L, issue)));

    private string? GetBulkLabel(DiagnosticIssue issue) => issue switch
    {
        DiagnosticIssue.InaccessiblePath => L["Retry"].Value,
        DiagnosticIssue.DuplicateExternalId or DiagnosticIssue.SuspectedDuplicateMedia => L["MergeAll"].Value,
        DiagnosticIssue.OrphanFile or DiagnosticIssue.MissingExternalId => L["RetryAll"].Value,
        _ => DiagnosticIssueText.FixAction(issue) is null ? null : L["Repair"].Value
    };

    private (string Label, Func<Task> Run)? GetRowAction(DiagnosticItemDto item, DiagnosticIssue issue)
    {
        if (issue == DiagnosticIssue.InaccessiblePath)
            return (L["Retry"], () => RetryLibraryAsync(item.LibraryId));
        if (issue == DiagnosticIssue.MusicIdentificationReview)
            return item.MusicIdentificationReview is null ? null : (L["Decide"], () => OpenMusicIdentificationReviewDialogAsync(item));
        if (issue is DiagnosticIssue.OrphanFile or DiagnosticIssue.MissingExternalId && CanReIdentify(item, issue))
            return (L["Identify"], () => ReIdentifyAsync(item));
        if (issue == DiagnosticIssue.SuspectedDuplicateMedia && item.SpecialTwin is not null)
            return (L["WhatToDo"], () => AdviseTwinAsync(item));
        if (DiagnosticIssueText.FixAction(issue) is not { } fix || !FixActionApplies(item, fix))
            return null;

        return (
            fix == DiagnosticFixAction.MergeNamedDuplicates ? L["Merge"] : L["RepairOne"],
            () => FixItemAsync(item, fix));
    }

    private static bool FixActionApplies(DiagnosticItemDto item, DiagnosticFixAction action) =>
        item.EntityType == DiagnosticEntityType.Person
        || action switch
        {
            DiagnosticFixAction.MergeNamedDuplicates => item.MediaType == MediaType.MusicArtist,
            _ => true
        };

    private static bool CanReIdentify(DiagnosticItemDto item, DiagnosticIssue issue) => item.EntityType switch
    {
        DiagnosticEntityType.IndexedFile => issue == DiagnosticIssue.OrphanFile,
        DiagnosticEntityType.Media => item.MediaType is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum,
        _ => false
    };

    private async Task OpenHelpAsync() =>
        await DialogService.ShowAsync<Dialogs.DiagnosticsHelpDialog>(
            L["HelpTitle"],
            null,
            new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true });

    private Task KeepAsync((DuplicateGroupDto Group, DuplicateEntryDto Entry) choice) => QueueAsync(async () =>
    {
        await DiagnosticsService.FixDiagnosticItemsAsync(
            [.. choice.Group.Entries.Select(e => e.Id)], DiagnosticFixAction.MergeDuplicateExternalIds, choice.Entry.Id);
        Snackbar.Add(L["MergeQueued"], K7Severity.Success);
        await RemoveGroupAsync(choice.Group);
    });

    private async Task ReIdentifyAsync((DuplicateGroupDto Group, DuplicateEntryDto Entry) choice)
    {
        var entry = choice.Entry;
        if (await DiagnosticReIdentify.OpenAsync(DialogService, L, entry.Id, entry.MediaType, entry.LibraryId, entry.Name, entry.Year))
        {
            Snackbar.Add(L["ReIdentifyIndexedFileSent"], K7Severity.Success);
            await RemoveGroupAsync(choice.Group);
        }
    }

    private Task FixItemAsync(DiagnosticItemDto item, DiagnosticFixAction action) => QueueAsync(async () =>
    {
        // The list has a line per copy: say what becomes of the others.
        if (action == DiagnosticFixAction.MergeNamedDuplicates
            && await DialogService.ShowMessageBoxAsync(
                L["MergeNamedTitle"],
                string.Format(L["MergeNamedMessage"], item.EntityName),
                yesText: L["Merge"],
                cancelText: S["Cancel"]) is not true)
        {
            return;
        }

        await DiagnosticsService.FixDiagnosticItemsAsync([item.EntityId], action);
        Snackbar.Add(L["FixQueued"], K7Severity.Success);
    });

    /// <summary>Nothing is wrong with a movie filed as a special too: K7 says what can be done, the files stay with the administrator.</summary>
    private async Task AdviseTwinAsync(DiagnosticItemDto item)
    {
        if (await DialogService.ShowMessageBoxAsync(
                L["TwinTitle"],
                string.Format(L["TwinMessage"], item.EntityName),
                yesText: L["KeepBoth"],
                cancelText: S["Close"]) is true)
        {
            await IgnoreAsync(item, DiagnosticIssue.SuspectedDuplicateMedia);
        }
    }

    private Task IgnoreAsync(DiagnosticItemDto item, DiagnosticIssue issue) => QueueAsync(async () =>
    {
        var count = await DiagnosticsService.IgnoreDiagnosticItemsAsync(
            new IgnoreDiagnosticItemsRequest { Issue = issue, EntityIds = [item.EntityId], Ignored = true });
        Snackbar.Add(string.Format(L["IgnoredDone"], count), K7Severity.Success);
        await RefreshWithoutAsync(item);
    });

    private Task IgnoreGroupAsync(DuplicateGroupDto group) => QueueAsync(async () =>
    {
        var count = await DiagnosticsService.IgnoreDiagnosticItemsAsync(new IgnoreDiagnosticItemsRequest
        {
            Issue = DiagnosticIssue.DuplicateExternalId,
            EntityIds = [.. group.Entries.Select(e => e.Id)],
            Ignored = true
        });
        Snackbar.Add(string.Format(L["IgnoredDone"], count), K7Severity.Success);
        await RemoveGroupAsync(group);
        await RefreshCountsAsync();
    });

    private Task IgnoreAllAsync() => QueueAsync(async () =>
    {
        if (_issue is not { } issue)
            return;

        var library = _summaries?.Find(s => s.LibraryId == _libraryId)?.LibraryTitle ?? L["AllLibraries"];
        if (await DialogService.ShowMessageBoxAsync(
                L["IgnoreAllTitle"],
                string.Format(L["IgnoreAllMessage"], GetIssueCount(issue).ToString("N0"), DiagnosticIssueText.Label(L, issue), library),
                yesText: L["IgnoreAll"],
                cancelText: S["Cancel"]) is not true)
        {
            return;
        }

        var count = await DiagnosticsService.IgnoreDiagnosticItemsAsync(
            new IgnoreDiagnosticItemsRequest { Issue = issue, LibraryId = _libraryId, Ignored = true });
        Snackbar.Add(string.Format(L["IgnoredDone"], count), K7Severity.Success);
        await LoadAsync();
    });

    private Task RestoreAsync(DiagnosticItemDto item) => QueueAsync(async () =>
    {
        var count = 0;
        foreach (var issue in item.Issues)
        {
            count += await DiagnosticsService.IgnoreDiagnosticItemsAsync(
                new IgnoreDiagnosticItemsRequest { Issue = issue, EntityIds = [item.EntityId], Ignored = false });
        }

        Snackbar.Add(string.Format(L["RestoredDone"], count), K7Severity.Success);
        await RefreshWithoutAsync(item);
    });

    /// <summary>The line leaves, the list stays where it was scrolled, and the next line takes the focus.</summary>
    private async Task RefreshWithoutAsync(DiagnosticItemDto item)
    {
        var index = _loader?.IndexOf(GetRowKey(item)) ?? -1;
        _loader = null;
        if (_table is not null)
            await _table.RefreshAsync();

        var next = _loader is { TotalCount: > 0 } loader && index >= 0
            ? await loader.GetRangeAsync(Math.Min(index, loader.TotalCount - 1), 1)
            : [];
        await FocusAsync(next.Count > 0 ? RowId(next[0]) : OpenNavId);
        await RefreshCountsAsync();
    }

    private async Task RemoveGroupAsync(DuplicateGroupDto group)
    {
        var index = ShownGroups.IndexOf(group);
        _groups?.Remove(group);
        StateHasChanged();
        var left = ShownGroups;
        await FocusAsync(left.Count > 0 ? DuplicateGroupList.GroupId(left[Math.Clamp(index, 0, left.Count - 1)]) : OpenNavId);
    }

    /// <summary>What had the focus is gone: without this the remote control starts again from the menu.</summary>
    private async Task FocusAsync(string id)
    {
        try
        {
            await Task.Yield();
            await JSRuntime.InvokeVoidAsync("K7.focusById", _cts.Token, id, true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Non-critical
        }
    }

    // A file has a line per issue.
    private static string GetRowKey(DiagnosticItemDto item) => $"{item.EntityId:N}{string.Join('-', item.Issues)}";

    private static string RowId(DiagnosticItemDto item) => $"diagnostics-row-{GetRowKey(item)}";

    private async Task RefreshCountsAsync()
    {
        _summaries = await DiagnosticsService.GetDiagnosticsSummaryAsync(_cts.Token);
        await LoadIgnoredCountAsync();
    }

    private Task RetryLibraryAsync(Guid libraryId) => QueueAsync(async () =>
    {
        await LibraryService.IndexLibraryFilesAsync(libraryId);
        Snackbar.Add(L["RetryQueued"], K7Severity.Success);
    });

    private Task FixAllAsync() => QueueAsync(async () =>
    {
        if (_issue is not { } issue)
            return;

        if (issue == DiagnosticIssue.InaccessiblePath)
        {
            foreach (var library in (_summaries ?? []).Where(s => s.InaccessiblePathCount > 0 && (_libraryId is null || s.LibraryId == _libraryId)))
                await LibraryService.IndexLibraryFilesAsync(library.LibraryId);
            Snackbar.Add(L["RetryQueued"], K7Severity.Success);
            return;
        }

        var title = _summaries?.Find(s => s.LibraryId == _libraryId)?.LibraryTitle;
        if (!await DiagnosticIssueText.ConfirmFixAllAsync(DialogService, L, S, issue, GetIssueCount(issue), title))
            return;

        var queued = await DiagnosticsService.QueueDiagnosticFixesAsync(issue, _libraryId);
        Snackbar.Add(string.Format(L["AllFixesQueued"], queued), K7Severity.Success);
        await LoadAsync();
    });

    private async Task QueueAsync(Func<Task> action)
    {
        _isQueueing = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _isQueueing = false;
        }
    }

    private MediaType? GetReIdentifyMediaType(Guid libraryId) =>
        _summaries?.FirstOrDefault(s => s.LibraryId == libraryId)?.MediaType switch
        {
            LibraryMediaType.Movie => MediaType.Movie,
            LibraryMediaType.Serie => MediaType.Serie,
            LibraryMediaType.Music => MediaType.MusicAlbum,
            _ => null
        };

    private async Task ReIdentifyAsync(DiagnosticItemDto item)
    {
        var isFile = item.EntityType == DiagnosticEntityType.IndexedFile;
        var mediaType = isFile ? GetReIdentifyMediaType(item.LibraryId) : item.MediaType;
        if (mediaType is null)
            return;

        var (searchQuery, searchYear) = ReIdentifySearchDefaultsHelper.FromIdentification(
            item.Identification,
            mediaType.Value);
        searchQuery ??= item.EntityName;

        var parameters = new K7DialogParameters<ReIdentifyDialog>
        {
            { x => x.InitialSearchYear, searchYear },
            { x => x.MediaType, mediaType },
            { x => x.LibraryId, item.LibraryId },
            { x => x.SourcePath, item.DetailText }
        };

        if (isFile)
            parameters.Add(x => x.IndexedFileId, item.EntityId);
        else
            parameters.Add(x => x.MediaId, item.EntityId);

        if (mediaType == MediaType.MusicAlbum)
        {
            parameters.Add(x => x.InitialSearchArtist, item.Identification?.ArtistName);
            parameters.Add(x => x.InitialSearchAlbum, searchQuery);
        }
        else
        {
            parameters.Add(x => x.InitialSearchQuery, searchQuery);
        }

        var options = new K7DialogOptions
        {
            CloseOnEscapeKey = true,
            MaxWidth = K7DialogMaxWidth.Medium,
            FullWidth = true
        };

        var dialog = await DialogService.ShowAsync<ReIdentifyDialog>(
            isFile ? L["ReIdentifyIndexedFileDialogTitle"] : L["ReIdentifyTitle"],
            parameters,
            options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["ReIdentifyIndexedFileSent"], K7Severity.Success);
            await LoadAsync();
        }
    }

    private async Task OpenMusicIdentificationReviewDialogAsync(DiagnosticItemDto item)
    {
        if (item.MusicIdentificationReview is not { } review)
            return;

        var parameters = new K7DialogParameters<Dialogs.MusicIdentificationReviewDialog>
        {
            { x => x.AlbumId, item.EntityId },
            { x => x.Review, review }
        };
        var options = new K7DialogOptions
        {
            CloseOnEscapeKey = true,
            MaxWidth = K7DialogMaxWidth.Medium,
            FullWidth = true
        };

        var dialog = await DialogService.ShowAsync<Dialogs.MusicIdentificationReviewDialog>(
            string.Format(L["MusicIdentificationReviewDialogTitle"], item.EntityName),
            parameters,
            options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            var messageKey = result.Data is Dialogs.MusicIdentificationReviewOutcome.KeptLocal
                ? "MusicIdentificationKeptLocal"
                : "MusicIdentificationCandidateApplied";
            Snackbar.Add(L[messageKey], K7Severity.Success);
            await LoadAsync();
        }
    }
}
