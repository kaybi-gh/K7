using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// First page of the diagnostics: the state of the libraries, then the issues, the ones that wait
/// for a person apart from the ones K7 repairs. A line opens the second page on its issue.
/// </summary>
public partial class AdminDiagnosticsPanel : IDisposable
{
    private const int NamedLibraries = 2;

    private readonly CancellationTokenSource _cts = new();
    private List<LibraryHealthSummaryDto>? _summaries;
    private DiagnosticsStateDto? _state;
    private List<IssueEntry> _needsYou = [];
    private List<IssueEntry> _alone = [];
    private List<LibraryEntry> _libraries = [];
    private Guid? _libraryId;
    private bool _isLoading = true;
    private bool _stateLoading;
    private bool _isQueueing;

    [Inject] private IDiagnosticsService DiagnosticsService { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "libraryId")]
    public Guid? QueryLibraryId { get; set; }

    private (string Title, string? Hint) Headline
    {
        get
        {
            var paths = _needsYou.Find(i => i.Issue == DiagnosticIssue.InaccessiblePath)?.Count ?? 0;
            if (paths > 0)
                return (paths == 1 ? L["HeadlinePathOne"] : string.Format(L["HeadlinePathMany"], paths), L["HeadlinePathHint"]);
            if (_needsYou.Count > 0)
                return (L["HeadlineNeedsYou"], L["HeadlineNeedsYouHint"]);
            return _alone.Count > 0 ? (L["HeadlineAlone"], L["HeadlineAloneHint"]) : (L["AllClear"], null);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    protected override async Task OnInitializedAsync()
    {
        if (PageFilterUrlSync.HasAnyQuery(Navigation, "issue", "entityType", "severity", "workClass"))
        {
            var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
            Navigation.NavigateTo($"/admin/diagnostics/details{uri.Query}", replace: true);
            return;
        }

        _libraryId = QueryLibraryId;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            _summaries = await DiagnosticsService.GetDiagnosticsSummaryAsync(_cts.Token);
            ListIssues();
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
            _isLoading = false;
        }

        if (_summaries is not null)
            await LoadStateAsync();
    }

    /// <summary>The bar reads every title: the issues show without waiting for it.</summary>
    private async Task LoadStateAsync()
    {
        var libraryId = _libraryId;
        _stateLoading = true;
        StateHasChanged();
        try
        {
            var state = await DiagnosticsService.GetDiagnosticsStateAsync(libraryId, _cts.Token);
            if (libraryId == _libraryId)
                _state = state;
        }
        catch (Exception)
        {
            // The issues below say the same: the page goes without its bar.
            _state = null;
        }
        finally
        {
            _stateLoading = false;
        }
    }

    private async Task OnLibraryChangedAsync(string? value)
    {
        _libraryId = Guid.TryParse(value, out var id) ? id : null;
        _state = null;
        ListIssues();
        PageFilterUrlSync.SetQuery(Navigation, new Dictionary<string, string?> { ["libraryId"] = _libraryId?.ToString() });
        await LoadStateAsync();
    }

    private void ListIssues()
    {
        var summaries = (_summaries ?? []).Where(s => _libraryId is null || s.LibraryId == _libraryId).ToList();
        var entries = DiagnosticIssueTaxonomy.SurfacedIssues
            .Select(issue => new IssueEntry(
                issue,
                LibraryHealthSummaryCounts.SumIssue(summaries, issue),
                LibrariesText(summaries.Where(s => LibraryHealthSummaryCounts.SumIssue([s], issue) > 0).ToList())))
            .Where(entry => entry.Count > 0)
            .OrderByDescending(entry => DiagnosticIssueTaxonomy.GetSeverity(entry.Issue))
            .ThenByDescending(entry => entry.Issue == DiagnosticIssue.InaccessiblePath)
            .ThenByDescending(entry => entry.Count)
            .ToList();
        _needsYou = entries.FindAll(entry => DiagnosticIssueTaxonomy.NeedsAdministrator(entry.Issue));
        _alone = entries.FindAll(entry => !DiagnosticIssueTaxonomy.NeedsAdministrator(entry.Issue));
        _libraries = summaries
            .Select(library => new LibraryEntry(
                library.LibraryId,
                library.LibraryTitle,
                library.MediaType switch
                {
                    LibraryMediaType.Serie => Phosphor.Television,
                    LibraryMediaType.Music => Phosphor.MusicNotes,
                    _ => Phosphor.FilmStrip
                },
                CountIssues(library, needsYou: true),
                CountIssues(library, needsYou: false)))
            .OrderByDescending(library => library.NeedsYou)
            .ThenByDescending(library => library.Alone)
            .ThenBy(library => library.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static int CountIssues(LibraryHealthSummaryDto library, bool needsYou) =>
        DiagnosticIssueTaxonomy.SurfacedIssues
            .Where(issue => DiagnosticIssueTaxonomy.NeedsAdministrator(issue) == needsYou)
            .Sum(issue => LibraryHealthSummaryCounts.SumIssue([library], issue));

    private string LibrariesText(List<LibraryHealthSummaryDto> libraries) =>
        libraries.Count > NamedLibraries
            ? string.Format(L["AcrossLibraries"], libraries.Count)
            : string.Join(", ", libraries.Select(l => l.LibraryTitle));

    private (int Count, string Label, string Tone)[] StateParts(DiagnosticsStateDto state) =>
    [
        (state.HealthyCount, L["StateHealthy"], "success"),
        (state.ToCompleteCount, L["StateToComplete"], "info"),
        (state.ToCheckCount, L["StateToCheck"], "warning"),
        (state.BlockedCount, L["StateBlocked"], "error")
    ];

    private string BuildDetailsHref(DiagnosticIssue issue) => BuildHref("/admin/diagnostics/details", issue);

    private string BuildDecideHref(DiagnosticIssue issue) => BuildHref("/admin/diagnostics/decide", issue);

    private string BuildHref(string path, DiagnosticIssue issue) =>
        $"{path}?issue={issue}" + (_libraryId is { } id ? $"&libraryId={id}" : "");

    private async Task OpenHelpAsync() =>
        await DialogService.ShowAsync<Dialogs.DiagnosticsHelpDialog>(
            L["HelpTitle"],
            null,
            new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true });

    private Task FixAllAsync(IssueEntry entry) => QueueAsync(async () =>
    {
        var library = _summaries?.Find(s => s.LibraryId == _libraryId)?.LibraryTitle;
        if (!await DiagnosticIssueText.ConfirmFixAllAsync(DialogService, L, S, entry.Issue, entry.Count, library))
            return;

        var queued = await DiagnosticsService.QueueDiagnosticFixesAsync(entry.Issue, _libraryId);
        Snackbar.Add(string.Format(L["AllFixesQueued"], queued), K7Severity.Success);
    });

    private Task RetryPathsAsync() => QueueAsync(async () =>
    {
        foreach (var library in (_summaries ?? []).Where(s => s.InaccessiblePathCount > 0 && (_libraryId is null || s.LibraryId == _libraryId)))
            await LibraryService.IndexLibraryFilesAsync(library.LibraryId);
        Snackbar.Add(L["RetryQueued"], K7Severity.Success);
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

    private sealed record IssueEntry(DiagnosticIssue Issue, int Count, string Libraries);

    private sealed record LibraryEntry(Guid Id, string Title, string Icon, int NeedsYou, int Alone);
}
