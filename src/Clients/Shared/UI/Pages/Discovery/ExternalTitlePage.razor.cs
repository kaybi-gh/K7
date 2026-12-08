using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class ExternalTitlePage : IDisposable
{
    /// <summary>How often the progress of an approved request is read again while the page is open.</summary>
    public static readonly TimeSpan ProgressRefreshInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long the addresses of the previews are played without being asked again: their
    /// service signs them for a quarter of an hour.
    /// </summary>
    public static readonly TimeSpan PreviewFreshness = TimeSpan.FromMinutes(10);

    private const string PreviewModulePath = "./_content/K7.Clients.Shared.UI/js/trackPreview.js";
    private const string ArtistOptionsFocusTarget = "[data-testid='artist-options'] .focusable";
    private const string RequestButtonFocusTarget =
        "[data-testid='external-title-request'], [data-tv-scroll-zone='actions'] .focusable";

    private readonly CancellationTokenSource _disposal = new();
    private readonly HashSet<string> _artistKinds = new(StringComparer.Ordinal) { MusicReleaseKinds.Album };
    private IReadOnlyList<ReleaseGroup> _releaseGroups = [];
    private IReadOnlyDictionary<int, string> _previews = new Dictionary<int, string>();
    private DotNetObjectReference<ExternalTitlePage>? _previewRef;
    private IJSObjectReference? _previewModule;
    private DateTimeOffset _previewsReadAt;
    private string? _previewSource;
    private string? _previewsFor;
    private int? _previewPosition;
    private ExternalTitleDetailsDto? _title;
    private MediaType? _mediaType;
    private Timer? _progressTimer;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _wishesEnabled;
    private bool _busy;
    private bool _artistOptionsOpen;
    private string? _pendingFocus;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private ICollectionService Collections { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private K7HubClient HubClient { get; set; } = default!;

    [Inject] private IDeviceService DeviceService { get; set; } = default!;

    [Inject] private IExternalLinkService ExternalLinkService { get; set; } = default!;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IAmbientThemeService AmbientThemeService { get; set; } = default!;

    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;

    [Inject] private IAudioPlayerService AudioPlayer { get; set; } = default!;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    /// <summary>The clock that tells how old the addresses of the previews are.</summary>
    public TimeProvider Time { get; set; } = TimeProvider.System;

    [Parameter] public string Kind { get; set; } = "";

    [Parameter] public string ExternalId { get; set; } = "";

    private string CatalogHref =>
        _title is { CatalogMediaId: { } mediaId } ? ExternalTitleRoutes.CatalogHref(_title.MediaType, mediaId) : "";

    private bool IsArtist => _title?.MediaType == MediaType.MusicArtist;

    // An album has no hero: its page is the one of an album of the catalog, which scrolls as a whole.
    private bool IsAlbum => _title?.MediaType == MediaType.MusicAlbum;

    // The lines about the quota and the request have something to say.
    private bool HasRequestState =>
        _title is { CanRequest: true, QuotaRemaining: not null }
        || (_title is { Request: not null } title && (title.CatalogMediaId is null || IsArtist));

    // What the switches of the artist panel say; the rights of the account may narrow it.
    private bool FollowChosen { get; set; }

    private bool UpcomingOnlyChosen { get; set; }

    // What the rights of the account let a request for an artist do.
    private bool MayRequestDiscography => _title?.RequestRights.Contains(MediaRequestRights.MusicDiscography) ?? false;

    private bool MayFollow => _title?.RequestRights.Contains(MediaRequestRights.MusicFollow) ?? false;

    // Without the discography, a request for an artist only follows what it releases next.
    private bool ArtistFollows => MayFollow && (FollowChosen || !MayRequestDiscography);

    private bool ArtistUpcomingOnly => ArtistFollows && (UpcomingOnlyChosen || !MayRequestDiscography);

    private bool HasBelowContent =>
        _title is { Tracks.Count: > 0 } or { Credits.Count: > 0 } || _releaseGroups.Count > 0;

    protected override void OnInitialized()
    {
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        AudioPlayer.PlaybackStateChanged += OnPlayerStateChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_pendingFocus is not { } target)
            return;

        // The options replace the button that opened them, and it comes back when they close:
        // without this the focus is left on an element that is gone.
        _pendingFocus = null;
        try
        {
            await SpatialNav.FocusFirstAsync(target);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException)
        {
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        var asked = (Kind, ExternalId);
        _mediaType = ExternalTitleRoutes.ParseKind(Kind);
        _isLoading = true;
        _title = null;
        _releaseGroups = [];

        _loadFailed = false;
        await StopPreviewAsync();
        _previews = new Dictionary<int, string>();
        _previewSource = null;
        _previewsFor = null;
        _artistOptionsOpen = false;
        FollowChosen = false;
        UpcomingOnlyChosen = false;

        try
        {
            // Wishes are a kind of collection: they follow the right to keep collections.
            _wishesEnabled = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // The address changed while the title was read: the newer read finishes the page.
        if (asked != (Kind, ExternalId))
            return;

        _isLoading = false;
        PerfTrace.Mark("ExternalTitle", "ready");

        // The previews are an extra read at another service: the page shows without them.
        if (_title is { MediaType: MediaType.MusicAlbum, Tracks.Count: > 0 })
            LoadPreviewsThenRenderAsync(_title.ExternalId).FireAndForget();
    }

    [JSInvokable]
    public Task OnPreviewEnded()
    {
        // One preview after the other plays the album through, thirty seconds a track.
        var next = _title?.Tracks
            .Where(track => track.Position > _previewPosition && _previews.ContainsKey(track.Position))
            .Select(track => (int?)track.Position)
            .FirstOrDefault();
        _previewPosition = null;
        return InvokeAsync(async () =>
        {
            if (next is { } position && !_disposal.IsCancellationRequested)
                await PlayPreviewAsync(position);

            StateHasChanged();
        });
    }

    [JSInvokable]
    public Task OnPreviewFailed()
    {
        _previewPosition = null;
        return InvokeAsync(StateHasChanged);
    }

    public void Dispose()
    {
        HubClient.MediaRequestUpdated -= OnMediaRequestUpdated;
        AudioPlayer.PlaybackStateChanged -= OnPlayerStateChanged;
        _progressTimer?.Dispose();
        _disposal.Cancel();
        _disposal.Dispose();

        // Leaving the page ends the preview. The module belongs to the app and stays loaded.
        if (_previewPosition is not null && _previewModule is { } module)
            StopModuleAsync(module).FireAndForget();

        _previewRef?.Dispose();
    }

    private static async Task StopModuleAsync(IJSObjectReference module)
    {
        try
        {
            await module.InvokeVoidAsync("stop");
        }
        catch (Exception ex) when (IsBenignJsFailure(ex))
        {
        }
    }

    private static bool IsBenignJsFailure(Exception ex) =>
        ex is JSDisconnectedException or ObjectDisposedException or JSException or InvalidOperationException or OperationCanceledException;

    private async Task LoadPreviewsThenRenderAsync(string externalId)
    {
        await LoadPreviewsAsync(externalId);
        if (!_disposal.IsCancellationRequested)
            StateHasChanged();
    }

    private async Task LoadPreviewsAsync(string externalId)
    {
        ExternalAlbumPreviewsDto? previews;
        try
        {
            previews = await DiscoveryService.GetAlbumPreviewsAsync(externalId, _disposal.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            return;
        }

        // The page moved to another album while the service answered.
        if (_title?.ExternalId != externalId)
            return;

        _previews = (previews?.Tracks ?? []).ToDictionary(track => track.Position, track => track.Url);
        _previewSource = previews?.Source;
        _previewsFor = externalId;
        _previewsReadAt = Time.GetUtcNow();
    }

    private Task TogglePreviewAsync(int position) =>
        _previewPosition == position ? StopPreviewAsync() : PlayPreviewAsync(position);

    private async Task PlayPreviewAsync(int position)
    {
        if (_title is not { } title)
            return;

        // An address read a while ago no longer plays: the previews are asked again first.
        if (_previewsFor != title.ExternalId || Time.GetUtcNow() - _previewsReadAt > PreviewFreshness)
            await LoadPreviewsAsync(title.ExternalId);

        if (!_previews.TryGetValue(position, out var url))
        {
            _previewPosition = null;
            return;
        }

        // One sound at a time: the music of the server gives way, and takes it back when started.
        if (AudioPlayer.PlaybackState is PlaybackState.Playing or PlaybackState.Buffering)
            AudioPlayer.Pause();

        _previewPosition = position;
        var started = false;
        try
        {
            _previewModule ??= await JSRuntime.InvokeAsync<IJSObjectReference>("import", _disposal.Token, PreviewModulePath);
            _previewRef ??= DotNetObjectReference.Create(this);
            var volume = AudioPlayer.IsMuted ? 0 : Math.Clamp(AudioPlayer.Volume, 0, 1);
            started = _previewModule is not null
                && await _previewModule.InvokeAsync<bool>("play", _disposal.Token, url, volume, _previewRef);
        }
        catch (Exception ex) when (IsBenignJsFailure(ex))
        {
        }

        if (!started && _previewPosition == position)
        {
            _previewPosition = null;
            if (!_disposal.IsCancellationRequested)
                Snackbar.Add(L["PreviewFailed"], K7Severity.Warning);
        }
    }

    private async Task StopPreviewAsync()
    {
        if (_previewPosition is null)
            return;

        _previewPosition = null;
        if (_previewModule is { } module)
            await StopModuleAsync(module);
    }

    private void OnPlayerStateChanged(PlaybackState state)
    {
        if (state == PlaybackState.Playing && _previewPosition is not null)
            InvokeAsync(async () =>
            {
                await StopPreviewAsync();
                StateHasChanged();
            }).FireAndForget();
    }

    private static string FormatDuration(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    // Under the name of an album: its year, how many tracks it has and how long they last.
    private List<string> AlbumFacts()
    {
        List<string> facts = [];
        if (_title is not { } title)
            return facts;

        if (title.ReleaseYear is { } year)
            facts.Add(year.ToString());

        if (title.Tracks.Count > 0)
            facts.Add(string.Format(L["TrackCount"], title.Tracks.Count));

        var seconds = title.Tracks.Sum(track => track.DurationSeconds ?? 0);
        if (seconds > 0)
            facts.Add(FormatTotalDuration(seconds));

        return facts;
    }

    private static string FormatTotalDuration(int totalSeconds)
    {
        var duration = TimeSpan.FromSeconds(totalSeconds);
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours} h {duration.Minutes:00} min"
            : $"{Math.Max(1, duration.Minutes)} min";
    }

    private async Task LoadAsync()
    {
        if (_mediaType is not { } mediaType)
        {
            _title = null;
            _releaseGroups = [];
            return;
        }

        // The page may move to another title before this one answers: a late answer is dropped.
        var externalId = ExternalId;
        try
        {
            var title = await DiscoveryService.GetExternalTitleAsync(mediaType, externalId, _disposal.Token);
            if (externalId != ExternalId || mediaType != _mediaType)
                return;

            _title = title;
            _loadFailed = false;
        }
        catch (HttpRequestException)
        {
            if (externalId != ExternalId || mediaType != _mediaType)
                return;

            // A refresh that fails leaves what the page already shows. Only a first read that
            // fails has nothing to show, and says so with a way to try again.
            _loadFailed = _title is null;
        }

        _releaseGroups = GroupReleases(_title);
        SyncProgressTimer();
    }

    // What an artist released, one row per kind, the kinds in the order a request lists them.
    private List<ReleaseGroup> GroupReleases(ExternalTitleDetailsDto? title)
    {
        if (title is null || title.Releases.Count == 0)
            return [];

        string[] kinds = [.. MusicReleaseKinds.Requestable, MusicReleaseKinds.Other];
        return
        [
            .. kinds
                .Select(kind => new ReleaseGroup(
                    kind,
                    ReleaseGroupTitle(kind),
                    [.. title.Releases.Where(release => (release.ReleaseKind ?? MusicReleaseKinds.Other) == kind)]))
                .Where(group => group.Items.Count > 0)
        ];
    }

    private string ReleaseGroupTitle(string kind) => kind switch
    {
        MusicReleaseKinds.Album => L["ReleasesAlbums"],
        MusicReleaseKinds.Ep => L["ReleasesEps"],
        MusicReleaseKinds.Single => L["ReleasesSingles"],
        _ => L["ReleasesOther"]
    };

    private string ReleaseKindLabel(string kind) => kind switch
    {
        MusicReleaseKinds.Ep => L["ReleasesEps"],
        MusicReleaseKinds.Single => L["ReleasesSingles"],
        _ => L["ReleasesAlbums"]
    };

    private LocalizedString KindLabel(ExternalTitleDto title) => title.MediaType switch
    {
        MediaType.Serie => L["KindSerie"],
        MediaType.MusicArtist => L["KindArtist"],
        MediaType.MusicAlbum => title.ReleaseKind switch
        {
            MusicReleaseKinds.Ep => L["KindEp"],
            MusicReleaseKinds.Single => L["KindSingle"],
            MusicReleaseKinds.Other => L["KindOtherRelease"],
            _ => L["KindAlbum"]
        },
        _ => L["KindMovie"]
    };

    // Under the name of an actor, who they play. Under the others, what they did.
    private string? CreditSubtitle(ExternalCreditDto credit) => credit.Job switch
    {
        ExternalCreditJobs.Director => L["JobDirector"],
        ExternalCreditJobs.Creator => L["JobCreator"],
        _ => credit.Character
    };

    private void SetArtistKind(string kind, bool wanted)
    {
        if (wanted)
            _artistKinds.Add(kind);
        else
            _artistKinds.Remove(kind);
    }

    // The download moves while the page is open: its progress is read again until it ends.
    private void SyncProgressTimer()
    {
        // The albums of an artist keep arriving after the first one closed its request.
        var follow = _title is { CatalogMediaId: null, Request.Status: MediaRequestStatus.Approved }
            || (IsArtist && _title?.Request is { } request
                && (request.Status == MediaRequestStatus.Approved
                    || (request.Status == MediaRequestStatus.Available && request.AvailableAlbumCount < request.AlbumCount)));
        if (!follow)
        {
            _progressTimer?.Dispose();
            _progressTimer = null;
            return;
        }

        _progressTimer ??= new Timer(
            _ => InvokeAsync(RefreshAsync).FireAndForget(),
            null,
            ProgressRefreshInterval,
            ProgressRefreshInterval);
    }

    private async Task RefreshAsync()
    {
        if (_disposal.IsCancellationRequested)
            return;

        try
        {
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        StateHasChanged();
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status)
    {
        if (mediaType == _mediaType && string.Equals(externalId, ExternalId, StringComparison.Ordinal))
            InvokeAsync(RefreshAsync).FireAndForget();
    }

    private async Task ToggleWishAsync()
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            if (_title.InWishes)
                await Collections.RemoveWishAsync(_title.MediaType, _title.ExternalId, _disposal.Token);
            else
                await Collections.AddWishAsync(_title.MediaType, _title.ExternalId, _disposal.Token);

            _title = _title with { InWishes = !_title.InWishes };
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Opens the picker of the wish collections, which can also make a new one.</summary>
    private async Task AddToCollectionAsync()
    {
        if (_title is null)
            return;

        var parameters = new K7DialogParameters<AddToCollectionDialog>
        {
            { x => x.MediaType, _title.MediaType },
            { x => x.ExternalId, _title.ExternalId }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AddToCollectionDialog>(L["AddToCollection"], parameters, options);
    }

    // The title has no media on the server, so there is no theme song of its own to interrupt.
    private Task OpenTrailerAsync() =>
        _title is null
            ? Task.CompletedTask
            : TrailerDialogHelper.OpenAsync(
                _title.Trailers,
                Guid.Empty,
                L["Trailer"],
                DeviceService,
                ExternalLinkService,
                DialogService,
                AmbientThemeService,
                UserPreferencesService,
                Snackbar,
                S,
                _disposal.Token);

    private Task OnRequestClickedAsync()
    {
        if (!IsArtist)
            return RequestAsync();

        _artistOptionsOpen = true;
        _pendingFocus = ArtistOptionsFocusTarget;
        return Task.CompletedTask;
    }

    private void CloseArtistOptions()
    {
        _artistOptionsOpen = false;
        _pendingFocus = RequestButtonFocusTarget;
    }

    private Task RequestAsync() =>
        _title is null
            ? Task.CompletedTask
            : SendRequestAsync(() => DiscoveryService.CreateMediaRequestAsync(_title.MediaType, _title.ExternalId, _disposal.Token));

    private Task RequestArtistAsync()
    {
        if (_title is null || _artistKinds.Count == 0)
            return Task.CompletedTask;

        var options = new MediaRequestOptions
        {
            ReleaseKinds = MusicReleaseKinds.Normalize(_artistKinds),
            FollowNewReleases = ArtistFollows,
            SkipBackCatalog = ArtistUpcomingOnly
        };
        return SendRequestAsync(() => DiscoveryService.CreateArtistRequestAsync(_title.ExternalId, options, _disposal.Token));
    }

    private async Task SendRequestAsync(Func<Task<MediaRequestResult>> send)
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            var result = await send();
            if (_artistOptionsOpen)
                CloseArtistOptions();
            if (result.Succeeded)
            {
                Snackbar.Add(
                    result.Request!.Status == MediaRequestStatus.Pending ? L["RequestSentPending"] : L["RequestSent"],
                    K7Severity.Success);
            }
            else
            {
                Snackbar.Add(RefusalMessage(result.ErrorCode), K7Severity.Warning);
            }

            await LoadAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task UnfollowAsync(MediaRequestDto request)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await DiscoveryService.UnfollowArtistAsync(request.Id, _disposal.Token);
            Snackbar.Add(L["Unfollowed"], K7Severity.Success);
            await LoadAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private string RefusalMessage(string? errorCode) => errorCode switch
    {
        MediaRequestErrorCodes.AlreadyInCatalog => L["ErrorAlreadyInCatalog"],
        MediaRequestErrorCodes.AlreadyRequested => L["ErrorAlreadyRequested"],
        MediaRequestErrorCodes.QuotaExceeded => L["ErrorQuotaExceeded"],
        _ => L["ErrorNotAllowed"]
    };

    /// <summary>The releases of one kind on the page of an artist.</summary>
    private sealed record ReleaseGroup(string Kind, string Title, IReadOnlyList<ExternalTitleDto> Items);
}
