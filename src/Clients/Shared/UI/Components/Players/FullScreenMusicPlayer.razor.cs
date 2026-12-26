using System.Globalization;
using System.Text;
using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Players;

public enum FullScreenView { Player, Lyrics, Queue, Info, SyncPlay }
public enum QueueTab { UpNext, Previous, Similar, Suggestions }

public partial class FullScreenMusicPlayer : IAsyncDisposable
{
    private const string PhoneQuery = "(max-width: 479.98px), (max-width: 768.98px) and (min-height: 500px)";

    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;
    [Inject] private ISharePlaybackScope SharePlaybackScope { get; set; } = default!;

    /// <summary>On a public share page: no account features in the player.</summary>
    private bool IsShareVisitor => SharePlaybackScope.IsVisitorPage;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Inject] private ICastOrchestrationService CastOrchestration { get; set; } = default!;
    [Inject] private RemotePlaybackLauncher RemotePlayback { get; set; } = default!;
    [Inject] private IRemoteControlService RemoteControl { get; set; } = default!;
    [Inject] private ISyncPlayService SyncPlay { get; set; } = default!;
    [Inject] private ISyncPlayMediaLoader MediaLoader { get; set; } = default!;
    private ElementReference _playerRef;
    private ElementReference _seekBarRef;
    private ElementReference _playerPageRef;
    private ElementReference _queuePageRef;
    private bool _isPhoneLayout;
    private int? _phoneLayoutObserverId;
    private DotNetObjectReference<FullScreenMusicPlayer>? _phoneLayoutRef;
    private Guid? _playlistTitleFor;
    private string? _playlistTitle;
    private bool _watchingHistory;
    private bool _isDragging;
    private bool _showVolumeControls = true;
    private bool _isTv;
    private bool _visualizerAvailable;
    private bool _isScrubbing;
    private double _scrubTime;
    private BoundingRect? _seekBarBounds;
    private FullScreenView _view;
    private string? _lyricsLrc;
    private string? _lyrics;
    private Guid? _lyricsFetchedForMediaId;
    private Guid? _lyricsLoadingForMediaId;
    private float[]? _waveformPeaks;
    private float[]? _ringPeaks;
    private string? _ringMask;
    private bool _ringMaskBuilt;
    private readonly string _plainRingMask = WaveformRing.PlainMaskStyle();
    private string? _waveformMaskStyle;
    private string? _prevWaveformState;
    private double _waveformScale = 1;
    private double _waveformOpacity = 1;
    private Guid? _uiMediaId;
    private int? _uiUserRating;
    private bool _uiCommitted;
    private Guid? _detailsLoadedForMediaId;
    private DotNetObjectReference<FullScreenMusicPlayer>? _dotNetRef;
    private bool _menuOpen;
    private bool _sleepTimerSubmenuOpen;
    private bool _visualizerEnabled;
    private bool _musicIntelligenceAvailable;
    private ElementReference _visualizerCanvas;
    private MusicTrackDto? _trackDetails;
    private AudioFileMetadataDto? _audioMetadata;
    private long _fileSize;
    private QueueTab _queueTab;
    private double DisplayPercent => _isScrubbing && DisplayDuration > 0
        ? (_scrubTime / DisplayDuration) * 100
        : CurrentPercent;

    private double CurrentPercent => DisplayDuration > 0 ? (DisplayPosition / DisplayDuration) * 100 : 0;
    private double BufferedPercent => !IsRemoteMode && Audio.Duration > 0 ? (Audio.BufferedTime / Audio.Duration) * 100 : 0;

    private bool IsRemoteMode => RemoteControl.IsControlling && RemoteControl.IsAudio;
    private bool IsSyncPlayMode => SyncPlay.IsInGroup;

    private AudioQueueItem? DisplayedTrack => Audio.CurrentDisplayedTrack ?? Audio.CurrentPlayingTrack;

    private bool IsOpen => Audio.IsFullScreenVisible && DisplayedTrack is not null;

    private string? DisplayTitle
    {
        get => IsRemoteMode
        ? RemoteControl.Title
        : _uiCommitted ? field : DisplayedTrack?.Title; set;
    }
    private string? DisplayArtist
    {
        get => IsRemoteMode
        ? RemoteControl.Artist
        : _uiCommitted ? field : DisplayedTrack?.Artist; set;
    }
    private string? DisplayAlbumTitle
    {
        get => IsRemoteMode
        ? RemoteControl.AlbumTitle
        : _uiCommitted ? field : DisplayedTrack?.AlbumTitle; set;
    }
    private string? DisplayCoverUrl
    {
        get => ToFullscreenCoverUrl(
        IsRemoteMode
            ? RemoteControl.CoverUrl
            : _uiCommitted ? field : DisplayedTrack?.CoverUrl); set;
    }
    private DateOnly? DisplayReleaseDate { get => IsRemoteMode ? null : field; set; }
    private double DisplayPosition => IsRemoteMode ? RemoteControl.Position : Audio.CurrentTime;
    private double DisplayDuration => IsRemoteMode ? RemoteControl.Duration : Audio.Duration;
    private double DisplayVolume => IsRemoteMode ? RemoteControl.Volume : Audio.Volume;

    private AppearanceSettingsDto Skin => ThemeService.Settings;

    /// <summary>The waveform ring around the cover replaces the seek bar. A remote session keeps the bar.</summary>
    private bool UseRing => SkinClasses.IsRing(Skin) && !IsRemoteMode;

    private bool UseWaveform => Skin.AudioSeek == AudioSeekStyle.Waveform && _waveformMaskStyle is not null && !IsRemoteMode;

    private string RingStyle =>
        $"{RingMask} --ring-progress: {(DisplayPercent * (360 - WaveformRing.GapDegrees) / 360).ToString(CultureInfo.InvariantCulture)}%;";

    private string RingDotStyle =>
        $"transform: rotate({WaveformRing.AngleAt(DisplayPercent / 100).ToString("F2", CultureInfo.InvariantCulture)}deg)";

    /// <summary>The queue is the second page of the player on phones. A remote session has no queue here.</summary>
    private bool HasQueuePage => _isPhoneLayout && !IsRemoteMode;

    /// <summary>What the track plays from: a radio, album, artist or playlist, when it is known.</summary>
    private string ContextTitle
    {
        get
        {
            var title = Audio.ActiveRadioTitle ?? Audio.QueueTitle ?? Audio.SessionSource switch
            {
                MusicSessionSourceKind.Album when IsFromSource(DisplayedTrack?.AlbumId) => DisplayAlbumTitle,
                MusicSessionSourceKind.Artist when IsFromSource(DisplayedTrack?.ArtistId) => DisplayArtist,
                MusicSessionSourceKind.Playlist when _playlistTitleFor == Audio.SessionSourceId => _playlistTitle,
                _ => null
            };

            return string.IsNullOrWhiteSpace(title) ? S["NowPlaying"] : title;
        }
    }

    private string RingMask
    {
        get
        {
            if (Skin.AudioSeek == AudioSeekStyle.PlainRing)
                return _plainRingMask;

            if (!_ringMaskBuilt || !ReferenceEquals(_ringPeaks, _waveformPeaks))
            {
                _ringPeaks = _waveformPeaks;
                _ringMask = WaveformRing.MaskStyle(_waveformPeaks is { Length: > 0 } peaks ? SmoothPeaks(peaks) : null);
                _ringMaskBuilt = true;
            }

            return _ringMask!;
        }
    }

    /// <summary>Color of the cover on screen, committed with the title of the track.</summary>
    private string? DominantColor
    {
        get => _uiCommitted ? field : DisplayedTrack?.CoverDominantColor;
        set;
    }

    private string AccentStyle => PlayerAccentCss.Style(
        IsRemoteMode ? null : DominantColor,
        Skin.AccentColor ?? ThemeService.Theme.Palette.Accent,
        Skin.AudioAccent == PlayerAccent.Theme);

    private void CommitUiFromCurrentTrack(MusicTrackDto? details)
    {
        var track = DisplayedTrack;
        DisplayTitle = track?.Title;
        DisplayArtist = track?.Artist;
        DisplayAlbumTitle = track?.AlbumTitle;
        DisplayCoverUrl = track?.CoverUrl;
        DominantColor = details?.Pictures?
                .FirstOrDefault(p => p.Type == MetadataPictureType.Cover)?.DominantColor
            ?? details?.Pictures?
                .FirstOrDefault(p => p.Type == MetadataPictureType.Poster)?.DominantColor
            ?? track?.CoverDominantColor;
        _uiMediaId = track?.MediaId;
        _uiUserRating = track?.UserRating;
        DisplayReleaseDate = details?.ReleaseDate;
        _uiCommitted = true;
    }

    /// <summary>
    /// Queue covers use Small (~200px). Fullscreen needs Medium (same as album detail).
    /// </summary>
    private static string? ToFullscreenCoverUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return null;

        var queryIdx = url.IndexOf('?', StringComparison.Ordinal);
        if (queryIdx < 0)
        {
            return url.Contains("/metadata-pictures/", StringComparison.OrdinalIgnoreCase)
                ? $"{url}?size={MetadataPictureSize.Medium}"
                : url;
        }

        var path = url[..queryIdx];
        var query = url[(queryIdx + 1)..];
        var parts = query.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.StartsWith("size=", StringComparison.OrdinalIgnoreCase))
            .Append($"size={MetadataPictureSize.Medium}")
            .ToArray();

        return $"{path}?{string.Join('&', parts)}";
    }

    private string PlayIcon => _isPhoneLayout ? Phosphor.Fill.Play : Phosphor.Play;
    private string PauseIcon => _isPhoneLayout ? Phosphor.Fill.Pause : Phosphor.Pause;

    private string PlayPauseIcon => IsRemoteMode
        ? RemoteControl.PlaybackState == RemotePlaybackState.Playing ? PauseIcon : PlayIcon
        : Audio.PlaybackState switch
        {
            PlaybackState.Playing => PauseIcon,
            PlaybackState.Paused or PlaybackState.Idle or PlaybackState.Ended => PlayIcon,
            _ => Phosphor.CircleNotch
        };

    private bool IsBuffering => IsRemoteMode
        ? RemoteControl.PlaybackState == RemotePlaybackState.Buffering
        : Audio.PlaybackState is not (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Idle or PlaybackState.Ended);

    private string RepeatIcon => Audio.Repeat switch
    {
        RepeatMode.One => Phosphor.RepeatOnce,
        _ => Phosphor.Repeat
    };

    private bool HasTrackProperties => _trackDetails is { } t &&
        (t.LoudnessLufs is not null || t.ReplayGainTrackGain is not null);

    private string VolumeIcon => (IsRemoteMode ? DisplayVolume <= 0 : Audio.IsMuted || Audio.Volume <= 0)
        ? Phosphor.SpeakerX
        : DisplayVolume < 0.5
            ? Phosphor.SpeakerLow
            : Phosphor.SpeakerHigh;

    protected override async Task OnInitializedAsync()
    {
        ThemeService.ThemeOnChange += OnSkinChanged;
        Audio.PlaybackStateChanged += OnStateChanged;
        Audio.CurrentTimeChanged += OnTimeChanged;
        Audio.DurationChanged += OnDurationChanged;
        Audio.BufferedTimeChanged += OnTimeChanged;
        Audio.CurrentTrackChanged += OnTrackChanged;
        Audio.QueueChanged += OnQueueChanged;
        Audio.ActiveRadioChanged += OnRadioChanged;
        Audio.ShuffleChanged += OnShuffleChanged;
        Audio.RepeatModeChanged += OnRepeatChanged;
        Audio.VolumeChanged += OnVolumeStateChanged;
        Audio.IsMutedChanged += OnMutedStateChanged;
        Audio.IsFullScreenVisibleChanged += OnFullScreenVisibilityChanged;
        SleepTimer.TimerChanged += OnSleepTimerChanged;
        RemoteControl.StateChanged += OnRemoteStateChanged;
        RemoteControl.SessionChanged += OnRemoteSessionChanged;
        SyncPlay.GroupUpdated += OnSyncPlayUpdated;
        SyncPlay.CommandReceived += OnSyncPlayCommandReceived;
        AppLifecycleGate.ForegroundChanged += OnAppForegroundChanged;

        var deviceType = await DeviceService.GetDeviceTypeAsync();
        _isTv = deviceType == DeviceType.TV;
        _showVolumeControls = deviceType is not (DeviceType.TV or DeviceType.Phone);
        _visualizerAvailable = !_isTv;

        try
        {
            var status = await ServerPreferences.GetMusicIntelligenceStatusAsync();
            _musicIntelligenceAvailable = status.IsAvailable;
        }
        catch
        {
            _musicIntelligenceAvailable = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await WatchHistoryWhileOpenAsync();
        if (firstRender)
            await ObservePhoneLayoutAsync();

        await LoadPlaylistTitleAsync();

        var currentState = _waveformMaskStyle is not null ? "waveform" : "bar";
        if (firstRender || currentState != _prevWaveformState)
        {
            _prevWaveformState = currentState;
            try
            {
                _dotNetRef ??= DotNetObjectReference.Create(this);
                await JS.InvokeVoidAsync("K7.SeekBar.init", _seekBarRef, _dotNetRef);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException)
            {
                // Keep _dotNetRef if we already had one from a prior successful init;
                // only clear when first-render init never succeeded.
                if (firstRender)
                {
                    _dotNetRef?.Dispose();
                    _dotNetRef = null;
                }
            }
        }
    }

    private async Task ObservePhoneLayoutAsync()
    {
        if (_isTv)
            return;

        try
        {
            _phoneLayoutRef = DotNetObjectReference.Create(this);
            _phoneLayoutObserverId = await JS.InvokeAsync<int>("K7.MiniPlayerSlot.observe", PhoneQuery, _phoneLayoutRef);
            OnSlotVisibilityChanged(await JS.InvokeAsync<bool>("K7.MiniPlayerSlot.matches", PhoneQuery));
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            // Without it, phones keep the lyrics and queue buttons in the header.
        }
    }

    /// <summary>The screen went in or out of the phone layout (same width as in the stylesheet).</summary>
    [JSInvokable]
    public void OnSlotVisibilityChanged(bool matches)
    {
        if (_isPhoneLayout == matches)
            return;

        _isPhoneLayout = matches;

        // On phones the queue is a page under the player, not a view that replaces it.
        if (matches && _view == FullScreenView.Queue)
            _view = FullScreenView.Player;

        InvokeAsync(StateHasChanged).FireAndForget();
    }

    private bool IsFromSource(Guid? id) => id is null || Audio.SessionSourceId is null || id == Audio.SessionSourceId;

    /// <summary>The queue only knows the id of its playlist: reads its name once, for the header of phones.</summary>
    private async Task LoadPlaylistTitleAsync()
    {
        if (!_isPhoneLayout || !IsOpen || IsShareVisitor
            || Audio.SessionSource != MusicSessionSourceKind.Playlist
            || Audio.SessionSourceId is not Guid id || id == _playlistTitleFor)
            return;

        _playlistTitleFor = id;
        _playlistTitle = null;

        var title = await TryGetTitleAsync(async () => (await PlaylistService.GetPlaylistAsync(id))?.Title)
            ?? await TryGetTitleAsync(async () => (await PlaylistService.GetDynamicPlaylistAsync(id))?.Title);

        if (title is null || _playlistTitleFor != id)
            return;

        _playlistTitle = title;
        StateHasChanged();
    }

    private static async Task<string?> TryGetTitleAsync(Func<Task<string?>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Offline, deleted, or the other kind of playlist: the header keeps its general title.
            return null;
        }
    }

    private Task ShowPlayer()
    {
        _view = FullScreenView.Player;
        return Task.CompletedTask;
    }

    private Task ScrollToQueueAsync() => ScrollToPageAsync(_queuePageRef);

    private Task ScrollToPlayerAsync() => ScrollToPageAsync(_playerPageRef);

    private async Task ScrollToPageAsync(ElementReference page)
    {
        try
        {
            await JS.InvokeVoidAsync("K7.scrollToPage", page);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            // The page can still be reached with a swipe.
        }
    }

    private Task<bool> CastToDeviceAsync(CastDeviceInfo device) =>
        CastOrchestration.CastCurrentAudioAsync(device);

    private async Task OnRemoteDeviceSelected(ConnectedDeviceDto device)
    {
        var track = Audio.CurrentTrack;
        if (track is null) return;

        var request = new RemotePlaybackRequestDto
        {
            IndexedFileId = track.IndexedFileId,
            StartPosition = Audio.CurrentTime,
            IsAudio = true,
            MediaId = track.MediaId,
            Title = track.Title,
            Artist = track.Artist,
            AlbumTitle = track.AlbumTitle,
            CoverUrl = track.CoverUrl,
            Duration = track.Duration
        };

        Audio.Pause();
        await RemotePlayback.PlayOnDeviceAsync(device, request);
    }

    private async Task OnResumeHere()
    {
        var position = RemoteControl.Position;
        var mediaId = RemoteControl.MediaId;
        var title = RemoteControl.Title;
        var coverUrl = RemoteControl.CoverUrl;

        await RemotePlayback.NotifyLocalTakeoverAsync(
            title,
            mediaId,
            RemoteControl.IndexedFileId,
            isAudio: true,
            coverUrl,
            position,
            RemoteControl.Duration);
        await RemoteControl.ReleaseControlAsync();

        if (mediaId is not Guid id)
            return;

        await MediaLoader.LoadAndPlayMediaAsync(
            id,
            title,
            coverUrl,
            position > 1 ? position : null,
            indexedFileId: RemoteControl.IndexedFileId,
            volume: RemoteControl.Volume);
    }

    private async Task OnRemoteStop()
    {
        await RemoteControl.SendStopAsync();
    }

    private void OnSkinChanged() => InvokeAsync(StateHasChanged).FireAndForget();

    public async ValueTask DisposeAsync()
    {
        ThemeService.ThemeOnChange -= OnSkinChanged;
        Audio.PlaybackStateChanged -= OnStateChanged;
        Audio.CurrentTimeChanged -= OnTimeChanged;
        Audio.DurationChanged -= OnDurationChanged;
        Audio.BufferedTimeChanged -= OnTimeChanged;
        Audio.CurrentTrackChanged -= OnTrackChanged;
        Audio.QueueChanged -= OnQueueChanged;
        Audio.ActiveRadioChanged -= OnRadioChanged;
        Audio.ShuffleChanged -= OnShuffleChanged;
        Audio.RepeatModeChanged -= OnRepeatChanged;
        Audio.VolumeChanged -= OnVolumeStateChanged;
        Audio.IsMutedChanged -= OnMutedStateChanged;
        Audio.IsFullScreenVisibleChanged -= OnFullScreenVisibilityChanged;
        SleepTimer.TimerChanged -= OnSleepTimerChanged;
        RemoteControl.StateChanged -= OnRemoteStateChanged;
        RemoteControl.SessionChanged -= OnRemoteSessionChanged;
        SyncPlay.GroupUpdated -= OnSyncPlayUpdated;
        SyncPlay.CommandReceived -= OnSyncPlayCommandReceived;
        AppLifecycleGate.ForegroundChanged -= OnAppForegroundChanged;

        if (_dotNetRef is not null)
        {
            try { await JS.InvokeVoidAsync("K7.SeekBar.dispose", _seekBarRef); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException) { }
        }

        if (_phoneLayoutObserverId is int observerId)
        {
            try { await JS.InvokeVoidAsync("K7.MiniPlayerSlot.unobserve", observerId); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException) { }
        }

        _phoneLayoutRef?.Dispose();

        if (_visualizerEnabled)
        {
            try { await JS.InvokeVoidAsync("K7.Visualizer.stop"); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException) { }
        }

        _dotNetRef?.Dispose();
        _dotNetRef = null;
    }

    private void Close()
    {
        if (IsRemoteMode)
            _ = RemoteControl.ReleaseControlAsync();
        Audio.ToggleFullScreen();
    }

    private async Task WatchHistoryWhileOpenAsync()
    {
        if (_watchingHistory == IsOpen)
            return;

        _watchingHistory = IsOpen;
        if (!_watchingHistory)
            return;

        try
        {
            await JS.InvokeVoidAsync("K7.HistoryBack.reset");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            // Without it, back only navigates as on any page.
        }
    }

    /// <summary>
    /// Browser back (button, gesture, mouse) closes what is on top: a menu or dialog of the
    /// player, then the player. The page behind stays. Links and code navigations go through.
    /// </summary>
    private async Task OnBeforeNavigationAsync(LocationChangingContext context)
    {
        if (!IsOpen || context.IsNavigationIntercepted)
            return;

        try
        {
            if (!await JS.InvokeAsync<bool>("K7.HistoryBack.consume"))
                return;

            context.PreventNavigation();
            if (await JS.InvokeAsync<bool>("K7.HistoryBack.closeMenuOrDialog"))
                return;
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
            return;
        }

        if (IsOpen)
            Close();
    }

    private async Task StopAndHide()
    {
        Audio.ToggleFullScreen();
        Audio.Stop();
        await Audio.HideAsync();
    }

    private void ToggleQueue() => _view = _view == FullScreenView.Queue ? FullScreenView.Player : FullScreenView.Queue;

    private void ToggleSyncPlayView() => _view = _view == FullScreenView.SyncPlay ? FullScreenView.Player : FullScreenView.SyncPlay;

    private async Task ToggleLyrics()
    {
        if (_view == FullScreenView.Lyrics)
        {
            _view = FullScreenView.Player;
            return;
        }

        _view = FullScreenView.Lyrics;
        await LoadTrackDetailsAsync();
        await FetchMissingLyricsAsync();
    }

    private bool IsLyricsLoading => _lyricsLoadingForMediaId is not null && _lyricsLoadingForMediaId == _detailsLoadedForMediaId;

    /// <summary>
    /// Asks the server to look the lyrics up online when the displayed track has none. Only
    /// while the lyrics view is open, and once per track: the server remembers a miss.
    /// </summary>
    private async Task FetchMissingLyricsAsync()
    {
        // A share visitor has no account to call the lookup with.
        if (_view != FullScreenView.Lyrics || IsShareVisitor)
            return;

        var mediaId = _detailsLoadedForMediaId;
        if (mediaId is null || _trackDetails is null || mediaId == _lyricsFetchedForMediaId)
            return;

        if (!string.IsNullOrWhiteSpace(_lyricsLrc) || !string.IsNullOrWhiteSpace(_lyrics))
            return;

        _lyricsFetchedForMediaId = mediaId;
        _lyricsLoadingForMediaId = mediaId;
        StateHasChanged();

        try
        {
            var fetched = await Server.FetchTrackLyricsAsync(mediaId.Value);

            // The track changed while the lookup was running.
            if (fetched is null || _detailsLoadedForMediaId != mediaId)
                return;

            _lyricsLrc = fetched.LyricsLrc;
            _lyrics = fetched.Lyrics;
        }
        finally
        {
            if (_lyricsLoadingForMediaId == mediaId)
                _lyricsLoadingForMediaId = null;

            StateHasChanged();
        }
    }

    private async Task LoadTrackDetailsAsync()
    {
        var mediaId = DisplayedTrack?.MediaId;
        if (mediaId is null || mediaId == _detailsLoadedForMediaId) return;

        // Fetch first, then swap fields in one go so concurrent renders (seek ticks, etc.)
        // do not flash empty lyrics / info / year mid-transition.
        var media = await Server.GetMediaAsync(mediaId.Value);
        if (DisplayedTrack?.MediaId != mediaId)
            return;

        _detailsLoadedForMediaId = mediaId;

        if (media is MusicTrackDto track)
        {
            _trackDetails = track;
            _lyricsLrc = track.LyricsLrc;
            _lyrics = track.Lyrics;
            _waveformPeaks = track.WaveformPeaks;
            BuildWaveformMask();

            var indexedFile = track.IndexedFiles?.FirstOrDefault();
            if (indexedFile is not null)
            {
                _fileSize = indexedFile.Size;
                _audioMetadata = indexedFile.FileMetadata as AudioFileMetadataDto;
            }
            else
            {
                _fileSize = 0;
                _audioMetadata = null;
            }
        }
        else
        {
            _trackDetails = null;
            _lyricsLrc = null;
            _lyrics = null;
            _waveformPeaks = null;
            _waveformMaskStyle = null;
            _audioMetadata = null;
            _fileSize = 0;
        }
    }

    private void BuildWaveformMask()
    {
        if (_waveformPeaks is not { Length: > 0 })
        {
            _waveformMaskStyle = null;
            return;
        }

        var peaks = SmoothPeaks(_waveformPeaks);
        var count = peaks.Length;
        const float w = 1000f;
        const float h = 100f;
        const float mid = h / 2;
        var step = w / Math.Max(count - 1, 1);

        var sb = new StringBuilder(count * 80);
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1000 100' preserveAspectRatio='none'>");
        sb.Append("<path d='");

        // Top half: left to right with smooth cubic Béziers
        for (var i = 0; i < count; i++)
        {
            var x = i * step;
            var amplitude = Math.Max(peaks[i], 0.005f) * mid;
            var y = mid - amplitude;

            if (i == 0)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "M{0:F1},{1:F1}", x, y);
            }
            else
            {
                var prevX = (i - 1) * step;
                var cpX = (prevX + x) / 2;
                var prevY = mid - Math.Max(peaks[i - 1], 0.005f) * mid;
                sb.AppendFormat(CultureInfo.InvariantCulture, " C{0:F1},{1:F1} {2:F1},{3:F1} {4:F1},{5:F1}",
                    cpX, prevY, cpX, y, x, y);
            }
        }

        // Bottom half: right to left (mirror) with smooth cubic Béziers
        for (var i = count - 1; i >= 0; i--)
        {
            var x = i * step;
            var amplitude = Math.Max(peaks[i], 0.005f) * mid;
            var y = mid + amplitude;

            if (i == count - 1)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " L{0:F1},{1:F1}", x, y);
            }
            else
            {
                var nextX = (i + 1) * step;
                var cpX = (nextX + x) / 2;
                var nextY = mid + Math.Max(peaks[i + 1], 0.005f) * mid;
                sb.AppendFormat(CultureInfo.InvariantCulture, " C{0:F1},{1:F1} {2:F1},{3:F1} {4:F1},{5:F1}",
                    cpX, nextY, cpX, y, x, y);
            }
        }

        sb.Append(" Z' fill='white'/>");
        sb.Append("</svg>");

        var encoded = Uri.EscapeDataString(sb.ToString());
        _waveformMaskStyle = $"-webkit-mask-image: url(\"data:image/svg+xml,{encoded}\"); mask-image: url(\"data:image/svg+xml,{encoded}\"); -webkit-mask-size: 100% 100%; mask-size: 100% 100%; --waveform-scale: {_waveformScale.ToString(CultureInfo.InvariantCulture)}; --waveform-opacity: {_waveformOpacity.ToString(CultureInfo.InvariantCulture)};";
    }

    private async Task MorphWaveformAsync(Func<Task> rebuildAsync)
    {
        // Flatten current waveform first; keep committed track chrome until rebuild finishes
        // so title / album / year / cover swap in one paint with the new waveform.
        _waveformScale = 0.04;
        _waveformOpacity = 0.35;
        if (_waveformMaskStyle is not null)
            BuildWaveformMask();
        await InvokeAsync(StateHasChanged);
        await Task.Delay(420);

        await rebuildAsync();

        _waveformScale = 0.04;
        _waveformOpacity = 0.35;
        if (_waveformMaskStyle is not null)
            BuildWaveformMask();
        await InvokeAsync(StateHasChanged);
        // Let the browser paint the new flat mask before growing.
        await Task.Delay(48);

        _waveformScale = 1;
        _waveformOpacity = 1;
        if (_waveformMaskStyle is not null)
            BuildWaveformMask();

        if (_visualizerEnabled && _waveformPeaks is not null)
        {
            try
            {
                await PlaybackAssetLoader.EnsureAsync(JS);
                await JS.InvokeVoidAsync("K7.Visualizer.setPeaks", _waveformPeaks);
            }
            catch (JSException) { }
            catch (InvalidOperationException) { }
        }

        await InvokeAsync(StateHasChanged);
    }

    private static float[] SmoothPeaks(float[] raw)
    {
        var smoothed = new float[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var prev = i > 0 ? raw[i - 1] : raw[i];
            var next = i < raw.Length - 1 ? raw[i + 1] : raw[i];
            smoothed[i] = (prev + raw[i] * 4 + next) / 6f;
        }
        return smoothed;
    }

    private void OnLyricsSeek(double seconds) => Audio.Seek(seconds);

    private void TogglePlayPause()
    {
        if (_longPressTriggered || _keyHeldDown)
            return;

        if (IsRemoteMode)
        {
            _ = RemoteControl.PlaybackState == RemotePlaybackState.Playing
                ? RemoteControl.SendPauseAsync()
                : RemoteControl.SendPlayAsync();
            return;
        }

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
            _longPressTriggered = true;
            await InvokeAsync(async () => await StopAndHide());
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
            _longPressTriggered = true;
            await InvokeAsync(async () => await StopAndHide());
        }, cts.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Current);
    }

    private void OnFabKeyUp(KeyboardEventArgs e)
    {
        if (e.Key is not ("Enter" or " ")) return;

        _longPressCts?.Cancel();
        _longPressCts = null;

        var wasShortPress = _keyHeldDown && !_longPressTriggered;
        _keyHeldDown = false;

        if (wasShortPress && e.Key is "Enter")
        {
            if (Audio.PlaybackState == PlaybackState.Playing)
                Audio.Pause();
            else
                Audio.Play();
        }
    }

    private async Task OnNext()
    {
        await Audio.NextAsync();
    }

    private async Task OnPrevious()
    {
        await Audio.PreviousAsync();
    }

    private void ToggleMute()
    {
        if (IsRemoteMode)
        {
            _ = RemoteControl.SendVolumeAsync(DisplayVolume > 0 ? 0 : 1);
            return;
        }

        if (Audio.IsMuted)
            Audio.Unmute();
        else
            Audio.Mute();
    }

    private void OnVolumeChanged(double value)
    {
        if (IsRemoteMode)
            _ = RemoteControl.SendVolumeAsync(value);
        else
            Audio.SetVolume(value);
    }

    private void OnRatingChanged(int? value)
    {
        if (DisplayedTrack is { } track)
            track.UserRating = value;
        _uiUserRating = value;
    }

    private async Task OnSeekPointerDown(PointerEventArgs e)
    {
        _isDragging = true;
        _isScrubbing = true;
        _seekBarBounds = await JS.InvokeAsync<BoundingRect>("K7.getBoundingRect", _seekBarRef);
        UpdateScrubFromPointer(e);
    }

    private void OnSeekPointerMove(PointerEventArgs e)
    {
        if (!_isDragging) return;
        UpdateScrubFromPointer(e);
    }

    private async Task OnSeekPointerUp(PointerEventArgs e)
    {
        if (!_isDragging) return;
        if (_seekBarBounds is null)
        {
            // A quick click: released before the bounds asked on press came back.
            _seekBarBounds = await JS.InvokeAsync<BoundingRect>("K7.getBoundingRect", _seekBarRef);
            UpdateScrubFromPointer(e);
        }

        if (_isScrubbing)
        {
            if (IsRemoteMode)
                _ = RemoteControl.SendSeekAsync(_scrubTime);
            else
                Audio.Seek(_scrubTime);
        }
        _isDragging = false;
        _isScrubbing = false;
        _seekBarBounds = null;
    }

    // The browser took the gesture to scroll the page: the position stays.
    private void OnSeekPointerCancel()
    {
        if (!_isDragging) return;
        _isDragging = false;
        _isScrubbing = false;
        _seekBarBounds = null;
    }

    private void UpdateScrubFromPointer(MouseEventArgs e)
    {
        if (_seekBarBounds is not { Width: > 0 } bounds || DisplayDuration <= 0) return;
        var percent = UseRing
            ? WaveformRing.FractionAt(e.ClientX, e.ClientY, bounds.Left, bounds.Top, bounds.Width, bounds.Height)
            : Math.Clamp((e.ClientX - bounds.Left) / bounds.Width, 0, 1);
        _scrubTime = percent * DisplayDuration;
    }

    private void OnSeekKeyDown(KeyboardEventArgs e)
    {
        if (DisplayDuration <= 0) return;

        if (_isScrubbing)
        {
            switch (e.Code)
            {
                case "ArrowRight":
                    _scrubTime = Math.Min(_scrubTime + Audio.SkipForwardSeconds, DisplayDuration);
                    break;
                case "ArrowLeft":
                    _scrubTime = Math.Max(_scrubTime - Audio.SkipBackSeconds, 0);
                    break;
            }
            return;
        }

        var skipFwd = Audio.SkipForwardSeconds;
        var skipBack = Audio.SkipBackSeconds;

        switch (e.Code)
        {
            case "ArrowRight":
                if (IsRemoteMode)
                    _ = RemoteControl.SendSeekAsync(Math.Min(DisplayPosition + skipFwd, DisplayDuration));
                else
                    Audio.Seek(Math.Min(Audio.CurrentTime + skipFwd, Audio.Duration));
                break;
            case "ArrowLeft":
                if (IsRemoteMode)
                    _ = RemoteControl.SendSeekAsync(Math.Max(DisplayPosition - skipBack, 0));
                else
                    Audio.Seek(Math.Max(Audio.CurrentTime - skipBack, 0));
                break;
        }
    }

    [JSInvokable("OnEditStart")]
    public void OnEditStart()
    {
        _isScrubbing = true;
        _scrubTime = DisplayPosition;
        InvokeAsync(StateHasChanged);
    }

    [JSInvokable("OnEditCommit")]
    public void OnEditCommit()
    {
        if (_isScrubbing)
        {
            if (IsRemoteMode)
                _ = RemoteControl.SendSeekAsync(_scrubTime);
            else
                Audio.Seek(_scrubTime);
        }
        _isScrubbing = false;
        InvokeAsync(StateHasChanged);
    }

    [JSInvokable("OnEditCancel")]
    public void OnEditCancel()
    {
        _isScrubbing = false;
        InvokeAsync(StateHasChanged);
    }

    private void OnStateChanged(PlaybackState _) => QueueUiRefresh();
    private void OnDurationChanged(double _) => QueueUiRefresh();
    private void OnTimeChanged(double _)
    {
        if (!AppLifecycleGate.IsForeground)
            return;

        InvokeAsync(async () =>
        {
            if (_visualizerEnabled)
            {
                try { await JS.InvokeVoidAsync("K7.Visualizer.setProgress", DisplayPercent / 100.0); }
                catch (JSException) { }
                catch (InvalidOperationException) { }
            }

            StateHasChanged();
        });
    }
    private void OnTrackChanged(AudioQueueItem? _)
    {
        if (!AppLifecycleGate.IsForeground)
            return;

        InvokeAsync(async () =>
        {
            _detailsLoadedForMediaId = null;
            if (Audio.IsFullScreenVisible)
            {
                await MorphWaveformAsync(async () =>
                {
                    await LoadTrackDetailsAsync();
                    CommitUiFromCurrentTrack(_trackDetails);
                });
                await FetchMissingLyricsAsync();
            }
            else
            {
                CommitUiFromCurrentTrack(null);
                StateHasChanged();
            }
        });
    }
    private void OnQueueChanged() => QueueUiRefresh();
    private void OnRadioChanged() => QueueUiRefresh();
    private void OnShuffleChanged(bool _) => QueueUiRefresh();
    private void OnRepeatChanged(RepeatMode _) => QueueUiRefresh();
    private void OnVolumeStateChanged(double _) => QueueUiRefresh();
    private void OnMutedStateChanged(bool _) => QueueUiRefresh();
    private void OnAppForegroundChanged()
    {
        if (AppLifecycleGate.IsForeground)
            OnTrackChanged(Audio.CurrentTrack);
    }

    private void QueueUiRefresh()
    {
        if (!AppLifecycleGate.IsForeground)
            return;

        InvokeAsync(StateHasChanged);
    }
    private void OnSleepTimerChanged() => InvokeAsync(StateHasChanged);
    private void OnRemoteStateChanged() => InvokeAsync(StateHasChanged);
    private void OnRemoteSessionChanged() => InvokeAsync(StateHasChanged);
    private void OnSyncPlayUpdated() => InvokeAsync(() =>
    {
        if (!SyncPlay.IsInGroup && _view == FullScreenView.SyncPlay)
        {
            _view = FullScreenView.Player;
        }

        StateHasChanged();
    });
    private void OnSyncPlayCommandReceived(SyncPlayCommandDto _) => InvokeAsync(StateHasChanged);
    private void OnFullScreenVisibilityChanged() => InvokeAsync(async () =>
    {
        if (Audio.IsFullScreenVisible)
        {
            await LoadTrackDetailsAsync();
            CommitUiFromCurrentTrack(_trackDetails);
            await FetchMissingLyricsAsync();
        }

        StateHasChanged();
    });

    private void StartSleepTimer(int minutes)
    {
        SleepTimer.Start(SleepTimerMode.Duration, TimeSpan.FromMinutes(minutes));
        _sleepTimerSubmenuOpen = false;
        _menuOpen = false;
    }

    private void StartSleepTimerEndOfTrack()
    {
        SleepTimer.Start(SleepTimerMode.EndOfTrack);
        _sleepTimerSubmenuOpen = false;
        _menuOpen = false;
    }

    private void CancelSleepTimer()
    {
        SleepTimer.Cancel();
        _menuOpen = false;
    }

    private static string FormatRemaining(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero)
            remaining = TimeSpan.Zero;

        if (remaining.TotalHours >= 1)
            return $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        return $"{remaining.Minutes}:{remaining.Seconds:00}";
    }

    private async Task ShareTrack()
    {
        _menuOpen = false;
        var track = Audio.CurrentTrack;
        if (track is null) return;

        var url = $"{Navigation.BaseUri}music/albums/{_trackDetails?.AlbumId ?? track.MediaId}?track={track.MediaId}";
        var shared = await JS.InvokeAsync<bool>("K7.shareOrCopy", url);
        Snackbar.Add(S[shared ? "Shared" : "CopiedToClipboard"], K7Severity.Success);
    }

    private void GoToArtist()
    {
        _menuOpen = false;
        var artistId = Audio.CurrentTrack?.ArtistId ?? _trackDetails?.ArtistId;
        if (artistId is null) return;
        Audio.ToggleFullScreen();
        Navigation.NavigateTo($"/music/artists/{artistId}");
    }

    private void GoToAlbum()
    {
        _menuOpen = false;
        var albumId = _trackDetails?.AlbumId;
        if (albumId is null) return;
        Audio.ToggleFullScreen();
        Navigation.NavigateTo($"/music/albums/{albumId}");
    }

    private async Task SaveQueueAsPlaylist()
    {
        _menuOpen = false;
        if (Audio.Queue.Count == 0) return;

        var reference = await DialogService.ShowAsync<CreatePlaylistDialog>(S["SaveQueueAsPlaylist"]);
        var result = await reference.Result;
        if (result.Canceled || result.Data is not Guid playlistId) return;

        foreach (var item in Audio.Queue)
        {
            await PlaylistService.AddPlaylistItemAsync(playlistId, item.MediaId);
        }

        Snackbar.Add(S["QueueSavedAsPlaylist"], K7Severity.Success);
    }

    private async Task AddToPlaylist()
    {
        _menuOpen = false;
        var track = Audio.CurrentTrack;
        if (track is null) return;

        var parameters = new K7DialogParameters { ["MediaId"] = track.MediaId };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AddToPlaylistDialog>(S["AddToPlaylist"], parameters, options);
    }

    private async Task ToggleVisualizer()
    {
        _menuOpen = false;

        if (!_visualizerAvailable)
        {
            Snackbar.Add(S["VisualizerUnavailable"], K7Severity.Normal);
            return;
        }

        _visualizerEnabled = !_visualizerEnabled;

        try
        {
            if (_visualizerEnabled)
            {
                await Task.Yield();
                await PlaybackAssetLoader.EnsureAsync(JS);
                await JS.InvokeVoidAsync("K7.Visualizer.start", _visualizerCanvas, _waveformPeaks);
            }
            else
            {
                await JS.InvokeVoidAsync("K7.Visualizer.stop");
            }
        }
        catch (JSException)
        {
            _visualizerEnabled = false;
            _visualizerAvailable = false;
            Snackbar.Add(S["VisualizerUnavailable"], K7Severity.Normal);
        }
    }

    internal static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            return "0:00";

        var ts = TimeSpan.FromSeconds(seconds);
        return ts.Hours > 0
            ? $"{ts.Hours:0}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:0}:{ts.Seconds:00}";
    }

    private async Task ShowTrackInfo()
    {
        _menuOpen = false;
        _view = FullScreenView.Info;
        await LoadTrackDetailsAsync();
    }

    private static string FormatChannels(AudioFileTrackDto? audioTrack)
    {
        if (audioTrack is null) return "-";
        if (!string.IsNullOrEmpty(audioTrack.ChannelLayout))
            return $"{audioTrack.Channels} ({audioTrack.ChannelLayout})";
        return audioTrack.Channels.ToString();
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.Hours > 0
            ? $"{duration.Hours}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes}:{duration.Seconds:00}";
    }

    private static string FormatFileSize(long bytes)
    {
        return bytes switch
        {
            >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
            >= 1_048_576 => $"{bytes / 1_048_576.0:F1} MB",
            >= 1024 => $"{bytes / 1024.0:F0} KB",
            _ => $"{bytes} B"
        };
    }
}
