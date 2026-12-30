using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.PersonRoles;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

public partial class SerieSeason : IAsyncDisposable
{
    [Inject] private K7HubClient K7HubClient { get; set; } = default!;
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Inject] private IMediaIssueAccess IssueAccess { get; set; } = default!;

    /// <summary>
    /// The immersive page (the episode in focus on the whole screen, the episodes in a
    /// carousel) instead of the list: always on TV, elsewhere when the appearance asks for it.
    /// </summary>
    private bool Immersive => SeasonLayout == SeasonPageLayout.Carousel;

    /// <summary>Under the title of the season: the episodes as a grid of cards instead of a list.</summary>
    private bool EpisodesGrid => SeasonLayout == SeasonPageLayout.Grid;

    private SeasonPageLayout SeasonLayout => SkinClasses.SeasonLayout(
        ThemeService.Settings,
        _isTv ? DeviceType.TV : _isPhone ? DeviceType.Phone : DeviceType.Desktop);

    private LiteSerieEpisodeDto? EpisodeToPlay => SeriePlaybackHelper.PickEpisodeToPlay(_episodes);

    /// <summary>Number of episodes, years, total length and how many were watched.</summary>
    private string FactsText
    {
        get
        {
            var years = _episodes.Select(EpisodeDisplayHelper.GetAirDate).OfType<DateOnly>().Select(d => d.Year).ToList();
            var minutes = _episodes.Sum(EpisodeDisplayHelper.GetMinutes);
            var watched = _episodes.Count(e => e.UserState?.IsCompleted == true);
            return string.Join(", ", new string?[]
            {
                _episodes.Count == 1 ? L["OneEpisode"] : string.Format(L["Episodes"], _episodes.Count),
                years.Count == 0 ? null
                    : years.Min() == years.Max() ? years.Min().ToString()
                    : string.Format(L["Years"], years.Min(), years.Max()),
                minutes > 0 ? EpisodeDisplayHelper.FormatMinutes(minutes) : null,
                watched > 0 ? string.Format(L[watched == 1 ? "OneWatched" : "Watched"], watched) : null
            }.Where(fact => fact is not null));
        }
    }

    private string SeasonName(int seasonNumber) =>
        seasonNumber == 0 ? L["Specials"] : string.Format(L["SeasonNumber"], seasonNumber);

    // A season not started yet, or watched to its end, plays from its first episode: no need to say which.
    private string PlayLabel(LiteSerieEpisodeDto episode, bool brief = false) =>
        _canResumePlayback && SeriePlaybackHelper.IsInProgress(episode) ? string.Format(L[brief ? "ResumeEpisodeBrief" : "ResumeEpisode"], episode.EpisodeNumber)
        : episode.Id == _episodes.FirstOrDefault(SeriePlaybackHelper.IsPlayable)?.Id ? S["Play"]
        : string.Format(L[brief ? "PlayEpisodeBrief" : "PlayEpisode"], episode.EpisodeNumber);

    private string EpisodeHref(LiteSerieEpisodeDto episode) =>
        $"/series/{SerieId}/seasons/{SeasonNumber}/episodes/{episode.EpisodeNumber}";

    // A TV has no page for one episode: there, picking an episode plays it.
    private EventCallback EpisodeActivated(LiteSerieEpisodeDto episode) =>
        _isTv ? EventCallback.Factory.Create(this, () => PlayEpisodeAsync(episode)) : default;

    [Parameter]
    public required string SerieId { get; set; }

    [Parameter]
    public int SeasonNumber { get; set; }

    private SerieSeasonDto? _season;
    private string? _serieOriginalLanguage;
    private string? _backdropUrl;
    private string? _backdropHighResUrl;
    private string? _dominantColor;
    private string? _logoUrl;
    private List<LiteSerieEpisodeDto> _episodes = [];
    private int? _previousSeasonNumber;
    private int? _nextSeasonNumber;
    private List<int> _allSeasonNumbers = [];
    private string _pageTitle = "";
    private bool _loading = true;
    private bool _canRate;
    private bool _canSetWatchState;
    private bool _canResumePlayback;
    private int? _seasonUserRating;
    private string? _focusEpisodeFragment;
    private bool _isTv;
    private bool _isPhone;
    private LiteSerieEpisodeDto? _focusedEpisode;
    private MediaPageBackdrop? _tvBackdrop;
    private SerieSeasonTvHero? _tvHero;
    private SerieSeasonTvCast? _tvCast;
    private Carousel? _tvCarousel;
    private ElementReference _seasonTvRoot;
    private bool _seasonTvScrollInitialized;
    private bool _isFederated;
    private bool _canReportIssues;
    private bool _isAdmin;
    private int? _pendingCarouselScrollIndex;
    private Guid? _tvInitialFocusEpisodeId;
    private string? _episodeCarouselKey;
    private readonly Dictionary<Guid, MediaCardViewModel> _episodeCardModels = [];
    private readonly Dictionary<Guid, IReadOnlyList<LitePersonRoleDto>> _episodeCastCache = [];
    private readonly SuppressRenderEventHandler _silentFocus = new();
    private IReadOnlyList<PersonRoleDisplayHelper.GroupedDisplay> _focusedEpisodeDisplayableCast = [];
    private Guid? _castLoadEpisodeId;
    private CancellationTokenSource? _castLoadCts;
    private DebouncedActionRunner? _progressRefreshRunner;
    private bool _refreshSeasonOnPlayerHide;
    private int? _restoreEpisodeNumberAfterPlayerHide;
    // Wait until episode focus settles. Applying cast on every D-pad step rebuilds the
    // below carousel and stalls Embla episode navigation.
    private const int CastUpdateDebounceMs = 400;

    private bool HasDisplayableCast => _focusedEpisodeDisplayableCast.Count > 0;

    protected override void OnInitialized()
    {
        _progressRefreshRunner = new DebouncedActionRunner(
            RefreshProgressFromHubAsync,
            InvokeAsync,
            delayMs: 800);
        K7HubClient.MediaIndexedFilesUpdated += OnMediaIndexedFilesUpdated;
        K7HubClient.ProgressUpdated += OnProgressUpdated;
        PlayerService.IsVisibleChanged += OnPlayerVisibilityChanged;

        if (DeviceService.CachedDeviceType is { } cached)
        {
            _isTv = cached == DeviceType.TV;
            _isPhone = cached == DeviceType.Phone;
        }

        ThemeService.ThemeOnChange += OnAppearanceChanged;
    }

    private void OnMediaIndexedFilesUpdated(Guid mediaId, Guid libraryId)
    {
        if (_season is null)
            return;

        if (mediaId != _season.Id && !_episodes.Any(e => e.Id == mediaId))
            return;

        // An episode file was just probed: silently reload the season so playback
        // becomes available without user action.
        InvokeAsync(() => ReloadSeasonAsync(bypassCache: true)).FireAndForget();
    }

    private void OnProgressUpdated(Guid mediaId, double progressPercentage, bool isCompleted, MediaType mediaType)
    {
        if (_season is null)
            return;

        if (mediaId != _season.Id && !_episodes.Any(e => e.Id == mediaId))
            return;

        // Ignore self-echo while this client is reporting progress (avoids a brief "watched"
        // flash when the player emits a bogus short duration on start). Season badges catch
        // up via OnPlayerVisibilityChanged after the player closes.
        if (PlaybackProgressTracker.CurrentMediaId == mediaId)
            return;

        _progressRefreshRunner?.Schedule();
    }

    private void OnPlayerVisibilityChanged()
    {
        if (PlayerService.IsVisible || !_refreshSeasonOnPlayerHide)
            return;

        _refreshSeasonOnPlayerHide = false;
        _progressRefreshRunner?.Schedule();
    }

    private async Task RefreshProgressFromHubAsync() =>
        await ReloadSeasonAsync(bypassCache: true);

    protected override async Task OnParametersSetAsync()
    {
        _loading = true;
        _backdropUrl ??= MediaBackdropMemory.Find(SerieId);
        _dominantColor ??= MediaBackdropMemory.FindColor(SerieId);
        _canReportIssues = await IssueAccess.CanReportAsync();
        _isAdmin = await FeatureAccess.GetRoleAsync() == Roles.Administrator;
        _focusEpisodeFragment = null;
        _restoreEpisodeNumberAfterPlayerHide = null;
        _focusedEpisodeDisplayableCast = [];
        _castLoadEpisodeId = null;
        _seasonTvScrollInitialized = false;
        _tvInitialFocusEpisodeId = null;
        _episodeCardModels.Clear();
        _episodeCarouselKey = null;
        var seasonDeviceType = await DeviceService.GetDeviceTypeAsync();
        _isTv = seasonDeviceType == DeviceType.TV;
        _isPhone = seasonDeviceType == DeviceType.Phone;
        _canRate = await FeatureAccess.HasCapabilityAsync(Capability.CanRate);
        _canResumePlayback = await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback);
        _canSetWatchState = await WatchStateActions.CanSetWatchStateAsync(FeatureAccess);

        var serieMedia = await k7ServerService.GetMediaAsync(Guid.Parse(SerieId));
        if (serieMedia is not SerieDto serie)
        {
            _loading = false;
            return;
        }

        _serieOriginalLanguage = serie.OriginalLanguage;

        // The theme song downloads alongside the season/episode fetches instead of holding
        // first paint behind the MP3 transfer.
        ThemeSongPlaybackHelper.TryStartAsync(
            serie.Id,
            serie.HasThemeSong,
            k7ServerService,
            UserPreferencesService,
            AmbientThemeService,
            AudioPlayerService,
            PlayerService,
            DeviceStorageService).FireAndForget();

        var backdropPicture = serie.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop);
        (_backdropUrl, _backdropHighResUrl) = MetadataPictureDisplayHelper.ResolveAdaptiveBackdropUrls(
            backdropPicture,
            apiClient);
        _dominantColor = backdropPicture?.DominantColor;
        MediaBackdropMemory.Remember(SerieId, _backdropUrl, _dominantColor);
        // The picture does not wait for the episodes.
        StateHasChanged();

        _logoUrl = apiClient.GetAbsoluteUri(
            serie.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Logo)
                ?.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri;

        var seasonSummary = serie.Seasons?
            .OrderBy(s => s.SeasonNumber)
            .ToList() ?? [];

        var currentIndex = seasonSummary.FindIndex(s => s.SeasonNumber == SeasonNumber);
        if (currentIndex < 0)
        {
            _loading = false;
            return;
        }

        // Prev/next skip seasons with no playable episodes, but keep the current season
        // resolvable for history deep links even when all its files were removed.
        var navigableSeasons = seasonSummary
            .Where(s => s.EpisodeCount > 0 || s.SeasonNumber == SeasonNumber)
            .ToList();
        var navigableIndex = navigableSeasons.FindIndex(s => s.SeasonNumber == SeasonNumber);

        _previousSeasonNumber = navigableIndex > 0 ? navigableSeasons[navigableIndex - 1].SeasonNumber : null;
        _nextSeasonNumber = navigableIndex >= 0 && navigableIndex < navigableSeasons.Count - 1
            ? navigableSeasons[navigableIndex + 1].SeasonNumber
            : null;
        _allSeasonNumbers = navigableSeasons.Select(s => s.SeasonNumber).ToList();

        var seasonMedia = await k7ServerService.GetMediaAsync(seasonSummary[currentIndex].Id);
        if (seasonMedia is SerieSeasonDto seasonDto)
        {
            _season = seasonDto;
            _seasonUserRating = GetUserRating(seasonDto.Ratings);

            var allEpisodes = (seasonDto.Episodes ?? [])
                .OrderBy(e => e.EpisodeNumber)
                .ToList();

            var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
            if (!string.IsNullOrEmpty(uri.Fragment))
                _focusEpisodeFragment = uri.Fragment;

            var focusEpisodeNumber = ParseEpisodeFragment(_focusEpisodeFragment);
            _episodes = allEpisodes
                .Where(e => SeriePlaybackHelper.IsPlayable(e)
                    || (focusEpisodeNumber is int n && e.EpisodeNumber == n))
                .ToList();

            _isFederated = _episodes.Count > 0
                && _episodes.All(e => e.IndexedFileId is null && e.RemoteIndexedFileId is not null);

            _pageTitle = SeasonNumber == 0
                ? $"{serie.Title} - {L["Specials"]}"
                : $"{serie.Title} - {string.Format(L["SeasonNumber"], SeasonNumber)}";

            _episodeCarouselKey = string.Join(',', _episodes.Select(e => e.Id));
        }

        // Set the episode the immersive page opens on
        if (Immersive && _episodes.Count > 0)
        {
            var targetEpNumber = ParseEpisodeFragment(_focusEpisodeFragment);
            _focusedEpisode = (targetEpNumber is not null
                ? _episodes.FirstOrDefault(e => e.EpisodeNumber == targetEpNumber)
                : null) ?? _episodes[0];
            _tvInitialFocusEpisodeId = _focusedEpisode.Id;
            ScheduleFocusedEpisodeCastUpdate(_focusedEpisode);
        }

        if (_season is not null)
            PerfTrace.Mark("Season", "data");

        _loading = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_loading && _season is not null)
            PerfTrace.Mark("Season", "ready");

        if (Immersive && _season is not null && !_loading)
        {
            try
            {
                // Only a remote scrolls by zones: a mouse or a finger scrolls the page as usual.
                if (_isTv && !_seasonTvScrollInitialized)
                    _seasonTvScrollInitialized = await TvDetailScrollJs.TryInitAsync(JSRuntime, _seasonTvRoot);

                ApplyTvHeroVisuals(_focusedEpisode);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (_pendingCarouselScrollIndex is int pendingIndex && _tvCarousel is not null)
        {
            var index = pendingIndex;
            _pendingCarouselScrollIndex = null;
            try
            {
                await _tvCarousel.EnsureInitializedAsync();
                await _tvCarousel.ScrollToIndexAsync(index);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (_focusEpisodeFragment is not null)
        {
            // TV: wait until the episode carousel is in the tree. Clearing the fragment
            // earlier would leave focus on the target episode while Embla stays at snap 0.
            if (Immersive && _tvCarousel is null)
                return;

            var elementId = _focusEpisodeFragment.TrimStart('#');
            _focusEpisodeFragment = null;

            try
            {
                if (Immersive && _tvCarousel is not null)
                {
                    var targetEpNumber = ParseEpisodeFragment("#" + elementId);
                    if (targetEpNumber is not null)
                    {
                        var index = _episodes.FindIndex(e => e.EpisodeNumber == targetEpNumber);
                        if (index >= 0)
                        {
                            await _tvCarousel.EnsureInitializedAsync();
                            await _tvCarousel.ScrollToIndexAsync(index);
                            await JSRuntime.InvokeVoidAsync("K7.focusById", elementId, true);
                        }
                    }
                }
                else
                {
                    await JSRuntime.InvokeVoidAsync("K7.scrollToElement", elementId);
                    await JSRuntime.InvokeVoidAsync("K7.focusById", elementId);
                }
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }
    }

    private Dictionary<string, object>? GetEpisodeInitialFocusAttributes(LiteSerieEpisodeDto episode) =>
        _tvInitialFocusEpisodeId == episode.Id
            ? new Dictionary<string, object> { ["data-initial-focus"] = ".focusable" }
            : null;

    private static int? ParseEpisodeFragment(string? fragment)
    {
        if (fragment is null) return null;
        var raw = fragment.TrimStart('#');
        if (raw.StartsWith("ep-") && int.TryParse(raw[3..], out var num))
            return num;
        return null;
    }

    private string? GetEpisodeStillUrl(LiteSerieEpisodeDto episode, MetadataPictureSize? size = MetadataPictureSize.Medium)
    {
        if (episode.StillImageId is null) return null;
        return apiClient.GetAbsoluteUri(
            episode.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?.GetUri(size)?.OriginalString)?.AbsoluteUri;
    }

    private MediaCardViewModel GetEpisodeCardModel(LiteSerieEpisodeDto episode)
    {
        var progress = episode.UserState?.ProgressPercentage ?? 0;
        var watched = episode.UserState?.IsCompleted ?? false;
        if (_episodeCardModels.TryGetValue(episode.Id, out var existing))
        {
            existing.Progress = progress;
            existing.Watched = watched;
            return existing;
        }

        var model = new MediaCardViewModel
        {
            Id = episode.Id.ToString(),
            Kind = MediaCardKind.Episode,
            Title = episode.Title,
            AdditionalInformations = string.Format(L["EpisodeNumber"], episode.EpisodeNumber),
            PictureUrl = GetEpisodeStillUrl(episode),
            Progress = progress,
            Watched = watched,
            UserRating = episode.UserRating,
        };
        _episodeCardModels[episode.Id] = model;
        return model;
    }

    // The focus handler drives the hero, backdrop and cast imperatively: a page render per
    // D-pad step re-diffed every episode card for nothing.
    private EventCallback CreateSilentEpisodeFocusCallback(LiteSerieEpisodeDto episode) =>
        EventCallback.Factory.Create(_silentFocus, () => OnTvEpisodeFocus(episode));

    // With a mouse, the episode under the pointer is the one in focus.
    private EventCallback<Microsoft.AspNetCore.Components.Web.MouseEventArgs> CreateSilentEpisodeHoverCallback(LiteSerieEpisodeDto episode) =>
        EventCallback.Factory.Create<Microsoft.AspNetCore.Components.Web.MouseEventArgs>(_silentFocus, _ => OnTvEpisodeFocus(episode));

    // The layout setting changed while the page is open (here or on another device).
    private void OnAppearanceChanged() => InvokeAsync(() =>
    {
        if (Immersive && _focusedEpisode is null && _episodes.Count > 0)
        {
            _focusedEpisode = _episodes[0];
            _tvInitialFocusEpisodeId = _focusedEpisode.Id;
            ScheduleFocusedEpisodeCastUpdate(_focusedEpisode);
        }

        StateHasChanged();
    }).FireAndForget();

    private void OnTvEpisodeFocus(LiteSerieEpisodeDto episode)
    {
        if (_focusedEpisode?.Id == episode.Id)
            return;

        _focusedEpisode = episode;
        _tvHero?.ApplyFocusedEpisode(episode);
        ApplyTvHeroVisuals(episode);
        // Cast UI is deferred: never rebuild SerieSeasonTvCast on the episode focus path.
        ScheduleFocusedEpisodeCastUpdate(episode);
        SyncEpisodeAnchorInUrl(episode.EpisodeNumber);
    }

    private void ApplyTvHeroVisuals(LiteSerieEpisodeDto? episode)
    {
        if (episode is null)
        {
            _tvBackdrop?.ApplyFocusedImage(null);
            return;
        }

        var stillPicture = episode.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still);
        var url = GetEpisodeStillUrl(episode, MetadataPictureDisplayHelper.SizeForHeroBackdrop());
        var soft = MetadataPictureDisplayHelper.ShouldSoftenTvHeroBackdrop(MediaType.SerieEpisode, stillPicture);
        _tvBackdrop?.ApplyFocusedImage(url, soft);
        // The page of the episode opens on the same picture.
        if (!soft)
            MediaBackdropMemory.RememberEpisode(SerieId, SeasonNumber, episode.EpisodeNumber, url, stillPicture?.DominantColor);
    }

    private void SyncEpisodeAnchorInUrl(int episodeNumber)
    {
        try
        {
            _ = JSRuntime.InvokeVoidAsync("K7.replaceUrlHash", $"ep-{episodeNumber}");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }
    }

    private void ScheduleFocusedEpisodeCastUpdate(LiteSerieEpisodeDto episode)
    {
        _castLoadCts?.Cancel();
        _castLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _castLoadCts = cts;
        ApplyFocusedEpisodeCastWhenSettledAsync(episode, cts.Token).FireAndForget();
    }

    private async Task ApplyFocusedEpisodeCastWhenSettledAsync(
        LiteSerieEpisodeDto episode,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(CastUpdateDebounceMs, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_focusedEpisode?.Id != episode.Id)
            return;

        if (_episodeCastCache.TryGetValue(episode.Id, out var cached))
        {
            PublishFocusedEpisodeCast(episode.Id, cached);
            return;
        }

        await LoadFocusedEpisodeCastAsync(episode, cancellationToken);
    }

    private async Task LoadFocusedEpisodeCastAsync(
        LiteSerieEpisodeDto episode,
        CancellationToken cancellationToken = default)
    {
        var loadId = episode.Id;
        _castLoadEpisodeId = loadId;

        MediaDto? media;
        try
        {
            media = await k7ServerService.GetMediaAsync(episode.Id);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested
            || _castLoadEpisodeId != loadId
            || _focusedEpisode?.Id != loadId)
        {
            return;
        }

        var roles = media is SerieEpisodeDto episodeDto
            ? episodeDto.PersonRoles ?? []
            : [];

        _episodeCastCache[loadId] = roles;
        PublishFocusedEpisodeCast(loadId, roles);
    }

    private void PublishFocusedEpisodeCast(Guid episodeId, IReadOnlyList<LitePersonRoleDto> roles)
    {
        if (_focusedEpisode?.Id != episodeId)
            return;

        var hadCast = HasDisplayableCast;
        ApplyFocusedEpisodeCast(roles);
        _tvCast?.ApplyCast(_focusedEpisodeDisplayableCast);

        // Focus no longer re-renders the page: refresh it when the scroll hint must appear or go.
        if (hadCast != HasDisplayableCast)
            StateHasChanged();
    }

    private void ApplyFocusedEpisodeCast(IReadOnlyList<LitePersonRoleDto> roles)
    {
        _focusedEpisodeDisplayableCast = PersonRoleDisplayHelper.GroupForCarousel(roles);
    }

    private Task OpenSeasonOverviewDialogAsync()
    {
        if (_season is null || string.IsNullOrWhiteSpace(_season.Overview))
            return Task.CompletedTask;

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters
        {
            { "ContentText", _season.Overview },
            { "ButtonText", S["Cancel"].Value }
        };
        return DialogService.ShowAsync<OverviewDialog>(L["Overview"], parameters, options);
    }

    private Task OpenSynopsisDialogAsync()
    {
        if (_focusedEpisode is null || string.IsNullOrWhiteSpace(_focusedEpisode.Overview)) return Task.CompletedTask;

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters
        {
            { "ContentText", _focusedEpisode.Overview },
            { "ButtonText", S["Cancel"].Value }
        };
        return DialogService.ShowAsync<OverviewDialog>(L["Overview"], parameters, options);
    }

    private async Task PlayEpisodeAsync(LiteSerieEpisodeDto episode, bool fromBeginning = false)
    {
        if (!SeriePlaybackHelper.IsPlayable(episode))
        {
            Snackbar.Add(S["MediaUnavailableDetail"], K7Severity.Info);
            return;
        }

        // Stamp #ep-N so Back from the episode page remounts the season on this row.
        SyncEpisodeAnchorInUrl(episode.EpisodeNumber);

        var episodeMedia = await k7ServerService.GetMediaAsync(episode.Id, bypassCache: true);
        if (episodeMedia is not SerieEpisodeDto episodeDto) return;

        await ThemeSongPlaybackHelper.InterruptAsync(AmbientThemeService, Guid.Parse(SerieId));

        double? startPosition = null;
        if (fromBeginning)
        {
            startPosition = 0;
        }
        else if (await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback)
            && episodeDto.UserState is { LastPlaybackPosition: >= 1, IsCompleted: false })
        {
            startPosition = episodeDto.UserState.LastPlaybackPosition;
        }

        // Try local file first, then remote
        var indexedFile = episodeDto.IndexedFiles?.FirstOrDefault();
        if (indexedFile is not null)
        {
            var videoMetadata = indexedFile.FileMetadata as VideoFileMetadataDto;
            if (videoMetadata is null)
            {
                // The file is indexed but not probed yet: tell the user instead of ignoring the click.
                Snackbar.Add(S["MediaPreparingPlayback"], K7Severity.Info);
                return;
            }

            PlaybackProgressTracker.StartTracking(episode.Id,
                await FeatureAccess.HasCapabilityAsync(Capability.CanReportPlaybackProgress),
                Guid.Parse(SerieId),
                indexedFile.Id);
            _refreshSeasonOnPlayerHide = true;
            // Phone WebView often resets the season list to the top when the native player closes.
            _restoreEpisodeNumberAfterPlayerHide = episode.EpisodeNumber;

            var episodeTitle = VideoPlayerTitleHelper.FormatEpisode(episodeDto);
            var coverUrl = GetEpisodeStillUrl(episode, MetadataPictureSize.Small);

            try
            {
                await PlayerService.PlayIndexedFileAsync(
                    indexedFile.Id,
                    videoMetadata.AudioTracks ?? [],
                    videoMetadata.SubtitleTracks,
                    videoResolution: videoMetadata.VideoResolution,
                    thumbnailsUrl: videoMetadata.Thumbnails?.Uri?.ToString(),
                    mediaId: episode.Id,
                    title: episodeTitle,
                    coverUrl: coverUrl,
                    startPosition: startPosition,
                    chapters: videoMetadata.Chapters,
                    durationSeconds: videoMetadata.Duration.TotalSeconds,
                    libraryId: indexedFile.LibraryId,
                    filePath: indexedFile.Path,
                    originalLanguage: _serieOriginalLanguage);
            }
            catch (Exception ex) when (PlaybackErrorHelper.IsMediaNotReady(ex))
            {
                // Cached metadata said the file was playable, but the server has not probed it yet.
                Snackbar.Add(S["MediaPreparingPlayback"], K7Severity.Info);
            }
            return;
        }

        // Federated episode - use remote file
        var remoteFile = episodeDto.RemoteIndexedFiles?.FirstOrDefault();
        if (remoteFile is null)
        {
            Snackbar.Add(S["MediaUnavailableDetail"], K7Severity.Info);
            return;
        }

        PlaybackProgressTracker.StartTracking(episode.Id,
            await FeatureAccess.HasCapabilityAsync(Capability.CanReportPlaybackProgress),
            Guid.Parse(SerieId));
        _refreshSeasonOnPlayerHide = true;
        _restoreEpisodeNumberAfterPlayerHide = episode.EpisodeNumber;

        var epTitle = VideoPlayerTitleHelper.FormatEpisode(episodeDto);
        var cover = GetEpisodeStillUrl(episode, MetadataPictureSize.Small);

        var details = await FederationService.GetRemoteFileDetailsAsync(remoteFile.Id);
        var remoteVideoMetadata = details?.FileMetadata as VideoFileMetadataDto;

        await PlayerService.PlayRemoteIndexedFileAsync(
            remoteFile.Id,
            remoteVideoMetadata?.AudioTracks ?? [],
            remoteVideoMetadata?.SubtitleTracks,
            videoResolution: remoteVideoMetadata?.VideoResolution,
            thumbnailsUrl: remoteVideoMetadata?.Thumbnails?.Uri?.ToString(),
            mediaId: episode.Id,
            title: epTitle,
            coverUrl: cover,
            startPosition: startPosition,
            originalLanguage: _serieOriginalLanguage);
    }

    private void GoToPreviousSeason()
    {
        if (_previousSeasonNumber is not null)
            NavigationManager.NavigateTo($"/series/{SerieId}/seasons/{_previousSeasonNumber}");
    }

    private void GoToNextSeason()
    {
        if (_nextSeasonNumber is not null)
            NavigationManager.NavigateTo($"/series/{SerieId}/seasons/{_nextSeasonNumber}");
    }

    private void GoToSeason(int seasonNumber)
    {
        if (seasonNumber != SeasonNumber)
            NavigationManager.NavigateTo($"/series/{SerieId}/seasons/{seasonNumber}");
    }

    private async Task DetectIntrosOutrosAsync()
    {
        if (_season is null)
            return;

        await k7ServerService.DetectMediaSegmentsAsync(_season.Id);
    }

    private IReadOnlyList<DownloadRequest> GetDownloadRequests()
    {
        return _episodes
            .Where(e => e.IndexedFileId.HasValue)
            .Select(e => new DownloadRequest
            {
                IndexedFileId = e.IndexedFileId!.Value,
                MediaId = e.Id,
                Title = e.Title ?? $"E{e.EpisodeNumber}",
                MediaType = MediaType.SerieEpisode,
                IsCacheItem = false
            })
            .ToList();
    }

    private async Task OpenEditMetadataDialogAsync()
    {
        if (_season is null) return;

        var parameters = new K7DialogParameters<EditMetadataDialog>
        {
            { x => x.Media, _season }
        };

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Large, FullWidth = true };
        var dialog = await DialogService.ShowAsync<EditMetadataDialog>(L["EditMetadata"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            var media = await k7ServerService.GetMediaAsync(_season.Id);
            if (media is SerieSeasonDto season)
            {
                _season = season;
            }
        }
    }

    private async Task MarkSeasonWatchedAsync()
    {
        if (_season is null)
            return;

        var success = await WatchStateActions.ApplyAsync(
            k7ServerService,
            CacheStore,
            DialogService,
            Snackbar,
            S,
            _season.Id,
            watched: true,
            WatchStateScope.Season,
            _episodes.Count);

        if (success)
            await ReloadSeasonAsync();
    }

    private async Task MarkSeasonUnwatchedAsync()
    {
        if (_season is null)
            return;

        var success = await WatchStateActions.ApplyAsync(
            k7ServerService,
            CacheStore,
            DialogService,
            Snackbar,
            S,
            _season.Id,
            watched: false,
            WatchStateScope.Season,
            _episodes.Count);

        if (success)
            await ReloadSeasonAsync();
    }

    private async Task OnEpisodeWatchStateChangedAsync(LiteSerieEpisodeDto episode)
    {
        var media = await k7ServerService.GetMediaAsync(episode.Id);
        if (media is SerieEpisodeDto updated)
        {
            var index = _episodes.FindIndex(e => e.Id == episode.Id);
            if (index >= 0)
            {
                _episodes[index] = _episodes[index] with { UserState = updated.UserState };
                if (_focusedEpisode?.Id == episode.Id)
                {
                    _focusedEpisode = _episodes[index];
                    _tvHero?.ApplyFocusedEpisode(_focusedEpisode);
                }
            }
        }

    }

    private async Task ReloadSeasonAsync(bool bypassCache = false)
    {
        if (_season is null)
            return;

        var media = await k7ServerService.GetMediaAsync(_season.Id, bypassCache: bypassCache);
        if (media is SerieSeasonDto season)
        {
            _season = season;
            _seasonUserRating = GetUserRating(season.Ratings);

            var focusEpisodeNumber = _focusedEpisode?.EpisodeNumber
                ?? ParseEpisodeFragment(_focusEpisodeFragment);
            _episodes = (season.Episodes ?? [])
                .OrderBy(e => e.EpisodeNumber)
                .Where(e => SeriePlaybackHelper.IsPlayable(e)
                    || (focusEpisodeNumber is int n && e.EpisodeNumber == n))
                .ToList();
            _episodeCarouselKey = string.Join(',', _episodes.Select(e => e.Id));
            _episodeCardModels.Clear();

            if (_focusedEpisode is not null)
            {
                var focusedId = _focusedEpisode.Id;
                var index = _episodes.FindIndex(e => e.Id == focusedId);
                if (index >= 0)
                {
                    _focusedEpisode = _episodes[index];
                    if (Immersive)
                    {
                        _pendingCarouselScrollIndex = index;
                        _tvHero?.ApplyFocusedEpisode(_focusedEpisode);
                        ApplyTvHeroVisuals(_focusedEpisode);
                    }
                }
            }

            if (!Immersive && _restoreEpisodeNumberAfterPlayerHide is int restoreNum)
            {
                _restoreEpisodeNumberAfterPlayerHide = null;
                _focusEpisodeFragment = $"#ep-{restoreNum}";
            }

            StateHasChanged();
        }
    }

    private static int? GetUserRating(IReadOnlyList<RatingDto>? ratings) =>
        ratings?.FirstOrDefault(r => r.Source == RatingSource.LocalUser)?.Value is double value
            ? (int)value
            : null;

    public async ValueTask DisposeAsync()
    {
        K7HubClient.MediaIndexedFilesUpdated -= OnMediaIndexedFilesUpdated;
        K7HubClient.ProgressUpdated -= OnProgressUpdated;
        PlayerService.IsVisibleChanged -= OnPlayerVisibilityChanged;
        ThemeService.ThemeOnChange -= OnAppearanceChanged;
        _progressRefreshRunner?.Dispose();
        _castLoadCts?.Cancel();
        _castLoadCts?.Dispose();
        _castLoadCts = null;

        if (!_seasonTvScrollInitialized)
            return;

        await TvDetailScrollJs.TryDisposeAsync(JSRuntime, _seasonTvRoot);
    }
}
