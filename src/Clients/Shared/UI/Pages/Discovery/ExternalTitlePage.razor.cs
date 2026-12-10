using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Components.Discovery;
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

    private const double MinPreviewVolume = 0.05;
    private const double FallbackPreviewVolume = 0.5;
    private const string PreviewModulePath = "./_content/K7.Clients.Shared.UI/js/trackPreview.js";
    private readonly CancellationTokenSource _disposal = new();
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
    private bool _discoverOff;
    private bool _wishesEnabled;
    private bool _busy;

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

    // The account may ask for seasons of the series: a tile it may ask for opens the dialog.
    private bool MayAskSeasons =>
        _title is { CanRequest: true } title
        && (title.RequestRights.Contains(MediaRequestRights.SerieSeason) || title.RequestRights.Contains(MediaRequestRights.SerieWhole))
        && title.QuotaRemaining is not 0;

    // The request section shows the latest request of the title, when the server lacks it (an artist always).
    private bool IsShownInRequestSection(MediaRequestDto request) =>
        _title?.Request?.Id == request.Id && (_title.CatalogMediaId is null || IsArtist);

    private bool HasBelowContent =>
        _title is { Tracks.Count: > 0 } or { Credits.Count: > 0 } or { Seasons.Count: > 0 } || _releaseGroups.Count > 0;

    protected override void OnInitialized()
    {
        HubClient.MediaRequestUpdated += OnMediaRequestUpdated;
        AudioPlayer.PlaybackStateChanged += OnPlayerStateChanged;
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

        try
        {
            // Wishes are a kind of collection: they follow the right to keep collections.
            _wishesEnabled = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
            _discoverOff = _mediaType is { } kind && !await DiscoversAsync(kind);
            if (!_discoverOff)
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

    // A preview is asked for by hand, on a page that has no volume control: the muted state a
    // movie or a song left behind must not make it silent. It plays at the volume of the player,
    // or at a middle one when that volume is down to nothing.
    private static double PreviewVolume(double playerVolume) =>
        double.IsFinite(playerVolume) && playerVolume >= MinPreviewVolume ? Math.Min(playerVolume, 1) : FallbackPreviewVolume;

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
            var volume = PreviewVolume(AudioPlayer.Volume);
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

    // The page of a title needs Discover of its kind, as the server does. An answer that cannot be
    // read leaves the read of the title to say what went wrong.
    private async Task<bool> DiscoversAsync(MediaType mediaType)
    {
        try
        {
            return (await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token)).Discovers(mediaType);
        }
        catch (HttpRequestException)
        {
            return true;
        }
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

    // A movie or an album is asked in one click, unless the account chooses among several
    // libraries; a series with seasons and an artist open the request dialog, which says what
    // is asked and where it goes.
    private Task OnRequestClickedAsync()
    {
        if (IsArtist)
            return OpenArtistDialogAsync();

        if (_title is { MediaType: MediaType.Serie, Seasons.Count: > 0 })
            return OpenSerieDialogAsync([]);

        // The dialog opens to choose the library among several, or the profile with the advanced right.
        if (_title is { Destinations.Count: > 0 } title
            && (title.CanChooseProfile || (title.Destinations.Count > 1 && title.Destinations.All(d => d.LockedReason is null))))
            return OpenLibraryDialogAsync();

        return RequestAsync();
    }

    private async Task OpenLibraryDialogAsync()
    {
        if (_title is null || _busy)
            return;

        var choice = await ShowRequestDialogAsync(new K7DialogParameters<MediaRequestDialog>
        {
            { x => x.MediaType, _title.MediaType },
            { x => x.Destinations, _title.Destinations },
            { x => x.CanChooseProfile, _title.CanChooseProfile }
        });
        if (choice is null || _title is null)
            return;

        var (mediaType, externalId) = (_title.MediaType, _title.ExternalId);
        await SendRequestAsync(() => DiscoveryService.CreateMediaRequestAsync(mediaType, externalId, choice.Options, _disposal.Token));
    }

    private Task RequestAsync() =>
        _title is null
            ? Task.CompletedTask
            : SendRequestAsync(() => DiscoveryService.CreateMediaRequestAsync(_title.MediaType, _title.ExternalId, _disposal.Token));

    private async Task OpenArtistDialogAsync()
    {
        if (_title is null || _busy)
            return;

        var choice = await ShowRequestDialogAsync(new K7DialogParameters<MediaRequestDialog>
        {
            { x => x.MediaType, MediaType.MusicArtist },
            { x => x.RequestRights, _title.RequestRights },
            { x => x.QuotaRemaining, _title.QuotaRemaining },
            { x => x.Destinations, _title.Destinations },
            { x => x.CanChooseProfile, _title.CanChooseProfile }
        });
        if (choice is null || _title is null)
            return;

        var externalId = _title.ExternalId;
        await SendRequestAsync(() => DiscoveryService.CreateArtistRequestAsync(externalId, choice.Options, _disposal.Token));
    }

    private async Task OpenSerieDialogAsync(IReadOnlyList<int> seasons)
    {
        if (_title is null || _busy)
            return;

        var choice = await ShowRequestDialogAsync(new K7DialogParameters<MediaRequestDialog>
        {
            { x => x.MediaType, MediaType.Serie },
            { x => x.Seasons, _title.Seasons },
            { x => x.Follows, _title.SerieFollows },
            { x => x.RequestRights, _title.RequestRights },
            { x => x.QuotaRemaining, _title.QuotaRemaining },
            { x => x.InitialSeasons, seasons },
            { x => x.Destinations, _title.Destinations },
            { x => x.CanChooseProfile, _title.CanChooseProfile }
        });
        if (choice is null || _title is null)
            return;

        var externalId = _title.ExternalId;
        if (choice.FollowOnly)
            await FollowAsync(externalId, choice.Options);
        else
            await SendRequestAsync(() => DiscoveryService.CreateSerieRequestAsync(externalId, choice.Options, _disposal.Token));
    }

    private async Task<MediaRequestChoice?> ShowRequestDialogAsync(K7DialogParameters<MediaRequestDialog> parameters)
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var title = string.Format(L["RequestSerieTitle"], _title?.Title);
        var dialog = await DialogService.ShowAsync<MediaRequestDialog>(title, parameters, options);
        var result = await dialog.Result;
        return result is { Canceled: false, Data: MediaRequestChoice choice } ? choice : null;
    }

    private async Task FollowAsync(string externalId, MediaRequestOptions options)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var result = await DiscoveryService.FollowSerieAsync(
                externalId,
                new SerieFollowRequest
                {
                    FollowUpcomingSeasons = options.FollowUpcomingSeasons,
                    FollowWhileWatching = options.FollowWhileWatching
                },
                _disposal.Token);
            if (result.Succeeded)
            {
                Snackbar.Add(
                    result.Follows!.Any(f => !f.IsActive) ? L["FollowStartedPending"] : L["FollowStarted"],
                    K7Severity.Success);
            }
            else
            {
                Snackbar.Add(
                    result.ErrorCode == MediaRequestErrorCodes.AlreadyRequested ? L["FollowExists"] : RefusalMessage(result.ErrorCode),
                    K7Severity.Warning);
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

    private async Task StopFollowAsync(SerieFollowDto follow)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await DiscoveryService.StopSerieFollowAsync(follow.Id, _disposal.Token);
            Snackbar.Add(L["FollowStopped"], K7Severity.Success);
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

    // "Seasons 2, 3" or "Whole series" beside a request for a series.
    private string? RequestedSeasons(MediaRequestDto request)
    {
        if (request.MediaType != MediaType.Serie)
            return null;

        return request.WholeSeries || request.Seasons.Count == 0
            ? L["RequestedWholeSeries"]
            : string.Format(L["RequestedSeasons"], string.Join(", ", request.Seasons));
    }

    private async Task SendRequestAsync(Func<Task<MediaRequestResult>> send)
    {
        if (_title is null || _busy)
            return;

        _busy = true;
        try
        {
            var result = await send();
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

    // Adds the voice of the account to a pending request of someone else.
    private async Task JoinAsync(MediaRequestDto request)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var result = await DiscoveryService.JoinMediaRequestAsync(request.Id, _disposal.Token);
            if (result.Succeeded)
            {
                Snackbar.Add(
                    result.Request!.Status == MediaRequestStatus.Pending ? L["JoinedPending"] : L["JoinedApproved"],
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
        MediaRequestErrorCodes.DestinationNotAvailable => L["ErrorDestinationNotAvailable"],
        MediaRequestErrorCodes.ProfileNotAvailable => L["ErrorProfileNotAvailable"],
        MediaRequestErrorCodes.NotPending => L["ErrorNotPending"],
        _ => L["ErrorNotAllowed"]
    };

    /// <summary>The releases of one kind on the page of an artist.</summary>
    private sealed record ReleaseGroup(string Kind, string Title, IReadOnlyList<ExternalTitleDto> Items);
}
