using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Music;

public partial class PlaylistDetail
{
    // Server clamps page size to PagingDefaults.MaxPageSize (100).
    private const int PageSize = 100;

    [Parameter]
    public required string Id { get; set; }

    [Inject]
    private IAudioPlayerService Audio { get; set; } = default!;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    private PlaylistDto? _playlist;
    private List<PlaylistRowViewModel> _items = [];
    private IReadOnlyList<string> _headerPreviewUrls = [];
    private bool _loading = true;
    private bool _loadingItems = true;
    private bool _itemsComplete;
    private bool _canTrackProgress;
    private bool _canSetWatchState;
    private bool _showUnavailable;
    private CancellationTokenSource? _loadCts;
    private Task? _itemsLoadTask;

    private bool IsMusic => _playlist?.MediaType is MediaType.MusicTrack;

    private bool CanPlay => !_loadingItems && _items.Any(i => !i.IsUnavailable);

    /// <summary>The chosen cover, or the first picture of the mosaic.</summary>
    private string? ArtUrl =>
        ApiClient.GetAbsoluteUri(_playlist?.CoverPicture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri
            ?? _headerPreviewUrls.FirstOrDefault();

    private string? DominantColor => _playlist?.CoverPicture?.DominantColor;

    private string CountText => _playlist is null ? "" : $"{_playlist.ItemCount} {GetItemLabel(_playlist.MediaType)}";

    private double TotalDuration => _items.Sum(i => i.Duration);

    private string FactsText =>
        TotalDuration > 0 ? $"{CountText}, {FormatTotalDuration(TotalDuration)}" : CountText;

    protected override async Task OnParametersSetAsync()
    {
        _canTrackProgress = await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback);
        _canSetWatchState = await WatchStateActions.CanSetWatchStateAsync(FeatureAccess);

        _loading = true;
        _playlist = await K7ServerService.GetPlaylistAsync(Guid.Parse(Id));
        _loading = false;

        if (_playlist is not null)
            await LoadItemsAsync();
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

        var playlistId = Guid.Parse(Id);
        var pageNumber = 1;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var result = await K7ServerService.GetPlaylistItemsAsync(
                    playlistId, pageNumber, PageSize, _showUnavailable, cancellationToken);

                if (result?.Items is null || result.Items.Count == 0)
                    break;

                _items.AddRange(result.Items.Select(item => PlaylistRowViewModel.From(item, _playlist!.MediaType, ApiClient, S["Untitled"])));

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

    private async Task OnShowUnavailableChanged(bool value)
    {
        _showUnavailable = value;
        await LoadItemsAsync();
        StateHasChanged();
    }

    private Task ToggleShowUnavailableAsync() =>
        OnShowUnavailableChanged(!_showUnavailable);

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

    private async Task RemoveItem(PlaylistRowViewModel item)
    {
        try
        {
            await K7ServerService.RemovePlaylistItemAsync(Guid.Parse(Id), item.Id);
            _items.Remove(item);
            if (_playlist is not null)
                _playlist = _playlist with { ItemCount = _items.Count };
            _headerPreviewUrls = _items
                .Select(i => i.CoverUrl)
                .Where(url => !string.IsNullOrEmpty(url))
                .Cast<string>()
                .Take(4)
                .ToList();
        }
        catch
        {
            Snackbar.Add(L["DeleteError"], K7Severity.Error);
        }
    }

    private async Task OpenEditDialog()
    {
        if (_playlist is null) return;

        var parameters = new K7DialogParameters<EditPlaylistDialog>
        {
            { x => x.PlaylistId, _playlist.Id },
            { x => x.Title, _playlist.Title },
            { x => x.Description, _playlist.Description },
            { x => x.MediaType, _playlist.MediaType },
            { x => x.VisibilityScope, _playlist.VisibilityScope },
            { x => x.CoverPictureId, _playlist.CoverPicture?.Id }
        };

        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<EditPlaylistDialog>(L["EditDialogTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            _playlist = await K7ServerService.GetPlaylistAsync(Guid.Parse(Id));
            await LoadItemsAsync();
        }
    }

    private async Task ConfirmDelete()
    {
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteDialogTitle"],
            $"{S["Delete"]} \u00ab {_playlist?.Title} \u00bb ?",
            yesText: S["Delete"], danger: true, cancelText: S["Cancel"]);

        if (result == true)
        {
            try
            {
                await K7ServerService.DeletePlaylistAsync(Guid.Parse(Id));
                Snackbar.Add(L["DeleteSuccess"], K7Severity.Success);
                NavigationManager.NavigateTo("/my-space/playlists");
            }
            catch
            {
                Snackbar.Add(L["DeleteError"], K7Severity.Error);
            }
        }
    }

    private static string FormatTotalDuration(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours} h {ts.Minutes:00} min";
        return $"{ts.Minutes} min";
    }

    private string GetItemLabel(MediaType mediaType) => mediaType switch
    {
        MediaType.MusicTrack => S["Tracks"],
        MediaType.Movie => L["Movies"],
        MediaType.SerieEpisode => L["Episodes"],
        _ => L["Items"]
    };

    private IReadOnlyList<DownloadRequest> GetDownloadRequests()
    {
        return _items
            .Where(i => i.IndexedFileId.HasValue)
            .Select(i => new DownloadRequest
            {
                IndexedFileId = i.IndexedFileId!.Value,
                MediaId = i.MediaId,
                Title = i.Title,
                Artist = i.ArtistName,
                AlbumTitle = i.AlbumTitle,
                CoverUrl = i.CoverUrl,
                MediaType = _playlist?.MediaType ?? MediaType.MusicTrack,
                IsCacheItem = false
            })
            .ToList();
    }
}
