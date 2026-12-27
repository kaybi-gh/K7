using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Players;

public partial class MiniMusicPlayer : IAsyncDisposable
{
    [Inject] private IAudioPlayerService Audio { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;
    [Inject] private ISharePlaybackScope SharePlaybackScope { get; set; } = default!;
    [Inject] private K7.Shared.Interfaces.IMediaService MediaService { get; set; } = default!;

    /// <summary>
    /// CSS media query under which this copy is displayed. The layout mounts one copy in the
    /// navbar and one in the bottom dock; the hidden one skips its progress renders.
    /// </summary>
    [Parameter] public string? VisibleMediaQuery { get; set; }

    /// <summary>
    /// Shows as a playback bar across the whole screen (the bottom placement on wide screens),
    /// with shuffle, previous and repeat, instead of the compact player of the navigation bar.
    /// </summary>
    [Parameter] public bool Bar { get; set; }

    private ElementReference _progressBarRef;
    private bool _isDragging;
    private bool _showVolumeControls = true;
    private bool _seekbarFocusable = true;
    private bool _linksFocusable = true;
    private Guid? _fetchedLinksFor;
    private (Guid? ArtistId, Guid? AlbumId) _fetchedLinks;
    private bool _isScrubbing;
    private double _scrubTime;
    private double? _seekTarget;
    private long _seekTargetUntil;
    private string? _wiredProgressBarId;
    private BoundingRect? _progressBarBounds;
    private DotNetObjectReference<MiniMusicPlayer>? _dotNetRef;
    private bool _needsRender = true;
    private DateTime _lastProgressRenderUtc;
    private volatile bool _disposed;
    private bool _slotVisible = true;
    private int? _slotObservationId;
    private string? _observedQuery;
    private bool _slotObserved;
    private bool _renderedBar;

    private AudioQueueItem? DisplayedTrack => Audio.CurrentDisplayedTrack ?? Audio.CurrentPlayingTrack;

    // A shared link opens no page of the catalog.
    private string? ArtistHref => !SharePlaybackScope.IsVisitorPage && (DisplayedTrack?.ArtistId ?? FetchedLinks.ArtistId) is { } id ? $"/music/artists/{id}" : null;

    private string? AlbumHref => !SharePlaybackScope.IsVisitorPage && (DisplayedTrack?.AlbumId ?? FetchedLinks.AlbumId) is { } id ? $"/music/albums/{id}" : null;

    private (Guid? ArtistId, Guid? AlbumId) FetchedLinks =>
        _fetchedLinksFor is not null && _fetchedLinksFor == DisplayedTrack?.MediaId ? _fetchedLinks : default;

    // With a remote, two more stops in the bar would only be in the way: the full screen player has
    // the same links.
    private int LinkTabIndex => _linksFocusable ? 0 : -1;

    private string? LinkFocusClass => _linksFocusable ? "focusable" : null;

    private double DisplayPercent => _isScrubbing && Audio.Duration > 0
        ? (_scrubTime / Audio.Duration) * 100
        : CurrentPercent;

    private double CurrentPercent => Audio.Duration > 0 ? (DisplayPosition / Audio.Duration) * 100 : 0;

    // The place just picked, until the playback reports it: the bar does not jump back meanwhile.
    private double DisplayPosition => _seekTarget is { } target && Environment.TickCount64 < _seekTargetUntil
        ? target
        : Audio.CurrentTime;

    // Where the handle and the cut around it are, for the styles.
    private string SeekStyle => string.Create(
        System.Globalization.CultureInfo.InvariantCulture, $"--seek-at: {DisplayPercent:F3}%; --seek-buffered: {BufferedPercent:F3}%;");

    private double BufferedPercent => Audio.Duration > 0 ? (Audio.BufferedTime / Audio.Duration) * 100 : 0;

    private string PlayPauseIcon => Audio.PlaybackState switch
    {
        PlaybackState.Playing => Phosphor.Fill.Pause,
        PlaybackState.Paused or PlaybackState.Idle or PlaybackState.Ended => Phosphor.Fill.Play,
        _ => Phosphor.CircleNotch
    };

    private bool IsBuffering => Audio.PlaybackState is not (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Idle or PlaybackState.Ended);

    private string RepeatIcon => Audio.Repeat switch
    {
        RepeatMode.One => Phosphor.RepeatOnce,
        _ => Phosphor.Repeat
    };

    private string VolumeIcon => Audio.IsMuted || Audio.Volume <= 0
        ? Phosphor.SpeakerX
        : Audio.Volume < 0.5
            ? Phosphor.SpeakerLow
            : Phosphor.SpeakerHigh;

    protected override async Task OnInitializedAsync()
    {
        Audio.PlaybackStateChanged += OnStateChanged;
        Audio.CurrentTimeChanged += OnTimeChanged;
        Audio.DurationChanged += OnStateChanged;
        Audio.BufferedTimeChanged += OnTimeChanged;
        Audio.CurrentTrackChanged += OnTrackChanged;
        Audio.QueueChanged += OnQueueChanged;
        Audio.ShuffleChanged += OnShuffleChanged;
        Audio.RepeatModeChanged += OnRepeatChanged;
        Audio.VolumeChanged += OnVolumeStateChanged;
        Audio.IsMutedChanged += OnMutedStateChanged;
        Audio.IsVisibleChanged += OnVisibilityChanged;
        AppLifecycleGate.ForegroundChanged += OnAppForegroundChanged;

        var deviceType = await DeviceService.GetDeviceTypeAsync();
        _showVolumeControls = deviceType is not (DeviceType.TV or DeviceType.Phone);
        _seekbarFocusable = deviceType is DeviceType.Desktop;
        _linksFocusable = deviceType is not DeviceType.TV;
    }

    protected override bool ShouldRender()
    {
        if (!_needsRender)
            return false;

        _needsRender = false;
        return true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The bar is only there while something plays, and is a new element each time it comes back.
        if (_progressBarRef.Id is { } barId && barId != _wiredProgressBarId)
        {
            _wiredProgressBarId = barId;
            try
            {
                _dotNetRef ??= DotNetObjectReference.Create(this);
                await JS.InvokeVoidAsync("K7.SeekBar.init", _progressBarRef, _dotNetRef);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException)
            {
                _wiredProgressBarId = null;
            }
        }

        if (firstRender)
        {
            await ObserveSlotAsync();
            _slotObserved = true;
        }

        await FetchLinksAsync();
    }

    /// <summary>
    /// The queue of a playlist or of a restored session does not name the album of its tracks:
    /// reads it once per track, for the links.
    /// </summary>
    private async Task FetchLinksAsync()
    {
        if (!_slotVisible || SharePlaybackScope.IsVisitorPage
            || DisplayedTrack is not { } track
            || (track.ArtistId is not null && track.AlbumId is not null)
            || track.MediaId == _fetchedLinksFor)
            return;

        _fetchedLinksFor = track.MediaId;
        _fetchedLinks = default;

        try
        {
            if (await MediaService.GetMediaAsync(track.MediaId) is not MusicTrackDto details || _fetchedLinksFor != track.MediaId)
                return;

            _fetchedLinks = (details.ArtistId, details.AlbumId);
            RequestRender();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            // Offline: the cover and the artist open the player, like the rest of the block.
        }
    }

    // The slot can move while the app runs (the user changes where the mini player sits). This
    // runs on every parameter change, even for the hidden copy, which skips its renders.
    protected override async Task OnParametersSetAsync()
    {
        // Renders are gated: a change of shape has to ask for one.
        if (Bar != _renderedBar)
        {
            _renderedBar = Bar;
            _needsRender = true;
        }

        if (!_slotObserved || string.Equals(VisibleMediaQuery, _observedQuery, StringComparison.Ordinal))
            return;

        await ObserveSlotAsync();
        if (_slotVisible)
            RequestRender();
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _longPressCts?.Cancel();
        _longPressCts?.Dispose();
        Audio.PlaybackStateChanged -= OnStateChanged;
        Audio.CurrentTimeChanged -= OnTimeChanged;
        Audio.DurationChanged -= OnStateChanged;
        Audio.BufferedTimeChanged -= OnTimeChanged;
        Audio.CurrentTrackChanged -= OnTrackChanged;
        Audio.QueueChanged -= OnQueueChanged;
        Audio.ShuffleChanged -= OnShuffleChanged;
        Audio.RepeatModeChanged -= OnRepeatChanged;
        Audio.VolumeChanged -= OnVolumeStateChanged;
        Audio.IsMutedChanged -= OnMutedStateChanged;
        Audio.IsVisibleChanged -= OnVisibilityChanged;
        AppLifecycleGate.ForegroundChanged -= OnAppForegroundChanged;

        if (_slotObservationId is { } observationId)
        {
            try
            {
                await JS.InvokeVoidAsync("K7.MiniPlayerSlot.unobserve", observationId);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (_dotNetRef is not null)
        {
            try
            {
                await JS.InvokeVoidAsync("K7.SeekBar.dispose", _progressBarRef);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
            _dotNetRef.Dispose();
            _dotNetRef = null;
        }
    }

    private void TogglePlayPause()
    {
        if (_longPressTriggered || _keyHeldDown)
            return;

        if (Audio.PlaybackState == PlaybackState.Playing)
            Audio.Pause();
        else
            Audio.Play();
    }

    private CancellationTokenSource? _longPressCts;
    private bool _longPressTriggered;
    private bool _keyHeldDown;

    private void OnFabPointerDown(PointerEventArgs e)
    {
        _longPressTriggered = false;
        _longPressCts?.Cancel();
        _longPressCts = new CancellationTokenSource();
        var cts = _longPressCts;
        _ = Task.Delay(600, cts.Token).ContinueWith(async _ =>
        {
            if (_disposed) return;
            _longPressTriggered = true;
            await InvokeAsync(async () => await StopAndHide(restoreFocus: false));
        }, cts.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Current);
    }

    private void OnFabPointerUp(PointerEventArgs e)
    {
        _longPressCts?.Cancel();
        _longPressCts = null;
    }

    private void OnFabKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is not ("Enter" or " ")) return;
        if (e.Repeat) return;

        _keyHeldDown = true;
        _longPressTriggered = false;
        _longPressCts?.Cancel();
        _longPressCts = new CancellationTokenSource();
        var cts = _longPressCts;
        _ = Task.Delay(600, cts.Token).ContinueWith(async _ =>
        {
            if (_disposed) return;
            _longPressTriggered = true;
            // The key is released on an element that no longer exists: do not leave the
            // next short press blocked by a stale held-key flag.
            _keyHeldDown = false;
            await InvokeAsync(async () => await StopAndHide(restoreFocus: true));
        }, cts.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Current);
    }

    private void OnFabKeyUp(KeyboardEventArgs e)
    {
        if (e.Key is not ("Enter" or " ")) return;

        _longPressCts?.Cancel();
        _longPressCts = null;

        var wasShortPress = _keyHeldDown && !_longPressTriggered;
        _keyHeldDown = false;

        // Enter fires click on keydown (suppressed by _keyHeldDown), so
        // we need to manually invoke the action on keyup for short presses.
        // Space fires click on keyup after this handler, so it works naturally.
        if (wasShortPress && e.Key is "Enter")
        {
            if (Audio.PlaybackState == PlaybackState.Playing)
                Audio.Pause();
            else
                Audio.Play();
        }
    }

    private async Task OnNext() => await Audio.NextAsync();
    private async Task OnPrevious() => await Audio.PreviousAsync();

    private async Task StopAndHide(bool restoreFocus)
    {
        Audio.ClearQueue();
        Audio.Stop();
        await Audio.HideAsync();

        // Hiding the player removes the focused button: without a focus target the TV
        // remote's OK key does nothing until an arrow key lands somewhere. Give focus back
        // to the page (last focused control, then the page's initial target).
        if (restoreFocus)
            await SpatialNav.FocusFirstAsync();
    }

    private void ToggleMute()
    {
        if (Audio.IsMuted)
            Audio.Unmute();
        else
            Audio.Mute();
    }

    private void OnVolumeChanged(double value) => Audio.SetUserVolume(value);

    private void OnRatingChanged(int? value)
    {
        if (DisplayedTrack is not null)
            DisplayedTrack.UserRating = value;
    }

    private async Task OnProgressPointerDown(PointerEventArgs e)
    {
        _isDragging = true;
        _isScrubbing = true;
        // Until the bounds come back: not the position of the previous drag.
        _scrubTime = DisplayPosition;
        _progressBarBounds = await JS.InvokeAsync<BoundingRect>("K7.getBoundingRect", _progressBarRef);
        UpdateScrubFromPointer(e);
        RequestRender();
    }

    private void OnProgressPointerMove(PointerEventArgs e)
    {
        if (!_isDragging) return;
        UpdateScrubFromPointer(e);
        RequestRender();
    }

    private async Task OnProgressPointerUp(PointerEventArgs e)
    {
        if (!_isDragging) return;
        if (_progressBarBounds is null)
        {
            // A quick click: released before the bounds asked on press came back.
            _progressBarBounds = await JS.InvokeAsync<BoundingRect>("K7.getBoundingRect", _progressBarRef);
            UpdateScrubFromPointer(e);
        }

        if (_isScrubbing)
            CommitScrub();
        EndDrag();
    }

    private void OnProgressPointerCancel()
    {
        if (_isDragging)
            EndDrag();
    }

    private void CommitScrub()
    {
        _seekTarget = _scrubTime;
        _seekTargetUntil = Environment.TickCount64 + 2000;
        Audio.Seek(_scrubTime);
    }

    private void EndDrag()
    {
        _isDragging = false;
        _isScrubbing = false;
        _progressBarBounds = null;
        RequestRender();
    }

    private void UpdateScrubFromPointer(MouseEventArgs e)
    {
        if (_progressBarBounds is not { Width: > 0 } bounds || Audio.Duration <= 0) return;
        var percent = Math.Clamp((e.ClientX - bounds.Left) / bounds.Width, 0, 1);
        _scrubTime = percent * Audio.Duration;
    }

    private void OnStateChanged(PlaybackState _) => RequestRender();
    private void OnStateChanged(double _) => RequestRender();
    private void OnTimeChanged(double _)
    {
        if (_seekTarget is { } target && Math.Abs(Audio.CurrentTime - target) < 2)
            _seekTarget = null;

        RequestProgressRender();
    }

    private void OnTrackChanged(AudioQueueItem? _)
    {
        _seekTarget = null;
        RequestRender();
    }

    private void OnQueueChanged() => RequestRender();
    private void OnShuffleChanged(bool _) => RequestRender();
    private void OnRepeatChanged(RepeatMode _) => RequestRender();
    private void OnVolumeStateChanged(double _) => RequestRender();
    private void OnMutedStateChanged(bool _) => RequestRender();
    private void OnVisibilityChanged() => RequestRender();
    private void OnAppForegroundChanged()
    {
        if (AppLifecycleGate.IsForeground)
            RequestRender();
    }

    private async Task ObserveSlotAsync()
    {
        if (_slotObservationId is { } previous)
        {
            _slotObservationId = null;
            try
            {
                await JS.InvokeVoidAsync("K7.MiniPlayerSlot.unobserve", previous);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        _observedQuery = VisibleMediaQuery;
        if (string.IsNullOrEmpty(VisibleMediaQuery) || _disposed)
        {
            _slotVisible = true;
            return;
        }

        try
        {
            _dotNetRef ??= DotNetObjectReference.Create(this);
            _slotObservationId = await JS.InvokeAsync<int>(
                "K7.MiniPlayerSlot.observe", VisibleMediaQuery, _dotNetRef);
            _slotVisible = await JS.InvokeAsync<bool>("K7.MiniPlayerSlot.matches", VisibleMediaQuery);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            _slotVisible = true;
        }
    }

    [JSInvokable]
    public void OnSlotVisibilityChanged(bool visible)
    {
        _slotVisible = visible;
        if (visible)
            RequestRender();
    }

    private void RequestProgressRender()
    {
        if (DateTime.UtcNow - _lastProgressRenderUtc < TimeSpan.FromMilliseconds(250))
            return;

        _lastProgressRenderUtc = DateTime.UtcNow;
        RequestRender();
    }

    private void RequestRender()
    {
        if (_disposed || !AppLifecycleGate.IsForeground)
            return;

        _needsRender = true;
        if (!_slotVisible)
            return;

        InvokeAsync(StateHasChanged).FireAndForget();
    }

    private void OnProgressKeyDown(KeyboardEventArgs e)
    {
        if (Audio.Duration <= 0) return;

        if (_isScrubbing)
        {
            switch (e.Code)
            {
                case "ArrowRight":
                    _scrubTime = Math.Min(_scrubTime + 5, Audio.Duration);
                    break;
                case "ArrowLeft":
                    _scrubTime = Math.Max(_scrubTime - 5, 0);
                    break;
            }
            RequestRender();
            return;
        }

        switch (e.Code)
        {
            case "ArrowRight":
                Audio.Seek(Math.Min(Audio.CurrentTime + 5, Audio.Duration));
                break;
            case "ArrowLeft":
                Audio.Seek(Math.Max(Audio.CurrentTime - 5, 0));
                break;
        }
    }

    [JSInvokable("OnEditStart")]
    public void OnEditStart()
    {
        _isScrubbing = true;
        _scrubTime = DisplayPosition;
        RequestRender();
    }

    [JSInvokable("OnEditCommit")]
    public void OnEditCommit()
    {
        if (_isScrubbing)
            CommitScrub();
        _isScrubbing = false;
        RequestRender();
    }

    [JSInvokable("OnEditCancel")]
    public void OnEditCancel()
    {
        _isScrubbing = false;
        RequestRender();
    }

    private void OnTrackInfoKeyDown(KeyboardEventArgs e)
    {
        if (e.Code is "Enter" or "Space")
        {
            Audio.ToggleFullScreen();
        }
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            return "0:00";

        var ts = TimeSpan.FromSeconds(seconds);
        return ts.Hours > 0
            ? $"{ts.Hours:0}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:0}:{ts.Seconds:00}";
    }
}
