using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Dtos.Rules;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Music;

public partial class DynamicPlaylistDetail
{
    // Server clamps page size to PagingDefaults.MaxPageSize (100).
    private const int PageSize = 100;

    [Parameter] public required string Id { get; set; }
    [Inject] private IAudioPlayerService Audio { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;

    private DynamicPlaylistDto? _dynamicPlaylist;
    private List<PlaylistRowViewModel> _items = [];
    private IReadOnlyList<string> _headerPreviewUrls = [];
    private string? _rulesDescription;
    private bool _loading = true;
    private bool _loadingItems = true;
    private bool _itemsComplete;
    private bool _evaluating;
    private bool _canTrackProgress;
    private bool _canSetWatchState;
    private CancellationTokenSource? _loadCts;
    private Task? _itemsLoadTask;


    private bool IsMusic => _dynamicPlaylist?.MediaType is MediaType.MusicTrack;

    private bool CanPlay => !_loadingItems && _items.Any(i => !i.IsUnavailable);

    /// <summary>The chosen cover, or the first picture of the mosaic.</summary>
    private string? ArtUrl =>
        ApiClient.GetAbsoluteUri(_dynamicPlaylist?.CoverPicture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri
            ?? _headerPreviewUrls.FirstOrDefault();

    private string? DominantColor => _dynamicPlaylist?.CoverPicture?.DominantColor;

    private string CountText => _dynamicPlaylist is null ? "" : $"{_dynamicPlaylist.ItemCount} {GetItemLabel(_dynamicPlaylist.MediaType)}";

    private double TotalDuration => _items.Sum(i => i.Duration);

    private string FactsText => string.Join(", ", new[]
    {
        CountText,
        TotalDuration > 0 ? FormatTotalDuration(TotalDuration) : null,
        _dynamicPlaylist?.LastEvaluatedAt is { } evaluated ? string.Format(L["EvaluatedRelative"], FormatRelativeTime(evaluated)) : null
    }.Where(fact => fact is not null));

    protected override async Task OnParametersSetAsync()
    {
        _canTrackProgress = await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback);
        _canSetWatchState = await WatchStateActions.CanSetWatchStateAsync(FeatureAccess);
        _loading = true;
        _dynamicPlaylist = await K7ServerService.GetDynamicPlaylistAsync(PlaylistId);
        _loading = false;
        if (_dynamicPlaylist is not null)
        {
            _rulesDescription = BuildRulesDescription(_dynamicPlaylist);
            await LoadItemsAsync();
        }
    }

    private Task LoadItemsAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        _itemsLoadTask = LoadItemsCoreAsync(_loadCts.Token);
        return _itemsLoadTask;
    }

    private async Task LoadItemsCoreAsync(CancellationToken cancellationToken)
    {
        _loadingItems = true;
        _itemsComplete = false;
        _items = [];
        StateHasChanged();

        var playlistId = PlaylistId;
        var pageNumber = 1;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var result = await K7ServerService.GetPlaylistItemsAsync(
                    playlistId, pageNumber, PageSize, cancellationToken: cancellationToken);

                if (result?.Items is null || result.Items.Count == 0)
                    break;

                _items.AddRange(result.Items.Select(item => PlaylistRowViewModel.From(item, _dynamicPlaylist!.MediaType, ApiClient, S["Untitled"])));

                if (pageNumber == 1)
                {
                    RefreshHeaderPreviews();
                    _loadingItems = false;
                }

                StateHasChanged();

                if (!result.HasNextPage)
                    break;

                pageNumber++;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested)
            return;

        RefreshHeaderPreviews();
        _loadingItems = false;
        _itemsComplete = true;
        StateHasChanged();
    }

    private void RefreshHeaderPreviews()
    {
        _headerPreviewUrls = _items
            .Select(i => i.CoverUrl)
            .Where(url => !string.IsNullOrEmpty(url))
            .Cast<string>()
            .Take(4)
            .ToList();
    }

    private async Task EnsureItemsLoadedAsync()
    {
        if (_itemsComplete)
            return;

        if (_itemsLoadTask is not null)
            await _itemsLoadTask;
    }

    private Guid PlaylistId => Guid.Parse(Id);

    private async Task RecordPlaybackAsync()
    {
        try
        {
            await K7ServerService.RecordPlaylistPlaybackAsync(PlaylistId);
        }
        catch
        {
            // Non-critical
        }
    }

    private async Task PlayAll()
    {
        await EnsureItemsLoadedAsync();
        var queue = BuildQueueItems();
        if (queue.Count > 0)
        {
            await RecordPlaybackAsync();
            await Audio.PlayTracksAsync(queue, 0, PlaylistId);
        }
    }

    private async Task ShuffleAll()
    {
        await EnsureItemsLoadedAsync();
        var queue = BuildQueueItems();
        if (queue.Count > 0)
        {
            await RecordPlaybackAsync();
            await Audio.PlayShuffledAsync(queue, PlaylistId);
        }
    }

    private async Task OnItemActivated(PlaylistRowViewModel item)
    {
        if (item.IsUnavailable)
            return;

        if (item.IsMusic)
        {
            await EnsureItemsLoadedAsync();
            var queue = BuildQueueItems();
            var index = queue.FindIndex(q => q.MediaId == item.MediaId);
            await RecordPlaybackAsync();
            await Audio.PlayTracksAsync(queue, index >= 0 ? index : 0, PlaylistId);
            return;
        }

        if (item.Href is not { } href)
            return;

        await RecordPlaybackAsync();
        NavigationManager.NavigateTo(href);
    }

    private List<AudioQueueItem> BuildQueueItems() =>
        _items
            .Select(item => item.ToQueueItem())
            .OfType<AudioQueueItem>()
            .ToList();

    private async Task EvaluateAsync()
    {
        _evaluating = true;
        try
        {
            await K7ServerService.EvaluateDynamicPlaylistAsync(PlaylistId);
            _dynamicPlaylist = await K7ServerService.GetDynamicPlaylistAsync(PlaylistId);
            await LoadItemsAsync();
            Snackbar.Add(L["ReevaluateSuccess"], K7Severity.Success);
        }
        catch { Snackbar.Add(L["ReevaluateError"], K7Severity.Error); }
        finally
        {
            _evaluating = false;
        }
    }

    private async Task BrowseInLibraryAsync()
    {
        if (_dynamicPlaylist is null || _dynamicPlaylist.RuleFilter.Items.Count == 0)
            return;

        try
        {
            var groups = await LibraryService.GetLibraryGroupsAsync();
            var libraryMediaType = LibraryGroupBrowseNavigationHelper.ToLibraryMediaType(_dynamicPlaylist.MediaType);
            var groupId = LibraryGroupBrowseNavigationHelper.ResolveGroupId(groups, null, libraryMediaType);
            if (groupId is null)
            {
                Snackbar.Add(L["BrowseInLibraryUnavailable"], K7Severity.Info);
                return;
            }

            var url = LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(
                groupId.Value,
                new LibraryGroupBrowseUrlState(
                    MediaType: _dynamicPlaylist.MediaType,
                    Filter: _dynamicPlaylist.RuleFilter));

            NavigationManager.NavigateTo(url);
        }
        catch
        {
            Snackbar.Add(L["BrowseInLibraryUnavailable"], K7Severity.Error);
        }
    }

    private async Task OpenEditDialog()
    {
        if (_dynamicPlaylist is null) return;
        var parameters = new K7DialogParameters<DynamicPlaylistDialog>
        {
            { x => x.DynamicPlaylistId, _dynamicPlaylist.Id },
            { x => x.InitialTitle, _dynamicPlaylist.Title },
            { x => x.InitialDescription, _dynamicPlaylist.Description },
            { x => x.InitialMediaType, _dynamicPlaylist.MediaType },
            { x => x.InitialRuleFilter, _dynamicPlaylist.RuleFilter },
            { x => x.InitialLimit, _dynamicPlaylist.Limit },
            { x => x.InitialOrderBy, _dynamicPlaylist.OrderBy },
            { x => x.InitialOrderDescending, _dynamicPlaylist.OrderDescending }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<DynamicPlaylistDialog>(L["EditDialogTitle"], parameters, options);
        var result = await dialog.Result;
        if (result is { Canceled: false })
        {
            await EvaluateAsync();
        }
    }

    private async Task ConfirmDelete()
    {
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteDialogTitle"],
            $"{S["Delete"]} \u00ab {_dynamicPlaylist?.Title} \u00bb ?",
            yesText: S["Delete"], danger: true, cancelText: S["Cancel"]);
        if (result == true)
        {
            try
            {
                await K7ServerService.DeleteDynamicPlaylistAsync(PlaylistId);
                Snackbar.Add(L["DeleteSuccess"], K7Severity.Success);
                NavigationManager.NavigateTo("/my-space/playlists");
            }
            catch { Snackbar.Add(L["DeleteError"], K7Severity.Error); }
        }
    }

    private string BuildRulesDescription(DynamicPlaylistDto sp)
    {
        var items = sp.RuleFilter.Items.OfType<ConditionRuleItemDto>().ToList();
        if (items.Count == 0) return L["NoRules"];

        var condition = sp.RuleFilter.MatchCondition == RuleMatchCondition.All
            ? L["MatchAnd"].Value
            : L["MatchOr"].Value;
        var rules = items.Select(r =>
        {
            var field = RuleFieldLocalization.GetFieldLabel(r.Field, FieldL, FieldL);
            var op = GetOperatorLabel(r.Operator);
            return string.IsNullOrEmpty(r.Value)
                ? $"{field} {op}"
                : string.Format(L["RuleWithValue"], field, op, r.Value);
        });

        var desc = string.Join(condition, rules);
        if (sp.Limit.HasValue)
            desc += string.Format(L["LimitSuffix"], sp.Limit);
        return desc;
    }

    private string GetOperatorLabel(RuleOperator op) => op switch
    {
        RuleOperator.Equals => OpL["OpEquals"],
        RuleOperator.NotEquals => OpL["OpNotEquals"],
        RuleOperator.Contains => OpL["OpContains"],
        RuleOperator.NotContains => OpL["OpNotContains"],
        RuleOperator.GreaterThan => OpL["OpGreaterThan"],
        RuleOperator.LessThan => OpL["OpLessThan"],
        RuleOperator.GreaterThanOrEqual => OpL["OpGreaterThanOrEqual"],
        RuleOperator.LessThanOrEqual => OpL["OpLessThanOrEqual"],
        RuleOperator.BeginsWith => OpL["OpBeginsWith"],
        RuleOperator.EndsWith => OpL["OpEndsWith"],
        RuleOperator.InLast => OpL["OpInLast"],
        RuleOperator.IsEmpty => OpL["OpIsEmpty"],
        RuleOperator.IsNotEmpty => OpL["OpIsNotEmpty"],
        _ => op.ToString()
    };

    private static string FormatTotalDuration(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds);
        return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours} h {ts.Minutes:00} min" : $"{ts.Minutes} min";
    }

    private string GetItemLabel(MediaType mediaType) => mediaType switch
    {
        MediaType.MusicTrack => S["Tracks"],
        MediaType.Movie => L["Movies"],
        MediaType.SerieEpisode => L["Episodes"],
        _ => L["Items"]
    };

    private string FormatRelativeTime(DateTimeOffset dateTime)
    {
        var diff = DateTimeOffset.UtcNow - dateTime;
        if (diff.TotalMinutes < 1) return L["RelativeJustNow"];
        if (diff.TotalMinutes < 60) return string.Format(L["RelativeMinutes"], (int)diff.TotalMinutes);
        if (diff.TotalHours < 24) return string.Format(L["RelativeHours"], (int)diff.TotalHours);
        return string.Format(L["RelativeDays"], (int)diff.TotalDays);
    }
}
