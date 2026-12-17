using K7.Clients.Shared.UI.Serialization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI;
using K7.Server.Domain.Enums;
using K7.Shared.QueryBuilders;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Players;

public partial class VideoPlayer : IAsyncDisposable
{
    private ElementReference _player;
    private ElementReference _videoContainer;
    private DotNetObjectReference<VideoPlayer>? _dotNetRef;
    private bool _isInitialized;
    private bool _initInProgress;
    private bool _playPending;
    private bool _sourceApplyPending;
    private string? _lastPlayerId;
    private bool _syncPlaySidebarOpen;
    private CancellationTokenSource? _durationWaitCts;
    private bool _webControlsWired;
    private bool _webPipelineActive;
    // HLS index.m3u8 exposes duration before segment 0 exists; wait for real media progress.
    // Applies to Web Video.js only. Native LibVLC / MediaElement has no idle watchdog.
    private static readonly TimeSpan DurationReadyTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan WindowsWebDurationReadyTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan RecoveryRoundTimeout = TimeSpan.FromSeconds(30);
    private const int MaxWebRecoveryRounds = 3;
    private const int MediaErrDecode = 3;
    // Video.js MEDIA_ERR_SRC_NOT_SUPPORTED - hard failure only, not network stalls while burn-in runs.
    private const int MediaErrSrcNotSupported = 4;
    private DateTime _lastHardPlayerErrorReportUtc = DateTime.MinValue;
    private readonly List<(string Name, int Bitrate)> _ladderLevels = [];
    private int _abrIndex = -1;
    private DateTime _lastAbrSwitchUtc = DateTime.MinValue;
    private string? _lastHardPlayerErrorReportKey;
    private double? _webPlaybackClock;
    private DateTime _webClockAdvancedUtc = DateTime.MinValue;
    private static readonly TimeSpan HardPlayerErrorReportDedupeWindow = TimeSpan.FromSeconds(30);
    
    [Parameter] public string SourceUri { get; set; } = string.Empty;
    [Parameter] public string SourceMimeType { get; set; } = string.Empty;
    [Parameter] public string? ThumbnailsSource { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (UsesWebVideoPlayer())
        {
            if (PlayerService.IsVisible && !_isInitialized && !_initInProgress)
            {
                _initInProgress = true;
                try
                {
                    var pendingSeek = PlayerService.Source?.PendingSeekTime;
                    // Always request autoplay when we intend to resume after a pipeline switch /
                    // quality change. changeSourceAndSeek also calls play() after seek.
                    var options = new VideoJsInitOptions
                    {
                        // K7's own VideoPlayerControlsOverlay is the only UI; never let video.js render its default control bar.
                        Controls = false,
                        Volume = PlayerService.Volume,
                        Muted = PlayerService.IsMuted,
                        Autoplay = _playPending
                    };

                    _dotNetRef ??= DotNetObjectReference.Create(this);
                    await PlaybackAssetLoader.EnsureAsync(JSRuntime);

                    await JSRuntime.InvokeVoidAsync("initVideoJs", _player.Id, _player, _videoContainer, options, _dotNetRef);

                    _isInitialized = true;
                    _lastPlayerId = _player.Id;
                    await ApplySubtitleStyleAsync();
                    await ApplyWebPlayerVolumeAsync();

                    var shouldPlay = _playPending;
                    if (pendingSeek is double seekTime && !string.IsNullOrEmpty(SourceUri))
                    {
                        _playPending = false;
                        _sourceApplyPending = false;
                        var subtitleSlug = ResolveActiveSubtitleSlug();
                        await JSRuntime.InvokeVoidAsync(
                            "changeSourceAndSeek",
                            _player.Id,
                            SourceUri,
                            SourceMimeType,
                            seekTime,
                            // Video.js VHS disables EXT-X-MEDIA subs on the first segment
                            // error (503 while VTT extracts). Use full sidecar VTT instead.
                            null);
                        // The playlist EXT-X-START now owns this seek; a later Play() must
                        // not treat it as still pending.
                        if (PlayerService.Source is not null)
                            PlayerService.Source.PendingSeekTime = null;
                        // Sidecar fetch retries 503 for seconds; do not gate A/V start on it.
                        ApplyVideoJsSidecarSubtitleAsync(subtitleSlug).FireAndForget();
                        await ApplyRenditionLockAsync();
                    }
                    else if (_sourceApplyPending || !string.IsNullOrEmpty(SourceUri))
                    {
                        _sourceApplyPending = false;
                        var source = PlayerService.Source;
                        if (source?.Url is not null)
                            await ApplySourceAsync(source);
                    }

                    // changeSourceAndSeek / changeSource already call play(), but WebView2 can
                    // drop the first attempt when the gesture that selected quality is gone.
                    if (shouldPlay && !string.IsNullOrEmpty(_player.Id))
                    {
                        _playPending = false;
                        await JSRuntime.InvokeVoidAsync("play", _player.Id);
                    }
                }
                finally
                {
                    _initInProgress = false;
                }
            }
            else if (!PlayerService.IsVisible && _isInitialized)
            {
                await StopPgsOverlayAsync();
                if (!string.IsNullOrEmpty(_lastPlayerId))
                {
                    try
                    {
                        await JSRuntime.InvokeVoidAsync("disposeVideoJs", _lastPlayerId);
                    }
                    catch (JSDisconnectedException)
                    {
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }

                _isInitialized = false;
                _playPending = false;
                _sourceApplyPending = false;
                _lastPlayerId = null;
            }
        }
    }

    private RemotePlaybackHandler? _remotePlaybackHandler;

    protected override void OnInitialized()
    {
        PlayerService.SourceChanged += OnSourceChange;
        PlayerService.RenditionLockRequested += OnRenditionLockRequested;
        PlayerService.IsVisibleChanged += OnVisibilityChanged;
        PlayerService.PlaybackStartFailed += OnPlaybackStartFailed;
        RemoteControl.SessionChanged += OnRemoteSessionChanged;
        // Do not subscribe StateChanged here: 1 Hz position ticks re-render this host,
        // strip data-sn-layer-uid, and SpatialNav autoFocus yank focus back to play.
        // RemoteControlPanel / RemoteControlSeekClock own chrome + clock updates.
        SyncPlay.GroupUpdated += OnSyncPlayGroupUpdated;
        _remotePlaybackHandler = Services.GetService<RemotePlaybackHandler>();
        if (_remotePlaybackHandler is not null)
            _remotePlaybackHandler.HandoverChanged += OnHandoverChanged;

        _webPipelineActive = UsesWebVideoPlayer();
        UpdateWebVideoControlSubscription();
    }

    private void UpdateWebVideoControlSubscription()
    {
        var shouldWire = UsesWebVideoPlayer();
        if (shouldWire == _webControlsWired)
            return;

        if (shouldWire)
        {
            PlayerService.PlayRequested += PlayAsync;
            PlayerService.PauseRequested += PauseAsync;
            PlayerService.MuteRequested += MuteAsync;
            PlayerService.UnmuteRequest += UnmuteAsync;
            PlayerService.VolumeChangeRequested += SetVolumeAsync;
            PlayerService.PlaybackRateChangeRequested += SetPlaybackRateAsync;
            PlayerService.StopRequested += StopAsync;
            PlayerService.EnterFullScreenRequested += EnterFullScreenAsync;
            PlayerService.ExitFullScreenRequested += ExitFullScreenAsync;
            PlayerService.SeekRequested += SeekAsync;
            PlayerService.SwitchAudioTrackRequested += OnSwitchAudioTrack;
            PlayerService.SwitchSubtitleTrackRequested += OnSwitchSubtitleTrack;
            PlayerService.AspectRatioModeChangeRequested += OnAspectRatioModeChange;
            PlayerService.PlayerUxSettingsChanged += OnVideoPlayerUxSettingsChanged;
            _webControlsWired = true;
            return;
        }

        PlayerService.PlayRequested -= PlayAsync;
        PlayerService.PauseRequested -= PauseAsync;
        PlayerService.MuteRequested -= MuteAsync;
        PlayerService.UnmuteRequest -= UnmuteAsync;
        PlayerService.VolumeChangeRequested -= SetVolumeAsync;
        PlayerService.PlaybackRateChangeRequested -= SetPlaybackRateAsync;
        PlayerService.StopRequested -= StopAsync;
        PlayerService.EnterFullScreenRequested -= EnterFullScreenAsync;
        PlayerService.ExitFullScreenRequested -= ExitFullScreenAsync;
        PlayerService.SeekRequested -= SeekAsync;
        PlayerService.SwitchAudioTrackRequested -= OnSwitchAudioTrack;
        PlayerService.SwitchSubtitleTrackRequested -= OnSwitchSubtitleTrack;
        PlayerService.AspectRatioModeChangeRequested -= OnAspectRatioModeChange;
        PlayerService.PlayerUxSettingsChanged -= OnVideoPlayerUxSettingsChanged;
        _webControlsWired = false;
    }

    private void OnVideoPlayerUxSettingsChanged() => ApplySubtitleStyleAsync().FireAndForget();

    private void OnHandoverChanged() => InvokeAsync(() =>
    {
        StateHasChanged();
        SyncNativePlayerShellCss();
    });

    private void OnRemoteSessionChanged() => InvokeAsync(async () =>
    {
        StateHasChanged();
        SyncNativePlayerShellCss();
        if (RemoteControl.IsControlling)
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("K7.setNativePlayerActive", false, false);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
            {
            }
        }
    });

    // Raised from the host UI thread. On the GTK (maui-labs) host the Blazor renderer runs on
    // its own dispatcher thread, so a direct StateHasChanged throws and the shell is never
    // re-rendered (black .video-main left behind after closing an HLS session).
    private void OnVisibilityChanged() => InvokeAsync(() =>
    {
        if (!PlayerService.IsVisible)
            HideWebVideoSurface();
        else
            ShowWebVideoSurface();

        StateHasChanged();
        SyncNativePlayerShellCss();
    }).FireAndForget();

    private void ShowWebVideoSurface()
    {
        if (!UsesWebVideoPlayer())
            return;

        try
        {
            if (!string.IsNullOrEmpty(_lastPlayerId))
                _ = JSRuntime.InvokeVoidAsync("showVideoJs", _lastPlayerId);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }

    private void HideWebVideoSurface()
    {
        if (!UsesWebVideoPlayer())
            return;

        try
        {
            if (!string.IsNullOrEmpty(_lastPlayerId))
                _ = JSRuntime.InvokeVoidAsync("hideVideoJs", _lastPlayerId);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }

    private void SyncNativePlayerShellCss()
    {
        // On MAUI Native, hide app chrome so only the video overlay receives input.
        // Remote-control UI is Blazor - keep shell CSS off while IsControlling.
        if (DeviceService.GetClientType() != ClientType.Native)
            return;

        var active = PlayerService.IsVisible
            && !(RemoteControl.IsControlling && !RemoteControl.IsAudio)
            && _remotePlaybackHandler is not { HasPendingHandover: true };
        SetNativePlayerActiveAsync(active).FireAndForget();
    }

    private async Task SetNativePlayerActiveAsync(bool active)
    {
        try
        {
            await JSRuntime.InvokeVoidAsync(
                "K7.setNativePlayerActive",
                active,
                UsesWebVideoPlayer());
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }

    private async Task OnResumeHere()
    {
        var position = RemoteControl.Position;
        var mediaId = RemoteControl.MediaId;
        var title = RemoteControl.Title;
        var coverUrl = RemoteControl.CoverUrl;
        var indexedFileId = RemoteControl.IndexedFileId;

        // A Cast receiver keeps playing when K7 only lets go: stop it, the title moves here.
        if (RemoteControl.IsCastSession && Services.GetService<ICastOrchestrationService>() is { } castOrchestration)
            await castOrchestration.StopCastingAsync();

        await RemotePlayback.NotifyLocalTakeoverAsync(
            title,
            mediaId,
            indexedFileId,
            isAudio: false,
            coverUrl,
            position,
            RemoteControl.Duration);
        await RemoteControl.ReleaseControlAsync();

        if (mediaId is not Guid id)
            return;

        var mediaLoader = Services.GetService<ISyncPlayMediaLoader>();
        if (mediaLoader is null)
            return;

        await mediaLoader.LoadAndPlayMediaAsync(
            id,
            title,
            coverUrl,
            position > 1 ? position : null,
            indexedFileId: indexedFileId,
            audioTrackIndex: RemoteControl.SelectedAudioTrackIndex,
            subtitleTrackIndex: RemoteControl.SelectedSubtitleTrackIndex,
            playbackRate: RemoteControl.PlaybackRate > 0 ? RemoteControl.PlaybackRate : null,
            aspectRatio: RemoteControl.AspectRatio,
            volume: RemoteControl.Volume);
    }

    private void ToggleSyncPlaySidebar()
    {
        _syncPlaySidebarOpen = !_syncPlaySidebarOpen;
    }

    private void OnContainerKeyDown(KeyboardEventArgs e)
    {
        // This handler only fires for events originating in the sidebar
        // (overlay has @onkeydown:stopPropagation so its events don't bubble here).
        // Handle global player shortcuts so they work regardless of focus location.
        var code = string.IsNullOrEmpty(e.Code) ? e.Key : e.Code;
        switch (code)
        {
            case "Space" or " " or "MediaPlayPause" or "MediaPlay" or "MediaPause":
                if (PlayerService.PlaybackState == PlaybackState.Playing)
                    PlayerService.Pause();
                else
                    PlayerService.Play();
                break;
            case "KeyM" or "m" or "M":
                if (PlayerService.IsMuted) PlayerService.Unmute();
                else PlayerService.Mute();
                break;
            case "KeyF" or "f" or "F":
                if (PlayerService.IsFullScreen) PlayerService.ExitFullScreen();
                else PlayerService.EnterFullScreen();
                break;
            case "Escape" or "BrowserBack" or "GoBack":
                ToggleSyncPlaySidebar();
                break;
        }
    }

    private void OnSyncPlayGroupUpdated() => InvokeAsync(() =>
    {
        if (!SyncPlay.IsInGroup && _syncPlaySidebarOpen)
        {
            _syncPlaySidebarOpen = false;
        }

        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        _durationWaitCts?.Cancel();
        _durationWaitCts?.Dispose();
        _durationWaitCts = null;

        PlayerService.SourceChanged -= OnSourceChange;
        PlayerService.RenditionLockRequested -= OnRenditionLockRequested;
        PlayerService.IsVisibleChanged -= OnVisibilityChanged;
        PlayerService.PlaybackStartFailed -= OnPlaybackStartFailed;
        RemoteControl.SessionChanged -= OnRemoteSessionChanged;
        SyncPlay.GroupUpdated -= OnSyncPlayGroupUpdated;
        if (_remotePlaybackHandler is not null)
            _remotePlaybackHandler.HandoverChanged -= OnHandoverChanged;

        if (DeviceService.GetClientType() == ClientType.Native)
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("K7.setNativePlayerActive", false);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
            {
            }
        }

        if (_webControlsWired)
        {
            PlayerService.PlayRequested -= PlayAsync;
            PlayerService.PauseRequested -= PauseAsync;
            PlayerService.MuteRequested -= MuteAsync;
            PlayerService.UnmuteRequest -= UnmuteAsync;
            PlayerService.VolumeChangeRequested -= SetVolumeAsync;
            PlayerService.PlaybackRateChangeRequested -= SetPlaybackRateAsync;
            PlayerService.StopRequested -= StopAsync;
            PlayerService.EnterFullScreenRequested -= EnterFullScreenAsync;
            PlayerService.ExitFullScreenRequested -= ExitFullScreenAsync;
            PlayerService.SeekRequested -= SeekAsync;
            PlayerService.SwitchAudioTrackRequested -= OnSwitchAudioTrack;
            PlayerService.SwitchSubtitleTrackRequested -= OnSwitchSubtitleTrack;
            PlayerService.AspectRatioModeChangeRequested -= OnAspectRatioModeChange;
            PlayerService.PlayerUxSettingsChanged -= OnVideoPlayerUxSettingsChanged;
            _webControlsWired = false;
        }

        await DisposeWebPlayerAsync();

        _dotNetRef?.Dispose();
        _dotNetRef = null;
    }

    private async Task DisposeWebPlayerAsync()
    {
        _durationWaitCts?.Cancel();
        await StopPgsOverlayAsync();

        if (_isInitialized && !string.IsNullOrEmpty(_lastPlayerId))
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("disposeVideoJs", _lastPlayerId);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
            {
            }
        }

        _isInitialized = false;
        _initInProgress = false;
        _playPending = false;
        _sourceApplyPending = false;
        _lastPlayerId = null;
    }

    private async Task HandleWebPipelineTransitionAsync()
    {
        var useWeb = UsesWebVideoPlayer();
        if (useWeb == _webPipelineActive)
        {
            if (PlayerService.IsVisible && DeviceService.GetClientType() == ClientType.Native)
                await SetNativePlayerActiveAsync(true);

            return;
        }

        if (_webPipelineActive && !useWeb)
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("blankK7VideoSurfaces");
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
            {
            }

            await DisposeWebPlayerAsync();
        }

        if (!_webPipelineActive && useWeb)
        {
            _isInitialized = false;
            _initInProgress = false;
            if (!string.IsNullOrEmpty(PlayerService.Source?.Url))
                _sourceApplyPending = true;

            // Always resume after Direct -> HLS: quality pick is a user gesture but the
            // async WebView restore loses it, so we must re-issue play after init.
            _playPending = true;
            PlayerService.PlaybackState = PlaybackState.Buffering;
        }

        _webPipelineActive = useWeb;

        if (PlayerService.IsVisible && DeviceService.GetClientType() == ClientType.Native)
            await SetNativePlayerActiveAsync(true);
    }

    private void OnSourceChange(PlayerSource playerSource) => OnSourceChangeAsync(playerSource).FireAndForget();

    private async Task OnSourceChangeAsync(PlayerSource playerSource)
    {
        PlaybackDiagnostic.Note(DiagnosticLog, "play", playerSource);
        SourceUri = playerSource.Url!;
        SourceMimeType = playerSource.MimeType!;

        if (!string.IsNullOrEmpty(playerSource.ThumbnailsUrl)
            && K7ServerService.HttpClient.BaseAddress is not null
            && Uri.TryCreate(playerSource.ThumbnailsUrl, UriKind.RelativeOrAbsolute, out var thumbUri)
            && !thumbUri.IsAbsoluteUri)
        {
            ThumbnailsSource = new Uri(K7ServerService.HttpClient.BaseAddress, playerSource.ThumbnailsUrl).ToString();
        }
        else
        {
            ThumbnailsSource = playerSource.ThumbnailsUrl;
        }

        _webPlaybackClock = null;
        _webClockAdvancedUtc = DateTime.MinValue;
        UpdateWebVideoControlSubscription();
        await HandleWebPipelineTransitionAsync();

        if (UsesWebVideoPlayer() && !string.IsNullOrEmpty(playerSource.Url))
        {
            if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
            {
                await ApplySourceAsync(playerSource);
            }
            else
            {
                _sourceApplyPending = true;
            }
        }

        if (string.IsNullOrEmpty(playerSource.Url))
        {
            _durationWaitCts?.Cancel();
            await InvokeAsync(StateHasChanged);
            return;
        }

        // Native MediaElement (Android/iOS/MacCatalyst): no duration/idle watchdog.
        // That logic was added with Windows Video.js and false-positive ABR killed working streams.
        if (UsesWebVideoPlayer())
            ScheduleDurationReadyCheck();

        await InvokeAsync(StateHasChanged);
    }

    private async Task ApplySourceAsync(PlayerSource source)
    {
        if (!_isInitialized || string.IsNullOrEmpty(_player.Id) || string.IsNullOrEmpty(source.Url))
            return;

        _abrIndex = -1;
        _lastAbrSwitchUtc = DateTime.MinValue;

        if (source.PendingSeekTime is double seekTime)
        {
            var subtitleSlug = ResolveActiveSubtitleSlug();
            await JSRuntime.InvokeVoidAsync(
                "changeSourceAndSeek",
                _player.Id,
                source.Url,
                source.MimeType ?? SourceMimeType,
                seekTime,
                null);
            if (PlayerService.Source is not null)
                PlayerService.Source.PendingSeekTime = null;
            await ApplyWebPlayerVolumeAsync();
            ApplyVideoJsSidecarSubtitleAsync(subtitleSlug).FireAndForget();
            await ApplyRenditionLockAsync();
            return;
        }

        var slug = ResolveActiveSubtitleSlug();
        await JSRuntime.InvokeVoidAsync(
            "changeSource",
            _player.Id,
            source.Url,
            source.MimeType ?? SourceMimeType,
            null);
        await ApplyWebPlayerVolumeAsync();
        ApplyVideoJsSidecarSubtitleAsync(slug).FireAndForget();
        await ApplyRenditionLockAsync();
    }

    private void OnRenditionLockRequested(VideoQualityOption? quality)
    {
        _ = quality;
        _ = ApplyRenditionLockAsync();
    }

    private async Task ApplyRenditionLockAsync()
    {
        if (!UsesWebVideoPlayer() || !_isInitialized || string.IsNullOrEmpty(_player.Id))
            return;

        _dotNetRef ??= DotNetObjectReference.Create(this);
        var quality = PlayerService.SelectedQuality;
        var mode = quality?.IsAuto == true ? "auto" : "lock";
        var name = quality?.IsAuto == true
            ? "auto"
            : quality?.IsOriginal == true
                ? "original"
                : quality?.Label ?? "original";
        try
        {
            await JSRuntime.InvokeVoidAsync("k7ConfigureLadder", _player.Id, mode, name, _dotNetRef);
        }
        catch (JSDisconnectedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    [JSInvokable]
    public void OnHlsLadderReady(string levelsJson)
    {
        _ladderLevels.Clear();
        if (!string.IsNullOrWhiteSpace(levelsJson))
        {
            try
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize(
                    levelsJson,
                    UiJsonContext.Default.ListLadderLevelDto);
                if (parsed is not null)
                {
                    foreach (var level in parsed)
                        _ladderLevels.Add((level.Name ?? "", level.Bitrate));
                }
            }
            catch (System.Text.Json.JsonException)
            {
            }
        }

        PlayerService.NotifyHlsLadder(_ladderLevels.Count);
        if (PlayerService.SelectedQuality?.IsAuto == true && _ladderLevels.Count > 0)
            _abrIndex = _ladderLevels.Count - 1;
    }

    [JSInvokable]
    public int OnHlsSegmentSample(
        int waitMs,
        int activeTranscodes,
        int statusCode,
        int transferMs,
        int bytes,
        double bufferAheadSeconds)
    {
        if (PlayerService.SelectedQuality?.IsAuto != true || _ladderLevels.Count < 2)
            return -1;

        var current = Math.Clamp(_abrIndex < 0 ? _ladderLevels.Count - 1 : _abrIndex, 0, _ladderLevels.Count - 1);
        var clientMs = Math.Max(1, transferMs - Math.Max(0, waitMs));
        var throughput = bytes > 0 ? bytes * 8.0 / (clientMs / 1000.0) : 0;
        var bitrates = new int[_ladderLevels.Count];
        for (var i = 0; i < _ladderLevels.Count; i++)
            bitrates[i] = _ladderLevels[i].Bitrate;

        var index = HlsAbrAdvisor.SelectIndex(bitrates, new HlsAbrObservation(
            current,
            _ladderLevels.Count,
            bitrates[current],
            current < bitrates.Length - 1 ? bitrates[current + 1] : 0,
            bufferAheadSeconds,
            throughput,
            waitMs,
            statusCode,
            activeTranscodes,
            _lastAbrSwitchUtc == DateTime.MinValue
                ? HlsAbrAdvisor.MinSwitchIntervalSeconds
                : (DateTime.UtcNow - _lastAbrSwitchUtc).TotalSeconds,
            Locked: false));

        if (index < 0 || index == current)
            return -1;

        _abrIndex = index;
        _lastAbrSwitchUtc = DateTime.UtcNow;
        return _abrIndex;
    }

    internal sealed record LadderLevelDto(string? Name, int Bitrate);

    private async Task ApplyWebPlayerVolumeAsync()
    {
        if (!_isInitialized || string.IsNullOrEmpty(_player.Id))
            return;

        try
        {
            await JSRuntime.InvokeVoidAsync("changeVolume", _player.Id, PlayerService.Volume);
            await JSRuntime.InvokeVoidAsync(
                PlayerService.IsMuted ? "mute" : "unmute",
                _player.Id);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }

    private string? ResolveActiveSubtitleSlug() =>
        PlayerService.SelectedSubtitleTrack is { IsTextBased: true } sub
            ? $"sub-{sub.Index}"
            : null;

    private bool UsesWebVideoPlayer()
    {
        if (DeviceService.GetClientType() == ClientType.Web)
            return true;

        if (DeviceService.GetClientType() != ClientType.Native)
            return false;

        var source = PlayerService.Source;
        return WindowsVideoPlayback.ShouldUseWebVideoPlayer(
            source?.MimeType ?? SourceMimeType,
            source?.Url ?? SourceUri);
    }

    private bool UsesWindowsWebHlsPlayer() =>
        DeviceService.GetClientType() == ClientType.Native
        && UsesWebVideoPlayer();

    private static bool IsFinitePositive(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;

    private bool IsPlaybackReady()
    {
        // Duration alone is NOT ready: HLS playlists report duration as soon as index.m3u8
        // loads. CurrentTime alone is NOT ready either: a resume sets currentTime to the
        // landing before any frame exists, which used to end the startup watchdog while
        // the player was still stuck in seeking (infinite spinner, no recovery).
        if (PlayerService.PlaybackState is PlaybackState.Playing)
            return true;

        // canplay without buffered media is common during HLS startup; require buffer.
        if (IsFinitePositive(PlayerService.BufferedTime))
            return true;

        // Windows MAUI Video.js can enter Buffering on play before HLS is playable.
        // Do not treat Buffering alone as ready so the startup watchdog still fires.
        return false;
    }

    private bool HasPlaybackStartProgress(double lastBuffered) =>
        IsFinitePositive(PlayerService.BufferedTime) && PlayerService.BufferedTime > lastBuffered
        || PlayerService.PlaybackState is PlaybackState.Playing;

    private void ScheduleDurationReadyCheck()
    {
        _durationWaitCts?.Cancel();
        _durationWaitCts?.Dispose();
        _durationWaitCts = new CancellationTokenSource();
        _ = WaitForDurationReadyAsync(_durationWaitCts.Token);
    }

    private async Task WaitForDurationReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            var usesWebPlayer = UsesWebVideoPlayer();
            var maxRounds = usesWebPlayer ? MaxWebRecoveryRounds : 1;
            var waitTimeout = UsesWindowsWebHlsPlayer()
                ? WindowsWebDurationReadyTimeout
                : DurationReadyTimeout;

            for (var round = 0; round < maxRounds; round++)
            {
                // First chosen quality gets the full window; later ladder steps use the recovery window.
                var roundTimeout = round > 0 ? RecoveryRoundTimeout : waitTimeout;

                var deadline = DateTime.UtcNow + roundTimeout;
                var lastBuffered = PlayerService.BufferedTime;

                while (DateTime.UtcNow < deadline)
                {
                    if (IsPlaybackReady() || !PlayerService.IsVisible)
                        return;

                    // Keep waiting while the stream is making real media progress (slow burn-in).
                    if (HasPlaybackStartProgress(lastBuffered))
                    {
                        lastBuffered = Math.Max(lastBuffered, PlayerService.BufferedTime);
                        deadline = DateTime.UtcNow + roundTimeout;
                    }

                    // Poll JS in case event interop missed buffer/time updates.
                    if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
                    {
                        try
                        {
                            var buffered = await GetBufferedTimeAsync();
                            if (IsFinitePositive(buffered) && buffered > PlayerService.BufferedTime)
                                PlayerService.BufferedTime = buffered;

                            var currentTime = await GetCurrentTimeAsync();
                            if (IsFinitePositive(currentTime) && currentTime > PlayerService.CurrentTime)
                                ApplyWebPlaybackClock(currentTime);

                            // Buffer without Playing often means autoplay was blocked; nudge play().
                            // Not while Paused: the user (or overlay tap) owns that state.
                            if (IsFinitePositive(PlayerService.BufferedTime)
                                && PlayerService.PlaybackState is not PlaybackState.Playing
                                && PlayerService.PlaybackState is not PlaybackState.Paused)
                            {
                                await JSRuntime.InvokeVoidAsync("play", _player.Id);
                            }
                        }
                        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
                        {
                        }
                    }

                    if (IsPlaybackReady())
                        return;

                    await Task.Delay(500, cancellationToken);
                }

                if (IsPlaybackReady() || !PlayerService.IsVisible)
                    return;

                if (usesWebPlayer && round < maxRounds - 1)
                {
                    var recovered = await PlayerService.TryRecoverPlaybackStartAsync(
                        allowQualityLadder: true,
                        cancellationToken: cancellationToken);
                    if (recovered)
                        continue;

                    break;
                }

                break;
            }

            if (IsPlaybackReady() || !PlayerService.IsVisible)
                return;

            await PlayerService.AbortPlaybackStartAsync(cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnPlaybackStartFailed() => OnPlaybackStartFailedAsync().FireAndForget();

    private async Task OnPlaybackStartFailedAsync()
    {
        _durationWaitCts?.Cancel();

        var messageKey = PlayerService.PlaybackStartFailureMessageKey
            ?? (PlayerService.Source?.StreamSessionId is not null
                ? "StreamPlaybackTimedOut"
                : "StreamNotReady");

        try
        {
            // Native overlay hides the Blazor WebView. Wait until it is restored so
            // K7SnackbarHost can paint (otherwise the toast is queued on a paused WebView).
            if (MauiNativeVideoChrome.IsEnabled)
                await Task.Delay(450);

            await InvokeAsync(() => Snackbar.Add(S[messageKey], K7Severity.Error));
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void OnSwitchAudioTrack(string trackName) => OnSwitchAudioTrackAsync(trackName).FireAndForget();

    private async Task OnSwitchAudioTrackAsync(string trackName)
    {
        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
        {
            await JSRuntime.InvokeVoidAsync("switchAudioTrack", _player.Id, trackName);
        }
    }

    private void OnSwitchSubtitleTrack(string? slug) => OnSwitchSubtitleTrackAsync(slug).FireAndForget();

    private async Task OnSwitchSubtitleTrackAsync(string? slug)
    {
        if (!_isInitialized || string.IsNullOrEmpty(_player.Id))
            return;

        // Web + Windows Video.js: sidecar full VTT. VHS has no native retry for
        // EXT-X-MEDIA subtitle errors - it disables the track on the first failure.
        if (UsesWebVideoPlayer())
        {
            await ApplyVideoJsSidecarSubtitleAsync(slug);
            return;
        }

        await JSRuntime.InvokeVoidAsync("switchSubtitleTrackWhenReady", _player.Id, slug);
    }

    private async Task ApplyVideoJsSidecarSubtitleAsync(string? slug)
    {
        if (!_isInitialized || string.IsNullOrEmpty(_player.Id))
            return;

        // Same moments as the text sidecar: source applied or subtitle track changed.
        await SyncPgsOverlayAsync();

        var track = PlayerService.SelectedSubtitleTrack;
        if (string.IsNullOrEmpty(slug)
            || track is not { IsTextBased: true }
            || PlayerService.Source?.IndexedFileId is not Guid fileId)
        {
            await JSRuntime.InvokeVoidAsync("loadSidecarSubtitleTrack", _player.Id, null, null);
            return;
        }

        var relative = GetIndexedFileSubtitleVttQueryUriBuilder.Build(fileId, track.Index);
        var absolute = K7ServerService.GetAbsoluteUri(relative)?.AbsoluteUri;
        if (string.IsNullOrEmpty(absolute))
        {
            await JSRuntime.InvokeVoidAsync("switchSubtitleTrackWhenReady", _player.Id, slug);
            return;
        }

        await JSRuntime.InvokeVoidAsync("loadSidecarSubtitleTrack", _player.Id, absolute, slug);
    }

    private async Task ApplySubtitleStyleAsync()
    {
        try
        {
            var settings = PlayerService.VideoPlayerUxSettings
                ?? await UserPreferencesService.GetEffectiveVideoPlayerSettingsAsync();
            var deviceType = DeviceService.CachedDeviceType ?? await DeviceService.GetDeviceTypeAsync();
            await SubtitleStyleApplicator.ApplyAsync(JSRuntime, settings, deviceType);
        }
        catch
        {
        }
    }

    private void OnAspectRatioModeChange(AspectRatioMode mode) => OnAspectRatioModeChangeAsync(mode).FireAndForget();

    private async Task OnAspectRatioModeChangeAsync(AspectRatioMode mode)
    {
        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
        {
            await JSRuntime.InvokeVoidAsync("setAspectRatioMode", _player.Id, mode.ToString());
        }
    }

    public async Task PlayAsync()
    {
        // Resume with PendingSeekTime: changeSourceAndSeek owns the first play() after
        // src(). A play() racing ahead of src() leaves VHS seeking at readyState 1.
        if (PlayerService.Source?.PendingSeekTime is > 0
            && !string.IsNullOrEmpty(PlayerService.Source?.Url))
        {
            if (!_isInitialized)
            {
                _playPending = true;
                await InvokeAsync(StateHasChanged);
            }

            return;
        }

        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
        {
            await JSRuntime.InvokeVoidAsync("play", _player.Id);
        }
        else
        {
            _playPending = true;
            await InvokeAsync(StateHasChanged);
        }
    }
    public async Task PauseAsync()
    {
        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
        {
            await JSRuntime.InvokeVoidAsync("pause", _player.Id);
        }
        else
        {
            _playPending = false;
        }
    }
    
    public async Task StopAsync()
    {
        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
        {
            await JSRuntime.InvokeVoidAsync("stop", _player.Id);
        }
        else
        {
            _playPending = false;
        }
    }
    public async Task SeekAsync(double seconds)
    {
        if (_isInitialized && !string.IsNullOrEmpty(_player.Id))
            await JSRuntime.InvokeVoidAsync("seek", _player.Id, seconds);
    }
    public async Task MuteAsync() => await JSRuntime.InvokeVoidAsync("mute", _player.Id);
    public async Task UnmuteAsync() => await JSRuntime.InvokeVoidAsync("unmute", _player.Id);
    public async Task SetVolumeAsync(double volume) => await JSRuntime.InvokeVoidAsync("changeVolume", _player.Id, volume);
    public async Task SetPlaybackRateAsync(double rate) => await JSRuntime.InvokeVoidAsync("changePlaybackRate", _player.Id, rate);

    public async Task<double> GetDurationAsync() => await JSRuntime.InvokeAsync<double>("getDuration", _player.Id);
    public async Task<double> GetCurrentTimeAsync() => await JSRuntime.InvokeAsync<double>("getCurrentTime", _player.Id);
    public async Task<double> GetBufferedTimeAsync() => await JSRuntime.InvokeAsync<double>("getBufferedTime", _player.Id);
    public async Task EnterFullScreenAsync() => await JSRuntime.InvokeVoidAsync("enterFullscreen", _videoContainer);
    public async Task ExitFullScreenAsync() => await JSRuntime.InvokeVoidAsync("exitFullscreen");
    // RemainingTime interesting and available in videoplayer

    [JSInvokable]
    public void OnGenericPlayerEvent(string eventName)
    {
        switch (eventName)
        {
            // Fired when the user agent begins looking for media data
            case "loadstart":
                // HLS playlist reloads fire loadstart after playing. Do not snap the
                // play button back to Play while media is already running.
                if (PlayerService.PlaybackState is not PlaybackState.Playing
                    and not PlaybackState.Buffering
                    and not PlaybackState.Paused)
                {
                    PlayerService.PlaybackState = PlaybackState.Idle;
                }

                break;

            // Fires when the loading of an audio/video is aborted.
            case "abort":
                PlayerService.PlaybackState = PlaybackState.Idle;
                break;

            // Fires when the browser is trying to get media data, but data is not available.
            case "stalled":
                if (!WebClockRecentlyAdvanced())
                {
                    PlayerService.PlaybackState = PlaybackState.Buffering;
                    PlaybackDiagnostic.Note(DiagnosticLog, "stall", PlayerService.Source, "position=" + PlayerService.CurrentTime.ToString("0"));
                }
                break;

            // Called when the player is being disposed of.
            case "dispose":
                break;

            // Fires when the current playlist is empty.
            case "emptied":
                if (PlayerService.PlaybackState is not PlaybackState.Playing
                    and not PlaybackState.Buffering)
                {
                    PlayerService.PlaybackState = PlaybackState.Idle;
                }

                break;

            // Fires when the browser has loaded the current frame of the audio/video.
            case "loadeddata":
                break;

            // Fires when the browser has loaded meta data for the audio/video.ed.
            case "loadedmetadata":
                PlayerService.PlaybackState = PlaybackState.Buffering;
                break;

            // Triggered when a Component is ready.
            case "ready":
                break;

            // Triggered whenever a play event happens. Indicates that playback has started or resumed
            case "play":
                if (!WebClockRecentlyAdvanced())
                    PlayerService.PlaybackState = PlaybackState.Buffering;
                break;

            // Fired whenever the media has been paused
            case "pause":
                PlayerService.PlaybackState = NativeVideoPlaybackEnd.PromoteIfMediaEnded(
                    PlaybackState.Paused,
                    engineIsPlaying: false,
                    isOpeningSource: false,
                    isVisible: PlayerService.IsVisible,
                    durationSeconds: PlayerService.Duration,
                    positionSeconds: PlayerService.CurrentTime);
                break;

            // Fired when the end of the media resource is reached (currentTime == duration)
            case "ended":
                PlayerService.PlaybackState = PlaybackState.Ended;
                break;

            // A readyState change on the DOM element has caused playback to stop.
            case "waiting":
                if (!WebClockRecentlyAdvanced())
                    PlayerService.PlaybackState = PlaybackState.Buffering;
                break;

            // Fired whenever the player is jumping to a new time.
            // A late seeking event after the clock is already moving must not put the spinner back.
            case "seeking":
                if (!WebClockRecentlyAdvanced())
                    PlayerService.PlaybackState = PlaybackState.Buffering;
                break;

            // The media is no longer blocked from playback, and has started playing.
            case "playing":
                PlayerService.PlaybackState = PlaybackState.Playing;
                break;

            // Fired when the player has finished jumping to a new time
            case "seeked":
                break;

            // This event fires when the player enters picture in picture mode
            case "enterpictureinpicture":
                break;

            // This event fires when the player leaves picture in picture mode
            case "leavepictureinpicture":
                break;

            // The media has a readyState of HAVE_FUTURE_DATA or greater.
            case "canplay":
                break;

            // The media has a readyState of HAVE_ENOUGH_DATA or greater. This means that the entire media file can be played without buffering.
            case "canplaythrough":
                break;
        }
    }

    [JSInvokable]
    public void OnPlayerError(int code, string message)
    {
        if (!PlayerService.IsVisible)
            return;

        if (HlsAudioRemuxRecovery.IsRemuxAudioAppendFailure(message))
        {
            OnHlsAudioRemuxFailureAsync(code, message).FireAndForget();
            return;
        }

        if (PlayerService.PlaybackState is PlaybackState.Playing)
            return;

        var isDecode = code == MediaErrDecode;
        var isUnsupported = code == MediaErrSrcNotSupported;
        if (!isDecode && !isUnsupported)
            return;

        // Decode on an encode rung is a common blip while segment 0 is produced.
        if (isDecode && PlayerService.SelectedQuality is { IsOriginal: false })
            return;

        // SRC_NOT_SUPPORTED after buffer means VHS already joined; do not reload.
        if (isUnsupported
            && (IsPlaybackReady() || IsFinitePositive(PlayerService.BufferedTime)))
        {
            return;
        }

        ReportHardVideoJsErrorToServer(code, message);
        OnHardPlayerErrorAsync().FireAndForget();
    }

    private void ReportHardVideoJsErrorToServer(int code, string message)
    {
        try
        {
            var source = PlayerService.Source;
            var sessionId = source?.StreamSessionId?.ToString() ?? "(none)";
            var quality = PlayerService.SelectedQuality?.Label ?? "(none)";
            var dedupeKey = code + "|" + message + "|" + sessionId + "|" + quality;
            var now = DateTime.UtcNow;
            if (_lastHardPlayerErrorReportKey == dedupeKey
                && now - _lastHardPlayerErrorReportUtc < HardPlayerErrorReportDedupeWindow)
            {
                return;
            }

            _lastHardPlayerErrorReportKey = dedupeKey;
            _lastHardPlayerErrorReportUtc = now;

            var reportMessage =
                "Video.js hard error code="
                + code
                + " message="
                + message
                + " StreamSessionId="
                + sessionId
                + " IndexedFileId="
                + (source?.IndexedFileId?.ToString() ?? "(none)")
                + " quality="
                + quality
                + " Position="
                + PlayerService.CurrentTime.ToString("F2")
                + "s Duration="
                + PlayerService.Duration.ToString("F2")
                + "s UsesWebVideoPlayer="
                + UsesWebVideoPlayer();

            PlaybackDiagnostic.Note(DiagnosticLog, "error", source, "code=" + code);
            ClientErrorReporter.ReportError(
                new InvalidOperationException(reportMessage),
                "VideoPlayer.OnPlayerError",
                notifyUser: false);
        }
        catch
        {
            // Best-effort reporting.
        }
    }

    private async Task OnHlsAudioRemuxFailureAsync(int code, string message)
    {
        try
        {
            ReportHardVideoJsErrorToServer(code, message);
            var recovered = await PlayerService.TryRecoverHlsAudioRemuxAsync(message);
            if (recovered)
                return;

            await OnHardPlayerErrorAsync();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task OnHardPlayerErrorAsync()
    {
        try
        {
            var recovered = await PlayerService.TryRecoverPlaybackStartAsync(allowQualityLadder: true);
            if (!recovered)
                await PlayerService.AbortPlaybackStartAsync();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    [JSInvokable]
    public void OnDurationChanged(double? duration)
    {
        if (duration is { } value && IsFinitePositive(value))
            PlayerService.Duration = value;
    }

    [JSInvokable]
    public void OnTimeUpdated(double? time)
    {
        if (time is { } value && !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0)
            ApplyWebPlaybackClock(value);
    }

    /// <summary>
    /// Video.js waiting can be the last event while HLS is already playing.
    /// A short forward step marks Playing so the Windows spinner drops.
    /// </summary>
    private void ApplyWebPlaybackClock(double value)
    {
        var state = PlayerService.PlaybackState;
        if (UsesWebVideoPlayer()
            && state is PlaybackState.Buffering or PlaybackState.Idle or PlaybackState.Playing
            && NativeSeekSpinnerPolicy.IsForwardPlaybackStep(_webPlaybackClock, value))
        {
            _webClockAdvancedUtc = DateTime.UtcNow;
            if (state is PlaybackState.Buffering or PlaybackState.Idle)
                PlayerService.PlaybackState = PlaybackState.Playing;
        }

        _webPlaybackClock = value;
        PlayerService.CurrentTime = value;
        _pgsLoader?.Update(value);
    }

    private bool WebClockRecentlyAdvanced() =>
        UsesWebVideoPlayer()
        && DateTime.UtcNow - _webClockAdvancedUtc < TimeSpan.FromSeconds(1.5);

    [JSInvokable]
    public void OnBufferedUpdated(double? time)
    {
        if (time is { } value && IsFinitePositive(value))
            PlayerService.BufferedTime = value;
    }

    [JSInvokable]
    public void OnVolumeChanged(double? volume, bool muted)
    {
        if (volume.HasValue)
            PlayerService.Volume = volume.Value;
        PlayerService.IsMuted = muted;
    }

    [JSInvokable]
    public void OnPlaybackRateChanged(double? rate)
    {
        if (rate.HasValue)
            PlayerService.PlaybackRate = rate.Value;
    }

    [JSInvokable]
    public void OnFullscreenChanged(bool isFullscreen) => PlayerService.IsFullScreen = isFullscreen;
}

/// <summary>Options object of <c>initVideoJs</c>; JS interop writes the names in camelCase.</summary>
/// <remarks>
/// A class with settable properties, not an anonymous type or a positional record: JS interop
/// serializes by reflection, and under NativeAOT a constructor that takes a struct needs a
/// converter compiled for it.
/// </remarks>
internal sealed class VideoJsInitOptions
{
    public bool Controls { get; init; }

    public double Volume { get; init; }

    public bool Muted { get; init; }

    public bool Autoplay { get; init; }
}
