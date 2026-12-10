using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminLibrariesPanel : IDisposable
{
    [Inject] private ILibraryService K7ServerService { get; set; } = default!;
    [Inject] private IDiagnosticsService DiagnosticsService { get; set; } = default!;
    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private K7HubClient K7HubClient { get; set; } = default!;
    [Inject] private IHomeFeedStore HomeFeedStore { get; set; } = default!;
    [Inject] private ILogger<AdminLibrariesPanel> Logger { get; set; } = default!;

    private const string BasePath = "/admin/libraries";

    private bool _isLoading = true;
    private string _search = "";
    private List<LibraryDto>? _libraries;
    private Dictionary<Guid, string> _groupTitles = [];
    private AdminRequestDestinationsDto? _destinations;
    private Dictionary<Guid, int> _libraryIssueCountMap = [];
    private Dictionary<Guid, LibraryStatisticsDto> _libraryStatsMap = [];
    private Dictionary<Guid, IReadOnlyList<KeyValuePair<MediaType, int>>> _orderedMediaCountsMap = [];
    private readonly Dictionary<Guid, LibraryScanProgressState> _scanProgressMap = new();
    private readonly CancellationTokenSource _cts = new();

    /// <summary>Library whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? LibraryId { get; set; }

    private IList<LibraryDto> _libraryItems => _libraries ?? [];

    private IList<LibraryDto> FilteredLibraries
    {
        get
        {
            var search = _search.Trim();
            if (search.Length == 0)
                return _libraryItems;

            return _libraryItems
                .Where(l => l.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (l.RootPath?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (l.PeerServerName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || GetMediaTypeLabel(l.MediaType).Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    /// <summary>The library from the address, else the first of the list.</summary>
    private LibraryDto? SelectedLibrary =>
        _libraryItems.FirstOrDefault(l => l.Id == LibraryId)
        ?? FilteredLibraries.FirstOrDefault();

    private bool IsLibraryOpen => LibraryId is not null && _libraryItems.Any(l => l.Id == LibraryId);

    protected override async Task OnInitializedAsync()
    {
        K7HubClient.LibraryScanProgress += OnLibraryScanProgress;
        K7HubClient.LibraryScanCompleted += OnLibraryScanCompleted;
        await LoadLibraries();
    }

    public void Dispose()
    {
        K7HubClient.LibraryScanProgress -= OnLibraryScanProgress;
        K7HubClient.LibraryScanCompleted -= OnLibraryScanCompleted;
        _cts.Cancel();
        _cts.Dispose();
    }

    private void OnLibraryScanProgress(Guid libraryId, int processed, int total, string phase)
    {
        _scanProgressMap[libraryId] = new LibraryScanProgressState(processed, total, phase);
        InvokeAsync(StateHasChanged).FireAndForget(Logger);
    }

    private void OnLibraryScanCompleted(Guid libraryId, int addedCount, int skippedCount, int inaccessiblePathCount)
    {
        _scanProgressMap.Remove(libraryId);
        InvokeAsync(async () =>
        {
            await LoadStatistics();
            StateHasChanged();
        }).FireAndForget(Logger);
    }

    private LibraryScanProgressState? GetScanProgress(Guid libraryId) =>
        _scanProgressMap.GetValueOrDefault(libraryId);

    private static double GetScanProgressValue(LibraryScanProgressState progress) =>
        progress.Total <= 0 ? 0 : Math.Clamp((double)progress.Processed / progress.Total * 100d, 0d, 100d);

    private string FormatScanProgress(LibraryScanProgressState progress) =>
        progress.Total > 0
            ? string.Format(L["ScanProgressFormat"], progress.Processed, progress.Total, progress.Phase)
            : string.Format(L["ScanProgressIndeterminate"], progress.Phase);

    private string FormatScanChip(LibraryScanProgressState progress) =>
        progress.Total > 0
            ? string.Format(L["ChipScanningPercent"], (int)GetScanProgressValue(progress))
            : L["ChipScanning"];

    private string GetRowSubtitle(LibraryDto library)
    {
        var type = GetMediaTypeLabel(library.MediaType);
        var stats = GetStats(library.Id);
        if (stats is not null)
            return $"{type} - {stats.FileCount} {L["StatFiles"]}";

        var source = library.PeerServerId is null ? library.RootPath : library.PeerServerName ?? library.PeerServerBaseUrl;
        return string.IsNullOrEmpty(source) ? type : $"{type} - {source}";
    }

    private IReadOnlyList<string> GetIssueBadges(Guid libraryId)
    {
        var count = GetIssueCount(libraryId);
        return count > 0 ? [string.Format(L["IssueCount"], count)] : [];
    }

    private sealed record LibraryScanProgressState(int Processed, int Total, string Phase);

    private async Task LoadLibraries()
    {
        _isLoading = true;
        try
        {
            _libraries = await K7ServerService.GetLibrariesAsync();
        }
        catch
        {
            _libraries = [];
        }
        finally
        {
            _isLoading = false;
        }

        LoadSecondaryDataAsync().FireAndForget(Logger);
    }

    /// <summary>Group names, to link each library to its group.</summary>
    private async Task LoadGroupTitles()
    {
        try
        {
            var groups = await K7ServerService.GetLibraryGroupsAsync();
            _groupTitles = groups.ToDictionary(g => g.Id, g => g.Title);
        }
        catch
        {
            // Best effort: the sheet just omits the group line.
        }
    }

    private async Task LoadDestinations()
    {
        try
        {
            _destinations = await Discovery.GetRequestDestinationsAsync(_cts.Token);
        }
        catch
        {
            // Best effort: the sheet just omits the destination line.
            _destinations = null;
        }
    }

    /// <summary>Where the requests of a library go, in one line: service, folder, profile.</summary>
    private string? GetDestinationSummary(LibraryDto library)
    {
        if (_destinations?.Libraries.FirstOrDefault(l => l.LibraryId == library.Id)?.Destination is not { } destination)
            return null;

        var service = _destinations.Services.FirstOrDefault(s => s.Id == destination.ServiceId)?.Name ?? destination.ServiceId;
        var parts = new[] { service, destination.RootFolderPath, destination.QualityProfileName }.Where(p => !string.IsNullOrEmpty(p));
        var summary = string.Join(" - ", parts);
        return destination.IsDefault ? $"{summary} ({L["DestinationDefault"]})" : summary;
    }

    private static string GetDestinationHref(LibraryDto library) =>
        AdminRequestSettingsPanel.SectionHref(library.MediaType switch
        {
            LibraryMediaType.Serie => AdminRequestSettingsPanel.SeriesSection,
            LibraryMediaType.Music => AdminRequestSettingsPanel.MusicSection,
            _ => AdminRequestSettingsPanel.MoviesSection
        });

    private string? GetGroupTitle(LibraryDto library) =>
        _groupTitles.GetValueOrDefault(library.LibraryGroupId) is { Length: > 0 } title ? title : null;

    private async Task LoadSecondaryDataAsync()
    {
        await Task.WhenAll(LoadIssueCounts(), LoadStatistics(), LoadGroupTitles(), LoadDestinations());
        await InvokeAsync(StateHasChanged);
    }

    private async Task LoadStatistics()
    {
        try
        {
            var stats = await K7ServerService.GetLibraryStatisticsAsync();
            _libraryStatsMap = stats.ToDictionary(s => s.LibraryId);
            _orderedMediaCountsMap = stats.ToDictionary(
                statistics => statistics.LibraryId,
                statistics => (IReadOnlyList<KeyValuePair<MediaType, int>>)statistics.MediaCounts
                    .OrderBy(entry => entry.Key)
                    .ToList());
        }
        catch
        {
            _libraryStatsMap = [];
            _orderedMediaCountsMap = [];
        }
    }

    private async Task LoadIssueCounts()
    {
        try
        {
            var summaries = await DiagnosticsService.GetDiagnosticsSummaryAsync(_cts.Token);
            _libraryIssueCountMap = summaries.ToDictionary(
                s => s.LibraryId,
                LibraryHealthSummaryCounts.SumLibraryIssues);
        }
        catch
        {
            _libraryIssueCountMap = [];
        }
    }

    private int GetIssueCount(Guid libraryId) =>
        _libraryIssueCountMap.GetValueOrDefault(libraryId);

    private LibraryStatisticsDto? GetStats(Guid libraryId) =>
        _libraryStatsMap.GetValueOrDefault(libraryId);

    private IReadOnlyList<KeyValuePair<MediaType, int>> GetOrderedMediaCounts(Guid libraryId) =>
        _orderedMediaCountsMap.GetValueOrDefault(libraryId) ?? [];

    private string GetMediaTypeCountLabel(MediaType type) => type switch
    {
        MediaType.Movie => L["StatMovies"],
        MediaType.Serie => L["StatSeries"],
        MediaType.SerieSeason => L["StatSeasons"],
        MediaType.SerieEpisode => L["StatEpisodes"],
        MediaType.MusicArtist => L["StatArtists"],
        MediaType.MusicAlbum => L["StatAlbums"],
        MediaType.MusicTrack => L["StatTracks"],
        _ => type.ToString()
    };

    private void NavigateToDiagnostics(Guid libraryId) =>
        NavigationManager.NavigateTo($"/admin/diagnostics?libraryId={libraryId}");

    private async Task OpenCreateDialog()
    {
        var options = new K7DialogOptions
        {
            MaxWidth = K7DialogMaxWidth.Medium,
            FullWidth = true,
            CloseOnEscapeKey = true
        };

        var dialog = await DialogService.ShowAsync<CreateLibraryDialog>(L["NewLibraryTitle"], null, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            await LoadLibraries();
            // Dynamic home layout adds a per-group feed; reload so Home picks it up without F5.
            await HomeFeedStore.ResetAndReloadAsync();
        }
    }

    private static string GetMediaTypeIcon(LibraryMediaType type) => type switch
    {
        LibraryMediaType.Movie => Phosphor.FilmStrip,
        LibraryMediaType.Serie => Phosphor.Television,
        LibraryMediaType.Music => Phosphor.MusicNote,
        _ => Phosphor.Folder
    };

    private string GetMediaTypeLabel(LibraryMediaType type) => type switch
    {
        LibraryMediaType.Movie => S["MediaTypeMovies"],
        LibraryMediaType.Serie => S["MediaTypeSeries"],
        LibraryMediaType.Music => S["MediaTypeMusic"],
        _ => type.ToString()
    };

    private async Task IndexLibrary(LibraryDto library)
    {
        try
        {
            _scanProgressMap[library.Id] = new LibraryScanProgressState(0, 0, "queued");
            StateHasChanged();
            await K7ServerService.IndexLibraryFilesAsync(library.Id);
            Snackbar.Add(string.Format(L["IndexStarted"], library.Title), K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task RematchLibrary(LibraryDto library)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RematchDialogTitle"],
            string.Format(L["RematchDialogMessage"], library.Title),
            yesText: L["RematchConfirm"],
            cancelText: S["Cancel"],
            icon: Phosphor.Warning);

        if (confirmed is not true)
            return;

        try
        {
            await K7ServerService.RematchLibraryMediaAsync(library.Id);
            Snackbar.Add(string.Format(L["RematchStarted"], library.Title), K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task RefreshLibraryMetadata(LibraryDto library)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["RefreshMetadataDialogTitle"],
            string.Format(L["RefreshMetadataDialogMessage"], library.Title),
            yesText: L["RefreshMetadataConfirm"],
            cancelText: S["Cancel"],
            icon: Phosphor.ArrowsClockwise);

        if (confirmed is not true)
            return;

        try
        {
            var queued = await K7ServerService.RefreshLibraryMetadataAsync(library.Id);
            Snackbar.Add(
                queued > 0
                    ? string.Format(L["RefreshMetadataStarted"], library.Title)
                    : string.Format(L["RefreshMetadataNone"], library.Title),
                queued > 0 ? K7Severity.Success : K7Severity.Info);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenUsersDialog(LibraryDto library)
    {
        var parameters = new K7DialogParameters<AdminLibraryUsersDialog>
        {
            { x => x.LibraryId, library.Id }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AdminLibraryUsersDialog>(string.Format(L["AccessTitle"], library.Title), parameters, options);
    }

    private async Task OpenEditDialog(LibraryDto library)
    {
        var providers = await K7ServerService.GetMetadataProvidersAsync(library.MediaType);
        var allGroups = await K7ServerService.GetLibraryGroupsAsync();
        var compatibleGroups = allGroups.Where(g => g.MediaType == library.MediaType).ToList();

        var parameters = new K7DialogParameters<EditLibraryDialog>
        {
            { x => x.LibraryId, library.Id },
            { x => x.Title, library.Title },
            { x => x.MediaType, library.MediaType },
            { x => x.AvailableProviders, providers },
            { x => x.SelectedProvider, library.MetadataProviderName },
            { x => x.MetadataRefreshIntervalDays, library.MetadataRefreshIntervalDays },
            { x => x.MetadataLanguage, library.MetadataLanguage },
            { x => x.MetadataFallbackLanguage, library.MetadataFallbackLanguage },
            { x => x.IsFederated, library.PeerServerId is not null },
            { x => x.AvailableGroups, compatibleGroups },
            { x => x.SelectedGroupId, library.LibraryGroupId },
            { x => x.IntroDetectionEnabled, library.IntroDetectionEnabled },
            { x => x.ThemeSongGenerationEnabled, library.ThemeSongGenerationEnabled },
            { x => x.SeekbarThumbnailGenerationEnabled, library.SeekbarThumbnailGenerationEnabled },
            { x => x.ChapterExtractionEnabled, library.ChapterExtractionEnabled },
            { x => x.SubtitlePreExtractionEnabled, library.SubtitlePreExtractionEnabled },
            { x => x.LyricsDownloadEnabled, library.LyricsDownloadEnabled },
            { x => x.LyricsAutoDownloadEnabled, library.LyricsAutoDownloadEnabled },
            { x => x.MusicAudioAnalysisEnabled, library.MusicAudioAnalysisEnabled },
            { x => x.TranscodingEnabled, library.TranscodingEnabled },
            { x => x.TransmuxingEnabled, library.TransmuxingEnabled },
            { x => x.RealtimeMonitorEnabled, library.RealtimeMonitorEnabled },
            { x => x.AutoScanIntervalHours, library.AutoScanIntervalHours }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<EditLibraryDialog>(string.Format(L["EditTitle"], library.Title), parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            await LoadLibraries();
        }
    }

    private async Task DeleteLibrary(LibraryDto library)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteDialogTitle"],
            string.Format(L["DeleteDialogMessage"], library.Title),
            yesText: L["DeleteConfirm"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        try
        {
            await K7ServerService.DeleteLibraryAsync(library.Id);
            Snackbar.Add(string.Format(L["DeleteSuccess"], library.Title), K7Severity.Success);
            await LoadLibraries();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }
}
