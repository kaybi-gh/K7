using System.Security.Claims;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Dtos.Entities.Persons;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Dtos.Entities.Reviews;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Search;
using K7.Shared.Dtos.SharedProfiles;
using K7.Shared.Dtos.Users;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.DesignSystem.Mocks;

public sealed class MockAuthStateProvider : AuthenticationStateProvider
{
    private static readonly AuthenticationState _state = new(
        new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "Design User"),
                new Claim(ClaimTypes.NameIdentifier, "design-user-id"),
                new Claim(ClaimTypes.Role, "Admin"),
            ],
            authenticationType: "mock")));

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
        => Task.FromResult(_state);
}

public sealed class MockCustomAuthStateProvider : ICustomAuthenticationStateProvider
{
    public event EventHandler? AccessTokenChanged
    {
        add { }
        remove { }
    }

    public Task LoginAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoginAsGuestAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoginWithDeviceCodeAsync(Func<DeviceCodeInfo, Task> onDeviceCodeReceived, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> TryRefreshAsync(
        CancellationToken cancellationToken = default,
        string? rejectedAccessToken = null,
        bool forceRefresh = false) => Task.FromResult(true);
    public Task<bool> SwitchToUserAsync(string identityUserId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public void SignInOffline(LocalUser user) { }
    public Task EndSessionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LogoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockFeatureAccessService : IFeatureAccessService
{
    public Task<bool> HasCapabilityAsync(Capability capability) => Task.FromResult(true);
    public Task<string?> GetRoleAsync() => Task.FromResult<string?>("admin");
}

public sealed class MockClientErrorReporter : IClientErrorReporter
{
    public void ReportError(Exception exception, string? context = null, bool notifyUser = true)
    {
    }
}

public sealed class MockDeviceService : IDeviceService
{
    public string? GetDeviceId() => "design-device";
    public string? GetDeviceUniqueId() => "design-unique-id";
    public ClientType GetClientType() => ClientType.Web;
    public DeviceType? CachedDeviceType => DeviceType.Desktop;
    public Task<DeviceType> GetDeviceTypeAsync() => Task.FromResult(DeviceType.Desktop);
    public Task<K7.Server.Domain.Enums.OperatingSystem> GetOperatingSystemAsync() => Task.FromResult(K7.Server.Domain.Enums.OperatingSystem.Windows);
    public Task<NativeDeviceDetailsDto> GetNativeDeviceDetailsAsync() => Task.FromResult(new NativeDeviceDetailsDto());
    public Task<WebDeviceDetailsDto> GetWebDeviceDetailsAsync() => Task.FromResult(new WebDeviceDetailsDto());
    public Task<List<MediaFormatDto>> GetSupportedMediaFormatsAsync() => Task.FromResult(new List<MediaFormatDto>());
    public Task<DeviceCodecSummaryDto> GetDeviceCodecSummaryAsync() => Task.FromResult(new DeviceCodecSummaryDto
    {
        Containers = ["mp4", "webm"],
        AudioCodecs = ["aac", "opus"],
        VideoCodecs = ["h264", "vp9"]
    });
    public Task<bool> GetHdrSupportAsync() => Task.FromResult(false);
    public Task<CreateDeviceRequest> GenerateCreateDeviceRequestAsync() => Task.FromResult(new CreateDeviceRequest { PlaybackCapabilities = new CreateDeviceRequestPlaybackCapibilities() });
    public string? GetLocalFileUrl(string? localPath) => null;
}

public sealed class MockDeviceStorageService : IDeviceStorageService
{
    public T? Get<T>(PreferenceKey<T> key, T? defaultValue = default) => defaultValue;
    public void Set<T>(PreferenceKey<T> key, T value) { }
    public void Remove<T>(PreferenceKey<T> key) { }
    public void ClearAllPreferences() { }
}

public sealed class MockPageFilterStorage : IPageFilterStorage
{
    public Task<T?> LoadAsync<T>(string key, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default) where T : class =>
        Task.FromResult<T?>(null);

    public Task SaveAsync<T>(string key, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default) where T : class =>
        Task.CompletedTask;

    public Task ClearAsync(string key, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class MockVolumeService : IVolumeService
{
    public bool SupportsNativeVolume => false;
    public double Volume => 1.0;
    public void SetVolume(double volume) { }
}

public sealed class MockStreamUriService : IStreamUriService
{
    public Task<StreamingSessionDto> GetOrCreateSessionAsync(
        Guid indexedFileId,
        int? audioTrackIndex = null,
        int? subtitleTrackIndex = null,
        double? startSeconds = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(new StreamingSessionDto { Id = Guid.NewGuid(), IndexedFileId = indexedFileId, PlaybackSettings = new PlaybackSettingsDto() });

    public Task<StreamingSessionDto?> GetOrCreateRemoteSessionAsync(
        Guid remoteFileId,
        int? audioTrackIndex = null,
        int? subtitleTrackIndex = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult<StreamingSessionDto?>(new StreamingSessionDto { Id = Guid.NewGuid(), IndexedFileId = remoteFileId, PlaybackSettings = new PlaybackSettingsDto() });
}

public sealed class MockLocalUserService : ILocalUserService
{
    public bool IsSingleUserMode { get; set; }
    public List<LocalUser> GetAll() => [];
    public LocalUser? GetLastActive() => null;
    public void SaveOrUpdate(LocalUser user) { }
    public void UpdateRefreshToken(string identityUserId, string refreshToken) { }
    public void ClearRefreshToken(string identityUserId) { }
    public void Remove(string identityUserId) { }
    public void SetLastActiveId(string identityUserId) { }
    public void ClearLastActiveId() { }
    public void SetPin(string identityUserId, string? pin) { }
    public bool VerifyPin(string identityUserId, string pin) => false;
    public void MarkSingleUserUnlocked(string identityUserId) { }
    public void ClearSingleUserUnlocked() { }
    public bool IsSingleUserUnlocked(string identityUserId) => false;
}

public sealed class MockMediaPlayerService : IMediaPlayerService
{
#pragma warning disable CS0067
    public ActivePlayerType ActivePlayer => ActivePlayerType.None;
    public event Action<ActivePlayerType>? ActivePlayerChanged;
#pragma warning restore CS0067
    public void Dispose() { }
}

// --- IAudioPlayerService ---

#pragma warning disable CS0067
public sealed class MockAudioPlayerService : IAudioPlayerService, IDisposable
{
    public event Func<Task>? PlayRequested;
    public event Func<Task>? PauseRequested;
    public event Func<Task>? StopRequested;
    public event Func<double, Task>? SeekRequested;
    public event Func<Task>? MuteRequested;
    public event Func<Task>? UnmuteRequested;
    public event Func<double, Task>? VolumeChangeRequested;
    public event Action<PlayerSource>? SourceChanged;
    public event Action? IsVisibleChanged;
    public event Action<PlaybackState>? PlaybackStateChanged;
    public event Action<double>? DurationChanged;
    public event Action<double>? CurrentTimeChanged;
    public event Action<double>? BufferedTimeChanged;
    public event Action<double>? VolumeChanged;
    public event Action<bool>? IsMutedChanged;
    public event Action? QueueChanged;
    public event Action<AudioQueueItem?>? CurrentTrackChanged;
    public event Action<RepeatMode>? RepeatModeChanged;
    public event Action<bool>? ShuffleChanged;
    public event Action? ActiveRadioChanged;
    public event Action? ActivePlaylistChanged;
    public event Action? RestoredPlaybackStarted;
    public event Func<PlayerSource, double, Task>? CrossfadeRequested;
    public event Action? CrossfadeDurationChanged;
    public event Action? IsFullScreenVisibleChanged;

    public bool IsMuted { get; set; }

    private List<AudioQueueItem> _queue = [];
    private readonly List<AudioQueueItem> _playHistory = [];
    private readonly object _timerLock = new();
    private Timer? _progressTimer;

    public bool IsVisible { get; private set; }
    public bool IsAwaitingRestoredPlay => false;
    public bool IsQueueExhausted => false;
    public IReadOnlyList<AudioQueueItem> Queue => _queue;
    public IReadOnlyList<AudioQueueItem> PlayHistory => _playHistory;
    public AudioQueueItem? CurrentPlayingTrack => CurrentTrack;
    public AudioQueueItem? CurrentDisplayedTrack => CurrentTrack;
    public AudioQueueItem? CurrentTrack { get; private set; }
    public int CurrentIndex { get; private set; }
    public RepeatMode Repeat => RepeatMode.Off;
    public bool Shuffle => false;
    public string? ActiveRadioTitle { get; private set; }
    public string? QueueTitle { get; private set; }
    public Guid? ActivePlaylistId { get; private set; }
    public MusicSessionSourceKind SessionSource { get; private set; }
    public Guid? SessionSourceId { get; private set; }
    public int ShuffleSeed { get; private set; }
    public bool AdaptiveCrossfade => false;
    public double CrossfadeDuration => 0;
    public double CrossfadeTriggerWindow => 0;

    public bool IsFullScreenVisible { get; private set; }
    public PlaybackState PlaybackState { get; set; } = PlaybackState.Idle;
    public double Duration { get; set; }
    public double CurrentTime { get; set; }
    public double BufferedTime { get; set; }
    public double Volume { get; set; } = 1.0;

    public void Play()
    {
        if (CurrentTrack is null) return;
        PlaybackState = PlaybackState.Playing;
        PlaybackStateChanged?.Invoke(PlaybackState);
        StartProgressTimer();
    }

    public void Pause()
    {
        StopProgressTimer();
        PlaybackState = PlaybackState.Paused;
        PlaybackStateChanged?.Invoke(PlaybackState);
    }

    public void HoldResumePosition() { }

    public void Stop()
    {
        StopProgressTimer();
        PlaybackState = PlaybackState.Idle;
        CurrentTime = 0;
        PlaybackStateChanged?.Invoke(PlaybackState);
        CurrentTimeChanged?.Invoke(0);
    }

    public void ForceIdle() => Stop();

    private void StartProgressTimer()
    {
        lock (_timerLock)
        {
            _progressTimer?.Dispose();
            _progressTimer = new Timer(_ => TickProgress(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }
    }

    private void StopProgressTimer()
    {
        lock (_timerLock)
        {
            _progressTimer?.Dispose();
            _progressTimer = null;
        }
    }

    private void TickProgress()
    {
        double currentTime;
        double duration;
        lock (_timerLock)
        {
            if (_progressTimer is null || PlaybackState != PlaybackState.Playing)
                return;

            duration = Duration;
            CurrentTime = Math.Min(CurrentTime + 1, duration);
            currentTime = CurrentTime;
        }

        CurrentTimeChanged?.Invoke(currentTime);
        if (currentTime >= duration && duration > 0)
            _ = OnTrackEndedAsync();
    }

    public void Seek(double time)
    {
        CurrentTime = time;
        CurrentTimeChanged?.Invoke(CurrentTime);
        _ = SeekRequested?.Invoke(time);
    }
    public void Mute() { IsMuted = true; IsMutedChanged?.Invoke(true); }
    public void Unmute() { IsMuted = false; IsMutedChanged?.Invoke(false); }
    public void SetVolume(double volume) { Volume = volume; VolumeChanged?.Invoke(volume); }

    public Task PlayTrackAsync(AudioQueueItem track, CancellationToken cancellationToken = default)
    {
        _queue = [track];
        CurrentIndex = 0;
        SetCurrentTrack(track);
        Play();
        return Task.CompletedTask;
    }

    public Task PlayTracksAsync(
        IEnumerable<AudioQueueItem> tracks,
        int startIndex = 0,
        Guid? playlistId = null,
        MusicSessionSourceKind sourceKind = MusicSessionSourceKind.AdHoc,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        ActiveRadioTitle = null;
        QueueTitle = null;
        ActiveRadioChanged?.Invoke();
        SessionSource = playlistId is Guid ? MusicSessionSourceKind.Playlist : sourceKind;
        SessionSourceId = playlistId ?? sourceId;
        _queue = [.. tracks];
        CurrentIndex = startIndex;
        if (_queue.Count > 0) { SetCurrentTrack(_queue[CurrentIndex]); Play(); }
        return Task.CompletedTask;
    }

    public Task PlayShuffledAsync(
        IEnumerable<AudioQueueItem> tracks,
        Guid? playlistId = null,
        MusicSessionSourceKind sourceKind = MusicSessionSourceKind.AdHoc,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        var list = tracks as IList<AudioQueueItem> ?? tracks.ToList();
        if (list.Count == 0)
            return Task.CompletedTask;

        return PlayTracksAsync(list, Random.Shared.Next(list.Count), playlistId, sourceKind, sourceId, cancellationToken);
    }

    public Task PlayRadioAsync(IEnumerable<AudioQueueItem> tracks, string radioTitle, int startIndex = 0, CancellationToken cancellationToken = default)
    {
        ActiveRadioTitle = radioTitle;
        ActiveRadioChanged?.Invoke();
        _queue = [.. tracks];
        CurrentIndex = startIndex;
        if (_queue.Count > 0) { SetCurrentTrack(_queue[CurrentIndex]); Play(); }
        return Task.CompletedTask;
    }

    public void SetQueueTitle(string? title) { QueueTitle = title; QueueChanged?.Invoke(); }

    public void AddToQueue(AudioQueueItem track) => AddToQueue([track]);
    public void AddToQueue(IReadOnlyList<AudioQueueItem> tracks)
    {
        if (tracks.Count == 0)
            return;
        _queue.AddRange(tracks);
        QueueChanged?.Invoke();
    }
    public void AddToQueueNext(AudioQueueItem track) { _queue.Insert(CurrentIndex + 1, track); QueueChanged?.Invoke(); }
    public void RemoveFromQueue(int index) { if (index >= 0 && index < _queue.Count) { _queue.RemoveAt(index); QueueChanged?.Invoke(); } }
    public void ClearQueue() { _queue.Clear(); QueueChanged?.Invoke(); }

    public void RestorePaused(MusicSessionSnapshotDto snapshot, bool replace = false)
    {
        if (!replace && _queue.Count > 0)
            return;

        _queue = snapshot.Items.Select(item => new AudioQueueItem
        {
            IndexedFileId = item.IndexedFileId,
            MediaId = item.MediaId,
            Title = item.Title,
            Artist = item.Artist ?? string.Empty,
            AlbumTitle = item.AlbumTitle ?? string.Empty
        }).ToList();
        CurrentIndex = 0;
        CurrentTrack = _queue.FirstOrDefault();
        IsVisible = CurrentTrack is not null;
        PlaybackState = PlaybackState.Paused;
        RestoredPlaybackStarted?.Invoke();
    }

    public Task<PlayerSource?> ResolveRestoredSourceAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<PlayerSource?>(null);

    public void CompleteRestoredPrepare() { }

    public void ReplaceQueueFromSource(IReadOnlyList<AudioQueueItem> tracks, Guid currentMediaId, bool shuffle, int shuffleSeed)
    {
        _queue = tracks.ToList();
        CurrentIndex = Math.Max(0, _queue.FindIndex(t => t.MediaId == currentMediaId));
        ShuffleSeed = shuffle ? shuffleSeed : 0;
        CurrentTrack = _queue.ElementAtOrDefault(CurrentIndex);
        QueueChanged?.Invoke();
    }

    public Task SkipToIndexAsync(int index, CancellationToken cancellationToken = default)
    {
        if (index < 0 || index >= _queue.Count || index == CurrentIndex) return Task.CompletedTask;
        CurrentIndex = index;
        SetCurrentTrack(_queue[CurrentIndex]);
        Play();
        return Task.CompletedTask;
    }

    public Task NextAsync(CancellationToken cancellationToken = default)
    {
        if (_queue.Count == 0) return Task.CompletedTask;
        CurrentIndex = (CurrentIndex + 1) % _queue.Count;
        SetCurrentTrack(_queue[CurrentIndex]);
        Play();
        return Task.CompletedTask;
    }

    public Task PreviousAsync(CancellationToken cancellationToken = default)
    {
        if (_queue.Count == 0) return Task.CompletedTask;
        CurrentIndex = (CurrentIndex - 1 + _queue.Count) % _queue.Count;
        SetCurrentTrack(_queue[CurrentIndex]);
        Play();
        return Task.CompletedTask;
    }

    public void SyncCurrentIndexFromExternalPlayer(int index)
    {
        if (index < 0 || index >= _queue.Count || index == CurrentIndex)
            return;
        CurrentIndex = index;
        SetCurrentTrack(_queue[CurrentIndex]);
    }

    public void ToggleShuffle() { }
    public void SetShuffle(bool enabled) { }
    public void CycleRepeatMode() { }
    public void SetRepeat(RepeatMode mode) { }
    public void ToggleAdaptiveCrossfade() { }
    public void SetCrossfadeDuration(double seconds) { }
    public Task OnCrossfadeNeededAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void NotifyCrossfadeCompleted() { }

    // Loudness normalization
    public event Action? LoudnessSettingsChanged;
    public bool LoudnessEnabled => true;
    public double LoudnessTargetLufs => -14.0;
    public double LoudnessPreampDb => 0.0;
    public bool LimiterEnabled => true;
    public void SetLoudnessEnabled(bool enabled) => LoudnessSettingsChanged?.Invoke();
    public void SetLoudnessTargetLufs(double lufs) => LoudnessSettingsChanged?.Invoke();
    public void SetLoudnessPreampDb(double db) => LoudnessSettingsChanged?.Invoke();
    public void SetLimiterEnabled(bool enabled) => LoudnessSettingsChanged?.Invoke();

    // EQ
    public event Action? EqSettingsChanged;
    public bool EqEnabled => false;
    public double[] EqBands => new double[10];
    public string? EqPresetName => null;
    public void SetEqEnabled(bool enabled) => EqSettingsChanged?.Invoke();
    public void SetEqBands(double[] bands) => EqSettingsChanged?.Invoke();
    public void SetEqPresetName(string? name) => EqSettingsChanged?.Invoke();

    // Player UX settings
    public event Action? PlayerUxSettingsChanged;
    public bool ShowFullscreenOnPlay => false;
    public int SkipBackSeconds => 5;
    public int SkipForwardSeconds => 15;
    public bool KeepScreenOn => false;
    public void SetShowFullscreenOnPlay(bool value) => PlayerUxSettingsChanged?.Invoke();
    public void SetSkipBackSeconds(int value) => PlayerUxSettingsChanged?.Invoke();
    public void SetSkipForwardSeconds(int value) => PlayerUxSettingsChanged?.Invoke();
    public void SetKeepScreenOn(bool value) => PlayerUxSettingsChanged?.Invoke();

    // Gapless
    public event Func<PlayerSource, Task>? GaplessPrebufferRequested;
    public Task OnGaplessPrebufferNeededAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public bool StopAfterCurrentTrack => false;
    public event Action? StopAfterCurrentTrackCompleted;
    public event Func<double, Task>? FadeOutRequested;
    public event Func<Task>? FadeResetRequested;
    public void RequestStopAfterCurrentTrack() { }
    public void ClearStopAfterCurrentTrack() { }

    public void ToggleFullScreen() { IsFullScreenVisible = !IsFullScreenVisible; IsFullScreenVisibleChanged?.Invoke(); }
    public Task ShowAsync() { IsVisible = true; IsVisibleChanged?.Invoke(); return Task.CompletedTask; }
    public Task HideAsync() { IsVisible = false; IsVisibleChanged?.Invoke(); return Task.CompletedTask; }

    public Task OnTrackEndedAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentIndex + 1 < _queue.Count) return NextAsync(cancellationToken);
        Stop();
        return Task.CompletedTask;
    }

    public Task RecoverAfterNativePlaybackFailureAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public event Action<AudioQueueItem, string>? TrackPlaybackFailed { add { } remove { } }
    public Task OnPlaybackFailedAsync(string? detail, CancellationToken cancellationToken = default) => Task.CompletedTask;

    private void SetCurrentTrack(AudioQueueItem track)
    {
        StopProgressTimer();
        CurrentTrack = track;
        Duration = track.Duration ?? 180;
        CurrentTime = 0;
        DurationChanged?.Invoke(Duration);
        CurrentTimeChanged?.Invoke(0);
        CurrentTrackChanged?.Invoke(CurrentTrack);
        QueueChanged?.Invoke();
        IsVisible = true;
        IsVisibleChanged?.Invoke();
    }

    // Legacy helper kept for compat
    public void SetDemoTrack(AudioQueueItem track) => SetCurrentTrack(track);

    public void Dispose() => StopProgressTimer();
}

// --- Server API mocks ---

public sealed class MockK7ServerService : IK7ServerService
{
    public HttpClient HttpClient { get; } = new();

    // Only the server root resolves: a LAN-style address keeps the Cast section in the catalog.
    public Uri? GetAbsoluteUri(string? relativePath) =>
        relativePath == "/" ? new Uri("https://k7.example/") : null;
}

public sealed class MockFederationService : IFederationService
{
    public Task<List<PeerServerDto>> GetPeerServersAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new List<PeerServerDto>());

    public Task<List<PeerRequestDto>> GetPeerRequestsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new List<PeerRequestDto>());

    public Task RequestPeerAsync(string remoteUrl, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task AcceptPeerAsync(Guid requestId, IReadOnlyList<Guid> sharedLibraryIds, bool autoShareNewLibraries = false, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RejectPeerAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UpdatePeerAsync(Guid peerId, UpdatePeerRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<bool> TestPeerAsync(Guid peerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task RevokePeerAsync(Guid peerId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SyncPeerAsync(Guid peerId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<List<PeerShareAgreementDto>> DiscoverPeerLibrariesAsync(Guid peerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new List<PeerShareAgreementDto>());

    public Task<IndexedFileDto?> GetRemoteFileDetailsAsync(Guid remoteFileId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IndexedFileDto?>(null);
}

public sealed class MockMediaService : IMediaService
{
    public Task<PaginatedListDto<HomeFeedItemDto>?> GetHomeFeedAsync(GetHomeFeedQuery query, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<HomeFeedItemDto>?>(null);
    public Task<List<MediaFormatDto>> GetMediaFormatsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<MediaFormatDto>());
    public Task<MovieDto?> GetMovieAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false) => Task.FromResult<MovieDto?>(null);
    public Task<MediaDto?> GetMediaAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false) => Task.FromResult<MediaDto?>(null);
    public Task<PaginatedListDto<LiteMediaDto>?> GetLiteMediasAsync(GetMediasWithPaginationQuery query, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<LiteMediaDto>?>(null);
    public Task<PaginatedListDto<LiteMediaDto>?> QueryMediasAsync(QueryMediasRequest request, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<LiteMediaDto>?>(null);
    public Task<TrackLyricsDto?> FetchTrackLyricsAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult<TrackLyricsDto?>(null);
    public Task<MediaTagsDto?> GetMediaTagsAsync(GetMediaTagsQuery query, CancellationToken cancellationToken = default) => Task.FromResult<MediaTagsDto?>(null);

    public Task<IReadOnlyList<string>?> GetMediaBrowseFilterSuggestionsAsync(GetMediaBrowseFilterSuggestionsQuery query, CancellationToken cancellationToken = default)
    {
        string[] samples = query.Field switch
        {
            nameof(DynamicPlaylistField.ActorName) => ["Leonardo DiCaprio", "Tom Hanks", "Bryan Cranston"],
            nameof(DynamicPlaylistField.ArtistName) => ["Daft Punk", "Radiohead", "Bjork"],
            nameof(DynamicPlaylistField.Title) => ["Inception", "OK Computer", "Breaking Bad"],
            nameof(DynamicPlaylistField.AlbumTitle) => ["OK Computer", "Discovery", "Random Access Memories"],
            "Studio" => ["Warner Bros.", "Universal Pictures", "Paramount Pictures"],
            "Network" => ["HBO", "Netflix", "AMC"],
            _ => []
        };

        if (string.IsNullOrWhiteSpace(query.SearchText))
            return Task.FromResult<IReadOnlyList<string>?>(samples.Take(query.Limit).ToList());

        var term = query.SearchText.Trim();
        var matches = samples
            .Where(s => s.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Take(query.Limit)
            .ToList();

        return Task.FromResult<IReadOnlyList<string>?>(matches);
    }
    public Task<PersonDto?> GetPersonAsync(Guid id, CancellationToken cancellationToken = default, bool bypassCache = false) => Task.FromResult<PersonDto?>(null);
    public Task<PaginatedListDto<PersonDto>?> GetPersonsAsync(GetPersonsWithPaginationQuery query, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<PersonDto>?>(null);
    public Task<IEnumerable<MetadataSearchResult>> SearchMetadataAsync(string query, int? year = null, string? providerId = null, MediaType? mediaType = null, Guid? libraryId = null, string? language = null, Guid? mediaId = null, CancellationToken cancellationToken = default) => Task.FromResult(Enumerable.Empty<MetadataSearchResult>());
    public Task ReidentifyIndexedFileAsync(Guid id, ReidentifyIndexedFileRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<EpisodeMetadataSourceDto?> GetEpisodeMetadataSourceAsync(Guid episodeId, string? providerName = null, int? seasonNumber = null, CancellationToken cancellationToken = default) => Task.FromResult<EpisodeMetadataSourceDto?>(new()
    {
        EpisodeId = episodeId,
        SeasonNumber = 1,
        EpisodeNumber = 3,
        NumberingProviderName = "tvdb",
        ProviderNames = ["tvdb", "tmdb"],
        ListedProviderName = providerName ?? "tvdb",
        ListedSeasonNumber = seasonNumber ?? 1,
        FileRuntime = 48,
        Candidates = [.. Enumerable.Range(1, 24).Select(number => new EpisodeMetadataCandidateDto
        {
            SeasonNumber = seasonNumber ?? 1,
            EpisodeNumber = number,
            Title = $"Episode {number}",
            Runtime = 40 + number
        })]
    });
    public Task SetEpisodeMetadataSourceAsync(Guid episodeId, SetEpisodeMetadataSourceRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ReidentifyMediaAsync(Guid id, ReidentifyMediaRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task KeepLocalMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RestartMusicAlbumIdentificationAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RefreshMediaMetadataAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateMediaMetadataAsync(Guid id, UpdateMediaMetadataRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> UploadMediaPictureAsync(Guid mediaId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task DeleteMediaPictureAsync(Guid mediaId, Guid pictureId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<ProviderImageDto>> GetMediaProviderImagesAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProviderImageDto>>([]);
    public Task<Guid> ImportMediaPictureFromUrlAsync(Guid mediaId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task<Guid?> GenerateEpisodeStillFromSourceAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);
    public Task RefreshPersonMetadataAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdatePersonMetadataAsync(Guid id, UpdatePersonMetadataRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> UploadPersonPictureAsync(Guid personId, Stream stream, string fileName, MetadataPictureType pictureType, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task DeletePersonPictureAsync(Guid personId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> ImportPersonPictureFromUrlAsync(Guid personId, ImportMediaPictureFromUrlRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task<IReadOnlyList<ProviderImageDto>> GetPersonProviderImagesAsync(Guid personId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProviderImageDto>>([]);
    public Task<LiteSerieEpisodeDto?> GetNextEpisodeAsync(Guid serieId, Guid currentEpisodeId, CancellationToken cancellationToken = default) => Task.FromResult(currentEpisodeId == DemoCredits.EpisodeId ? DemoCredits.NextEpisode : null);
    public Task<LiteSerieEpisodeDto?> GetEpisodeToPlayAsync(Guid serieId, CancellationToken cancellationToken = default) => Task.FromResult<LiteSerieEpisodeDto?>(null);
    public Task<IReadOnlyList<K7.Shared.Dtos.Entities.Medias.MediaSegmentDto>> GetMediaSegmentsAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult(mediaId == DemoCredits.EpisodeId ? DemoCredits.Segments : []);
    public Task DetectMediaSegmentsAsync(Guid seasonId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public string? GetMediaThemeSongUrl(Guid mediaId) => null;
    public Task<List<LiteMediaDto>> GetSimilarMediaAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult(new List<LiteMediaDto>());

    public Task<MediaSuggestionsDto> GetMediaSuggestionsAsync(Guid mediaId, bool similar = true, bool samePerson = true, CancellationToken cancellationToken = default) => Task.FromResult(new MediaSuggestionsDto());
    public Task<IReadOnlyList<LiteMusicTrackDto>> GetArtistTopTracksAsync(Guid artistId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LiteMusicTrackDto>>([]);
    public Task<IReadOnlyList<LiteMusicArtistDto>> GetSimilarMusicArtistsAsync(Guid artistId, int count = 12, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LiteMusicArtistDto>>([]);
    public Task<IReadOnlyList<PlayedMusicTrackDto>> GetTopMusicTracksAsync(Guid[]? libraryIds = null, int count = 20, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PlayedMusicTrackDto>>([]);
    public Task<MusicHitParadeDto?> GetMusicHitParadeAsync(
        string period = MusicHitParadePeriods.All,
        string scope = MusicHitParadeScopes.Personal,
        int count = 50,
        DateTime? from = null,
        DateTime? to = null,
        int? year = null,
        int? month = null,
        string? season = null,
        CancellationToken cancellationToken = default) => Task.FromResult<MusicHitParadeDto?>(null);
    public Task<List<K7.Shared.Dtos.Entities.Persons.PersonKnownForItemDto>> GetPersonKnownForAsync(Guid personId, CancellationToken cancellationToken = default) => Task.FromResult(new List<K7.Shared.Dtos.Entities.Persons.PersonKnownForItemDto>());
    public Task<SetMediaWatchStateResultDto?> SetMediaWatchStateAsync(Guid mediaId, bool watched, WatchStateScope scope = WatchStateScope.Item, CancellationToken cancellationToken = default) =>
        Task.FromResult<SetMediaWatchStateResultDto?>(new SetMediaWatchStateResultDto { AffectedMediaIds = [mediaId] });
    public Task DismissFromContinueWatchingAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockLibraryService : ILibraryService
{
    public Task<List<LibraryDto>> GetLibrariesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<LibraryDto>());
    public Task<List<LibraryGroupDto>> GetLibraryGroupsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<LibraryGroupDto>());
    public Task<PaginatedListDto<LibraryDto>> GetLibrariesPageAsync(LibrariesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<LibraryDto> { Items = [], TotalCount = 0 });
    public Task<PaginatedListDto<LibraryGroupDto>> GetLibraryGroupsPageAsync(LibraryGroupsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<LibraryGroupDto> { Items = [], TotalCount = 0 });
    public Task<List<LibraryStatisticsDto>> GetLibraryStatisticsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<LibraryStatisticsDto>());
    public Task<Guid> CreateLibraryAsync(CreateLibraryRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task UpdateLibraryAsync(Guid id, UpdateLibraryRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteLibraryAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task IndexLibraryFilesAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<int> QueueSubtitlePreExtractionAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task<int> QueueLyricsFetchAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task RematchLibraryMediaAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<int> RefreshLibraryMetadataAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task<DirectoryContentDto?> GetDirectoriesAsync(string? path = null, CancellationToken cancellationToken = default) => Task.FromResult<DirectoryContentDto?>(null);
    public Task<List<MetadataProviderInfoDto>> GetMetadataProvidersAsync(LibraryMediaType? mediaType = null, CancellationToken cancellationToken = default) => Task.FromResult(new List<MetadataProviderInfoDto>());
    public Task<Guid> UploadLibraryGroupCoverAsync(Guid libraryGroupId, Stream stream, string fileName, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task<Guid> SetLibraryGroupCoverFromPictureAsync(Guid libraryGroupId, Guid sourcePictureId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task RemoveLibraryGroupCoverAsync(Guid libraryGroupId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<LibraryPictureDto>> GetLibraryPicturesAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.FromResult(new List<LibraryPictureDto>());
    public Task UpdateLibraryGroupAsync(Guid id, UpdateLibraryGroupRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteLibraryGroupAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockPlaylistService : IPlaylistService
{
    public Task<PaginatedListDto<LitePlaylistDto>?> GetPlaylistsAsync(int pageNumber = 1, int pageSize = 20, MediaType? mediaType = null, LibraryItemOrderingOption? orderBy = null, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<LitePlaylistDto>?>(null);
    public Task<PlaylistDto?> GetPlaylistAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<PlaylistDto?>(null);
    public Task<PaginatedListDto<PlaylistItemDto>?> GetPlaylistItemsAsync(Guid playlistId, int pageNumber = 1, int pageSize = 50, bool includeUnavailable = false, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<PlaylistItemDto>?>(null);
    public Task<Guid> CreatePlaylistAsync(CreatePlaylistRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task UpdatePlaylistAsync(Guid id, UpdatePlaylistRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeletePlaylistAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> UploadPlaylistCoverAsync(Guid playlistId, Stream stream, string fileName, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task<Guid> SetPlaylistCoverFromPictureAsync(Guid playlistId, Guid sourcePictureId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task RemovePlaylistCoverAsync(Guid playlistId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> AddPlaylistItemAsync(Guid playlistId, Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task RemovePlaylistItemAsync(Guid playlistId, Guid itemId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SetPlaylistOrderAsync(Guid playlistId, IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RecordPlaylistPlaybackAsync(Guid playlistId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<PaginatedListDto<LiteDynamicPlaylistDto>?> GetDynamicPlaylistsAsync(int pageNumber = 1, int pageSize = 20, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<LiteDynamicPlaylistDto>?>(null);
    public Task<DynamicPlaylistDto?> GetDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<DynamicPlaylistDto?>(null);
    public Task<Guid> CreateDynamicPlaylistAsync(CreateDynamicPlaylistRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task UpdateDynamicPlaylistAsync(Guid id, UpdateDynamicPlaylistRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task EvaluateDynamicPlaylistAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockStreamingService : IStreamingService
{
    public Task<IndexedFileStreamUri?> GetIndexedFileStreamUriAsync(GetIndexedFileStreamsUriQuery query, CancellationToken cancellationToken = default) => Task.FromResult<IndexedFileStreamUri?>(null);
    public Task<StreamingSessionDto?> CreateStreamSessionAsync(CreateStreamSessionRequest request, CancellationToken cancellationToken = default) => Task.FromResult<StreamingSessionDto?>(null);
    public Task<StreamingSessionDto?> CreateRemoteStreamSessionAsync(CreateRemoteStreamSessionRequest request, CancellationToken cancellationToken = default) => Task.FromResult<StreamingSessionDto?>(null);
    public Task ReportPlaybackProgressAsync(Guid mediaId, Guid sessionId, Guid referenceId, double position, double duration, int state, Guid? deviceId = null, Guid? playlistId = null, Guid? sharedProfileId = null, Guid? syncPlayGroupId = null, int? audioTrackIndex = null, int? subtitleTrackIndex = null, Guid? indexedFileId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<string?> GenerateEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task RevokeEphemeralTokenAsync(Guid streamSessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<SubtitleVttAvailability> GetSubtitleVttAvailabilityAsync(Guid indexedFileId, int subtitleTrackIndex, CancellationToken cancellationToken = default) =>
        Task.FromResult(SubtitleVttAvailability.Ready);
}

public sealed class MockDeviceApiService : IDeviceApiService
{
    public Task<Guid> CreateDeviceAsync(CreateDeviceRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task UpdateDeviceAsync(Guid deviceId, UpdateDeviceRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task AttachCurrentUserToDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<PaginatedListDto<DeviceDto>?> GetDevicesAsync(GetDevicesQuery? query = null, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<DeviceDto>?>(null);
    public Task<DeviceDto?> GetDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default) => Task.FromResult<DeviceDto?>(null);
    public Task<int> DeleteDevicesAsync(IReadOnlyList<Guid> deviceIds, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task DeleteDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockUserAdminService : IUserAdminService
{
    public Task<List<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<UserDto>());
    public Task<List<UserDto>> GetUsersAsync(bool includeSystemUsers, CancellationToken cancellationToken = default) => Task.FromResult(new List<UserDto>());
    public Task<PaginatedListDto<UserDto>> GetUsersPageAsync(UsersPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<UserDto> { Items = [], TotalCount = 0 });
    public Task<UserDto?> GetCurrentUserAsync(CancellationToken cancellationToken = default) => Task.FromResult<UserDto?>(null);
    public Task UpdateUserRoleAsync(Guid userId, UpdateUserRoleRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<K7.Shared.Dtos.SettingOverrideDto>> GetUserSettingOverridesAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(new List<K7.Shared.Dtos.SettingOverrideDto>());
    public Task UpdateUserCapabilitiesAsync(Guid userId, UpdateUserCapabilitiesRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ToggleUserActiveAsync(Guid userId, bool isActive, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateUserLibraryExclusionsAsync(Guid userId, UpdateUserLibraryExclusionsRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateUserMediaExclusionsAsync(Guid userId, UpdateUserMediaExclusionsRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> ToggleMediaExclusionAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<List<LiteMediaDto>> GetSelfMediaExclusionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<LiteMediaDto>());
    public Task UpdateUserPinAsync(Guid userId, string? pin, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<PaginatedListDto<ContentRestrictionProfileDto>> GetContentRestrictionProfilesPageAsync(RestrictionProfilesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<ContentRestrictionProfileDto> { Items = [], TotalCount = 0 });
    public Task<List<ContentRestrictionProfileDto>> GetContentRestrictionProfilesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<ContentRestrictionProfileDto>());
    public Task<Guid> CreateContentRestrictionProfileAsync(CreateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task UpdateContentRestrictionProfileAsync(Guid id, UpdateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteContentRestrictionProfileAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task AssignContentRestrictionProfileAsync(Guid userId, Guid? profileId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateUserAgeRestrictionAsync(Guid userId, UpdateAgeRestrictionRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<RestrictedMediaPreviewDto>> PreviewRestrictedMediasAsync(Guid profileId, CancellationToken cancellationToken = default) => Task.FromResult(new List<RestrictedMediaPreviewDto>());
    public Task<string?> GetUserLanguageAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task UpdateUserLanguageAsync(string language, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteUserLanguageAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<UserDto> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new UserDto { Id = Guid.Empty, UserName = null, Role = "Admin", Created = DateTimeOffset.UtcNow, IsActive = true, IsGuest = false, HasPin = false, CapabilityOverrides = [], LibraryExclusions = [], MediaExclusions = [] });
    public Task MergeUsersAsync(Guid sourceUserId, Guid targetUserId, MergeStrategy? strategy = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserPasswordAsync(Guid userId, ResetUserPasswordRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UnlockUserAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RevokeUserSessionsAsync(Guid userId, Guid? keepDeviceId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateUserGuardiansAsync(Guid userId, UpdateUserGuardiansRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<ManagedAccountDto>> GetManagedAccountsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<ManagedAccountDto>());
    public Task UpdateProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UploadAvatarAsync(Stream stream, string fileName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveAvatarAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SetPasswordAsync(SetPasswordRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemovePasswordAsync(RemovePasswordRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateEmailAsync(UpdateEmailRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteAccountAsync(DeleteAccountRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RestoreUserAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> VerifyUserPinAsync(Guid userId, string pin, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<LoginMethodsDto> GetLoginMethodsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new LoginMethodsDto { HasPassword = true, CanRemovePassword = false, TwoFactorEnabled = false, RecoveryCodesLeft = 0, ExternalLogins = [], CanLinkOidc = false, LocalSignInEnabled = true });
    public Task UnlinkExternalLoginAsync(string provider, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(new TwoFactorStatusDto { IsEnabled = false, HasAuthenticator = false, RecoveryCodesLeft = 0 });
    public Task<TwoFactorSetupDto> BeginTwoFactorSetupAsync(CancellationToken cancellationToken = default) => Task.FromResult(new TwoFactorSetupDto { SharedKey = "abcd efgh", AuthenticatorUri = "otpauth://totp/K7:user?secret=abcdefgh&issuer=K7&digits=6" });
    public Task<RecoveryCodesDto> VerifyTwoFactorSetupAsync(VerifyTwoFactorRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new RecoveryCodesDto { RecoveryCodes = ["code-1", "code-2"] });
    public Task<RecoveryCodesDto> GenerateTwoFactorRecoveryCodesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new RecoveryCodesDto { RecoveryCodes = ["code-1", "code-2"] });
    public Task DisableTwoFactorAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockRatingService : IRatingService
{
    public Task RateMediaAsync(Guid mediaId, int value, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockReviewService : IReviewService
{
    public Task<IReadOnlyList<MediaReviewDto>> GetMediaReviewsAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MediaReviewDto>>([]);

    public Task<IReadOnlyList<FederatedReviewDto>> GetFederatedMediaReviewsAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederatedReviewDto>>([]);

    public Task UpsertMediaReviewAsync(Guid mediaId, UpsertMediaReviewRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<FederationPrivacySettingsDto> GetFederationPrivacyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new FederationPrivacySettingsDto());

    public Task UpdateFederationPrivacyAsync(FederationPrivacySettingsDto settings, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<ReviewPreferencesDto> GetReviewPreferencesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ReviewPreferencesDto());

    public Task UpdateReviewPreferencesAsync(ReviewPreferencesDto preferences, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<FederationSocialPolicyDto> GetFederationSocialPolicyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new FederationSocialPolicyDto());

    public Task UpdateFederationSocialPolicyAsync(FederationSocialPolicyDto policy, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<FederationGrantTargetDto>> GetFederationGrantTargetsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederationGrantTargetDto>>([]);

    public Task<IReadOnlyList<FederatedCollectionViewDto>> GetFederatedCollectionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederatedCollectionViewDto>>([]);

    public Task<IReadOnlyList<FederatedPlaylistViewDto>> GetFederatedPlaylistsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederatedPlaylistViewDto>>([]);

    public Task<IReadOnlyList<FederatedDynamicPlaylistViewDto>> GetFederatedDynamicPlaylistsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederatedDynamicPlaylistViewDto>>([]);

    public Task<IReadOnlyList<FederatedPlaybackHistoryViewDto>> GetFederatedPlaybackHistoryAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FederatedPlaybackHistoryViewDto>>([]);

    public Task<IReadOnlyList<SocialUserReviewViewDto>> GetMyMediaReviewsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SocialUserReviewViewDto>>([]);

    public Task<int> GetMyMediaReviewCountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task<MyMediaReviewStateDto?> GetMyMediaReviewAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        Task.FromResult<MyMediaReviewStateDto?>(null);

    public Task DeleteMediaReviewAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class MockSocialUserService : ISocialUserService
{
    public Task<IReadOnlyList<SocialUserDirectoryEntryDto>> GetSocialUserDirectoryAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SocialUserDirectoryEntryDto>>([]);

    public Task<SocialUserProfileDto?> GetLocalUserProfileAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<SocialUserProfileDto?>(null);

    public Task<SocialUserProfileDto?> GetFederatedUserProfileAsync(Guid peerServerId, Guid originUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult<SocialUserProfileDto?>(null);

    public Task<IReadOnlyList<SharedCollectionBrowseDto>> GetSharedCollectionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SharedCollectionBrowseDto>>([]);

    public Task<IReadOnlyList<SharedPlaylistBrowseDto>> GetSharedPlaylistsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SharedPlaylistBrowseDto>>([]);

    public Task<Guid> CopyFederatedPlaylistAsync(Guid peerServerId, Guid originUserId, Guid playlistId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Guid.NewGuid());

    public Task<SocialDiscoveryStateDto> GetSocialDiscoveryStateAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new SocialDiscoveryStateDto());
}

public sealed class MockBackgroundTaskService : IBackgroundTaskService
{
    public Task<PaginatedListDto<BackgroundTaskDto>> GetBackgroundTasksAsync(int pageNumber = 1, int pageSize = 20, IReadOnlyCollection<BackgroundTaskStatus>? statuses = null, IReadOnlyCollection<string>? names = null, IReadOnlyCollection<BackgroundTaskTriggeredBy>? triggeredBy = null, string? sortBy = null, bool sortDescending = true, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<BackgroundTaskDto>());
    public Task<BackgroundTaskDto> GetBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(new BackgroundTaskDto { Id = Guid.Empty, Name = "" });
    public Task DeleteBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task CancelBackgroundTaskAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<BackgroundTaskSettingsDto> GetSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new BackgroundTaskSettingsDto
    {
        WorkerCount = 1,
        Lanes = Enum.GetValues<BackgroundTaskLane>()
            .Select(lane => new LaneLimitDto { Lane = lane, Limit = 1, ActiveCount = 0, PendingCount = 0 })
            .ToList(),
        MetadataProviders =
        [
            new MetadataProviderStatsDto { Provider = "tmdb", Limit = 1, ActiveCount = 0, PendingCount = 0 },
            new MetadataProviderStatsDto { Provider = "tvdb", Limit = 1, ActiveCount = 0, PendingCount = 0 }
        ]
    });
    public Task UpdateSettingsAsync(UpdateBackgroundTaskSettingsRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<BackgroundTaskSummaryDto> GetSummaryAsync(
        IReadOnlyCollection<BackgroundTaskStatus>? statusFilter = null,
        IReadOnlyCollection<string>? namesFilter = null,
        CancellationToken cancellationToken = default) => Task.FromResult(new BackgroundTaskSummaryDto { TotalCount = 0, StatusCounts = [], TaskTypeCounts = [] });
}

public sealed class MockDiagnosticsService : IDiagnosticsService
{
    public Task<List<LibraryHealthSummaryDto>> GetDiagnosticsSummaryAsync(CancellationToken cancellationToken = default) => Task.FromResult(new List<LibraryHealthSummaryDto>());
    public Task<PaginatedListDto<DiagnosticItemDto>> GetDiagnosticItemsAsync(Guid? libraryId = null, DiagnosticEntityType? entityType = null, DiagnosticIssue? issue = null, IReadOnlyCollection<DiagnosticIssue>? issues = null, int pageNumber = 1, int pageSize = 20, DiagnosticSeverity? severity = null, string? search = null, bool ignored = false, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<DiagnosticItemDto>());
    public Task<int> FixDiagnosticItemsAsync(IReadOnlyList<Guid> entityIds, DiagnosticFixAction action, Guid? keepEntityId = null, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task<DiagnosticsStateDto?> GetDiagnosticsStateAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult<DiagnosticsStateDto?>(null);
    public Task<DuplicateGroupsDto> GetDuplicateGroupsAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult(new DuplicateGroupsDto { TotalCount = 0, Groups = [] });
    public Task<int> IgnoreDiagnosticItemsAsync(IgnoreDiagnosticItemsRequest request, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task<int> QueueDiagnosticFixesAsync(DiagnosticIssue issue, Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult(0);
    public Task<string?> GetDiagnosticRedactionKeyAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>("design-system");
    public Task<byte[]> SubmitDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default) => Task.FromResult(Array.Empty<byte>());
    public Task<Guid> StoreDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default) => Task.FromResult(Guid.NewGuid());
    public Task<IReadOnlyList<ClientDiagnosticReportListItemDto>> ListDiagnosticReportsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ClientDiagnosticReportListItemDto>>([]);
    public Task<PaginatedListDto<ClientDiagnosticReportListItemDto>> GetDiagnosticReportsPageAsync(ClientDiagnosticReportsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PaginatedListDto<ClientDiagnosticReportListItemDto> { Items = [], TotalCount = 0 });
    public Task<ClientDiagnosticReportFiltersDto?> GetDiagnosticReportFiltersAsync(CancellationToken cancellationToken = default) => Task.FromResult<ClientDiagnosticReportFiltersDto?>(new());
    public Task<byte[]> DownloadDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Array.Empty<byte>());
    public Task DeleteDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<byte[]> DownloadServerDiagnosticReportAsync(CancellationToken cancellationToken = default) => Task.FromResult(Array.Empty<byte>());
}

public sealed class MockServerInfoService : IServerInfoService
{
    public Task<AboutInfoDto?> GetAboutInfoAsync(CancellationToken cancellationToken = default) => Task.FromResult<AboutInfoDto?>(new AboutInfoDto { ServerVersion = "1.0.0" });
    public Task<ServerInfoDto?> GetServerInfoAsync(CancellationToken cancellationToken = default) => Task.FromResult<ServerInfoDto?>(null);
    public Task<AuthenticationInfoDto?> GetAuthenticationInfoAsync(CancellationToken cancellationToken = default) => Task.FromResult<AuthenticationInfoDto?>(null);
    public Task<PasswordPolicyDto> GetPasswordPolicyAsync(CancellationToken cancellationToken = default) => Task.FromResult(PasswordPolicyDto.Defaults);
    public Task UpdatePasswordPolicyAsync(PasswordPolicyDto policy, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<WatchStatsDto?> GetWatchStatsAsync(string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default) => Task.FromResult<WatchStatsDto?>(null);
    public Task<PlaybackHistoryPageDto?> GetPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default) => Task.FromResult<PlaybackHistoryPageDto?>(null);
    public Task ReassignPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeletePlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ReassignAdminPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteAdminPlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<SharedProfileDto>> GetAdminSharedProfilesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SharedProfileDto>>([]);
    public Task<List<LiteMediaDto>?> GetMusicRadioAsync(string radioType, Guid[]? libraryIds = null, Guid[]? libraryGroupIds = null, Guid? seedTrackId = null, Guid? seedArtistId = null, string? genre = null, int limit = 50, Guid[]? excludeIds = null, CancellationToken cancellationToken = default) => Task.FromResult<List<LiteMediaDto>?>(null);
    public Task UpdateDefaultLanguageAsync(string language, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateDefaultThemeAsync(string theme, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateServerThemesAsync(IReadOnlyList<K7.Shared.Theming.CustomThemeDto> themes, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateDefaultCardStyleAsync(K7.Shared.Theming.MediaCardPreferencesDto cards, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateDefaultSkinsAsync(K7.Shared.Theming.ServerSkinsDto skins, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<ActiveStreamDto>?> GetActiveStreamsAsync(CancellationToken cancellationToken = default) => Task.FromResult<List<ActiveStreamDto>?>(null);
    public Task<ServerMetricsHistoryDto?> GetServerMetricsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var snapshots = Enumerable.Range(0, 12)
            .Select(i => new ServerMetricsSnapshotDto
            {
                Timestamp = now.AddSeconds(-55 + i * 5),
                CpuPercent = 8 + i * 1.5,
                MachineCpuPercent = 21 + i * 1.8,
                MachineMemoryUsedMb = 5200 + i * 12,
                MachineMemoryTotalMb = 8192,
                MemoryUsedMb = 420 + i * 4,
                MemoryTotalMb = 8192,
                NetworkMbps = i * 0.15,
                GcHeapMb = 180 + i,
                ThreadCount = 42 + i % 3,
                UptimeSeconds = 3600 + i * 5,
                OnlineUsersCount = 2 + i % 3,
                ConnectedDevicesCount = 3 + i % 4
            })
            .ToList();

        return Task.FromResult<ServerMetricsHistoryDto?>(new ServerMetricsHistoryDto { Snapshots = snapshots });
    }
    public Task<DiskUsageDto?> GetDiskUsageAsync(CancellationToken cancellationToken = default)
    {
        const long Gb = 1024L * 1024 * 1024;
        return Task.FromResult<DiskUsageDto?>(new DiskUsageDto
        {
            MeasuredAt = DateTime.UtcNow.AddHours(-2),
            Disks =
            [
                new DiskUsageDiskDto
                {
                    Device = "/dev/nvme0n1p2",
                    TotalBytes = 500 * Gb,
                    FreeBytes = 212 * Gb,
                    HoldsApplication = true,
                    K7Files =
                    [
                        new DiskUsageFilesDto { Kind = DiskUsageFileKind.Pictures, SizeBytes = 11 * Gb },
                        new DiskUsageFilesDto { Kind = DiskUsageFileKind.SeekbarThumbnails, SizeBytes = 9 * Gb },
                        new DiskUsageFilesDto { Kind = DiskUsageFileKind.ThemeSongs, SizeBytes = Gb }
                    ]
                },
                new DiskUsageDiskDto
                {
                    Device = "/dev/sdb1",
                    TotalBytes = 8000 * Gb,
                    FreeBytes = 1200 * Gb,
                    Libraries =
                    [
                        new DiskUsageLibraryDto { Id = Guid.NewGuid(), Title = "Series", MediaType = LibraryMediaType.Serie, FileCount = 4210, SizeBytes = 3200 * Gb },
                        new DiskUsageLibraryDto { Id = Guid.NewGuid(), Title = "Movies", MediaType = LibraryMediaType.Movie, FileCount = 1126, SizeBytes = 2600 * Gb },
                        new DiskUsageLibraryDto { Id = Guid.NewGuid(), Title = "Music", MediaType = LibraryMediaType.Music, FileCount = 9480, SizeBytes = 300 * Gb }
                    ]
                }
            ]
        });
    }
    public Task RefreshDiskUsageAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<PlaybackHistoryPageDto?> GetAdminPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, Guid? userId = null, string period = "all", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default) => Task.FromResult<PlaybackHistoryPageDto?>(null);
    public Task<WatchStatsDto?> GetAdminWatchStatsAsync(string? mediaType = null, string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default) => Task.FromResult<WatchStatsDto?>(null);
    public Task<K7.Shared.Dtos.Discovery.DiscoveryStatsDto?> GetDiscoveryStatsAsync(string period = "month", DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.Discovery.DiscoveryStatsDto?>(MockDiscoveryStats.Own());
    public Task<K7.Shared.Dtos.Discovery.DiscoveryStatsDto?> GetAdminDiscoveryStatsAsync(string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.Discovery.DiscoveryStatsDto?>(MockDiscoveryStats.Server());
}

public sealed class MockUserPreferencesService : IUserPreferencesService
{
    public Task<IReadOnlyList<Guid>> GetSelfLibraryExclusionsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
    public Task UpdateSelfLibraryExclusionsAsync(K7.Shared.Dtos.Requests.UpdateSelfLibraryExclusionsRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.Home.HomeLayoutDto> GetHomeLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.Home.HomeLayoutDto { Rows = [] });
    public Task UpdateHomeLayoutAsync(K7.Shared.Dtos.Home.HomeLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetHomeLayoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.CustomNav.CustomNavLayoutDto> GetCustomNavLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(K7.Shared.Dtos.CustomNav.CustomNavLayoutDto.Disabled());
    public Task UpdateCustomNavLayoutAsync(K7.Shared.Dtos.CustomNav.CustomNavLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetCustomNavLayoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.CustomNav.CardPageLayoutDto> GetCardPageLayoutAsync(K7.Shared.Enums.CardPage page, CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.CustomNav.CardPageLayoutDto());
    public Task UpdateCardPageLayoutAsync(K7.Shared.Enums.CardPage page, K7.Shared.Dtos.CustomNav.CardPageLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetCardPageLayoutAsync(K7.Shared.Enums.CardPage page, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> UploadCustomNavCoverAsync(
        Guid itemId,
        Stream? stream = null,
        string? fileName = null,
        Guid? sourcePictureId = null,
        Guid? replacePictureId = null,
        CancellationToken cancellationToken = default) => Task.FromResult(Guid.NewGuid());
    public Task<K7.Shared.Dtos.GeneralPreferencesDto> GetEffectiveGeneralPreferencesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.GeneralPreferencesDto());
    public Task UpdateUserGeneralPreferencesAsync(K7.Shared.Dtos.GeneralPreferencesDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserGeneralPreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<List<K7.Shared.Dtos.SettingOverrideDto>?> GetSettingOverridesAsync(CancellationToken cancellationToken = default) => Task.FromResult<List<K7.Shared.Dtos.SettingOverrideDto>?>([]);
    public Task<K7.Shared.Dtos.VideoPlayerSettingsDto> GetEffectiveVideoPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(DemoCredits.Settings);
    public Task<bool> PatchUserSettingsAsync(string section, K7.Shared.Dtos.SettingsPatchDto patch, Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task UpdateUserVideoPlayerSettingsAsync(K7.Shared.Dtos.VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserVideoPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<AudioPlayerSettingsDto> GetEffectiveAudioPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new AudioPlayerSettingsDto());
    public Task UpdateUserAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserAudioPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.TrackSelectionPreferencesDto> GetEffectiveTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.TrackSelectionPreferencesDto());
    public Task UpdateUserTrackSelectionPreferencesAsync(K7.Shared.Dtos.TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpsertLastVideoTrackSelectionAsync(Guid mediaId, K7.Shared.Dtos.LastVideoTrackSelectionDto selection, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new VideoPlaybackPolicySettingsDto());
    public Task UpdateUserVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new AudioPlaybackPolicySettingsDto());
    public Task UpdateUserAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetUserAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.SyncPlayPreferencesDto> GetSyncPlayPreferencesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.SyncPlayPreferencesDto());
    public Task UpdateSyncPlayPreferencesAsync(K7.Shared.Dtos.SyncPlayPreferencesDto preferences, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.SharedProfilePreferencesDto> GetSharedProfilePreferencesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.SharedProfilePreferencesDto());
    public Task UpdateSharedProfilePreferencesAsync(K7.Shared.Dtos.SharedProfilePreferencesDto preferences, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Theming.AppearancePreferencesDto> GetAppearancePreferencesAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Theming.AppearancePreferencesDto());
    public Task UpdateAppearancePreferencesAsync(K7.Shared.Theming.AppearancePreferencesDto preferences, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResetAppearancePreferencesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> UserSettingExistsAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class MockServerPreferencesService : IServerPreferencesService
{
    public Task<K7.Shared.Dtos.Home.HomeLayoutDto?> GetServerHomeLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.Home.HomeLayoutDto?>(null);
    public Task<K7.Shared.Dtos.Home.HomeLayoutDto> GetEffectiveServerHomeLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.Home.HomeLayoutDto { Rows = [] });
    public Task UpdateServerHomeLayoutAsync(K7.Shared.Dtos.Home.HomeLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerHomeLayoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.CustomNav.CustomNavLayoutDto?> GetServerCustomNavLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.CustomNav.CustomNavLayoutDto?>(null);
    public Task<K7.Shared.Dtos.CustomNav.CustomNavLayoutDto> GetEffectiveServerCustomNavLayoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(K7.Shared.Dtos.CustomNav.CustomNavLayoutDto.Disabled());
    public Task UpdateServerCustomNavLayoutAsync(K7.Shared.Dtos.CustomNav.CustomNavLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerCustomNavLayoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.CustomNav.CardPageLayoutDto?> GetServerCardPageLayoutAsync(K7.Shared.Enums.CardPage page, CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.CustomNav.CardPageLayoutDto?>(null);
    public Task UpdateServerCardPageLayoutAsync(K7.Shared.Enums.CardPage page, K7.Shared.Dtos.CustomNav.CardPageLayoutDto layout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerCardPageLayoutAsync(K7.Shared.Enums.CardPage page, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.ServerFeatureFlagsDto> GetServerFeatureFlagsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.ServerFeatureFlagsDto());
    public Task UpdateServerFeatureFlagsAsync(K7.Shared.Dtos.ServerFeatureFlagsDto flags, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.MusicIntelligenceStatusDto> GetMusicIntelligenceStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(new K7.Shared.Dtos.MusicIntelligenceStatusDto());
    public Task<K7.Shared.Dtos.VideoPlayerSettingsDto?> GetServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.VideoPlayerSettingsDto?>(null);
    public Task UpdateServerVideoPlayerSettingsAsync(K7.Shared.Dtos.VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<AudioPlayerSettingsDto?> GetServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult<AudioPlayerSettingsDto?>(null);
    public Task UpdateServerAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<K7.Shared.Dtos.TrackSelectionPreferencesDto?> GetServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.FromResult<K7.Shared.Dtos.TrackSelectionPreferencesDto?>(null);
    public Task UpdateServerTrackSelectionPreferencesAsync(K7.Shared.Dtos.TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<VideoPlaybackPolicySettingsDto?> GetServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult<VideoPlaybackPolicySettingsDto?>(null);
    public Task UpdateServerVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<AudioPlaybackPolicySettingsDto?> GetServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult<AudioPlaybackPolicySettingsDto?>(null);
    public Task UpdateServerAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockCollectionService : ICollectionService
{
    // The default wish collection keeps the title the server gives it: the catalog shows it in its own language.
    private static readonly LiteCollectionDto[] _collections =
    [
        new() { Id = Guid.Parse("7f1c0a52-3c51-4bb4-9d1e-0a51c0f1a001"), Title = WishesDto.DefaultTitle, Kind = CollectionKind.Wishes, IsDefault = true, ItemCount = 12 },
        new() { Id = Guid.Parse("7f1c0a52-3c51-4bb4-9d1e-0a51c0f1a002"), Title = "Weekend films", Kind = CollectionKind.Wishes, MediaType = MediaType.Movie, ItemCount = 4 },
        new() { Id = Guid.Parse("7f1c0a52-3c51-4bb4-9d1e-0a51c0f1a003"), Title = "Classics", ItemCount = 31 }
    ];

    public Task<PaginatedListDto<LiteCollectionDto>?> GetCollectionsAsync(int pageNumber = 1, int pageSize = 20, MediaType? mediaType = null, bool? isPublic = null, LibraryItemOrderingOption? orderBy = null, CollectionKind? kind = null, bool includeHidden = false, CancellationToken cancellationToken = default)
    {
        var items = _collections
            .Where(c => kind is null || c.Kind == kind)
            .Where(c => mediaType is null || c.MediaType is null || c.MediaType == mediaType)
            .ToList();
        return Task.FromResult<PaginatedListDto<LiteCollectionDto>?>(new PaginatedListDto<LiteCollectionDto> { Items = items, TotalCount = items.Count });
    }
    public Task<CollectionDto?> GetCollectionAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<CollectionDto?>(null);
    public Task<PaginatedListDto<CollectionItemDto>?> GetCollectionItemsAsync(Guid collectionId, int pageNumber = 1, int pageSize = 50, bool includeUnavailable = false, CancellationToken cancellationToken = default) => Task.FromResult<PaginatedListDto<CollectionItemDto>?>(new PaginatedListDto<CollectionItemDto>());
    public Task<Guid> CreateCollectionAsync(CreateCollectionRequest request, CancellationToken cancellationToken = default) => Task.FromResult(Guid.NewGuid());
    public Task UpdateCollectionAsync(Guid id, UpdateCollectionRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteCollectionAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> UploadCollectionCoverAsync(Guid collectionId, Stream stream, string fileName, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task<Guid> SetCollectionCoverFromPictureAsync(Guid collectionId, Guid sourcePictureId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
    public Task RemoveCollectionCoverAsync(Guid collectionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> AddCollectionItemAsync(Guid collectionId, Guid mediaId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.NewGuid());
    public Task RemoveCollectionItemAsync(Guid collectionId, Guid itemId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task EvaluateCollectionAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid> AddCollectionTitleAsync(Guid collectionId, MediaType mediaType, string externalId, CancellationToken cancellationToken = default) => Task.FromResult(Guid.NewGuid());
    public Task SetDefaultWishCollectionAsync(Guid collectionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SetCollectionHiddenAsync(Guid collectionId, bool hidden, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<WishesDto?> GetWishesAsync(CancellationToken cancellationToken = default) => Task.FromResult<WishesDto?>(new WishesDto { CollectionId = _collections[0].Id, Title = _collections[0].Title });
    public Task AddWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<MediaWishListDto>?> GetMediaWishListsAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MediaWishListDto>?>([.. _collections.Where(c => c.Kind == CollectionKind.Wishes).Select(c => new MediaWishListDto { Id = c.Id, Title = c.Title, IsDefault = c.IsDefault, ItemId = c.IsDefault ? c.Id : null })]);
    public Task AddMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockSearchService : ISearchService
{
    public Task<GlobalSearchResultDto?> GlobalSearchAsync(string q, int pageSize = 10, CancellationToken cancellationToken = default) => Task.FromResult<GlobalSearchResultDto?>(new GlobalSearchResultDto());
}

public sealed class MockConnectivityService : IConnectivityService
{
    public bool IsOnline => true;
    public bool IsWifi => true;
    public bool IsCellular => false;
#pragma warning disable CS0067
    public event Action<bool>? ConnectivityChanged;
#pragma warning restore CS0067
}

public sealed class MockSharedProfileService : ISharedProfileService
{
    public Task<IReadOnlyList<SharedProfileDto>> GetSharedProfilesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SharedProfileDto>>([]);

    public Task<IReadOnlyList<DeviceLinkSharedProfileDto>> GetDeviceLinkSharedProfilesAsync(Guid? userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DeviceLinkSharedProfileDto>>([]);

    public Task<IReadOnlyList<SharedProfileMemberCandidateDto>> GetMemberCandidatesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SharedProfileMemberCandidateDto>>([]);

    public Task<Guid> CreateAsync(CreateSharedProfileRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(Guid.NewGuid());

    public Task UpdateAsync(Guid id, UpdateSharedProfileRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SetPinAsync(Guid id, string? pin, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task LeaveAsync(Guid id, Guid? newHostUserId = null, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<bool> VerifyGroupPinAsync(SharedProfileDto group, string pin, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public Task<bool?> ProfileExistsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<bool?>(true);

    public Task<VideoPlaybackPolicySettingsDto> GetVideoPlaybackPolicyAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(new VideoPlaybackPolicySettingsDto());

    public Task UpdateVideoPlaybackPolicyAsync(Guid id, VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<AudioPlaybackPolicySettingsDto> GetAudioPlaybackPolicyAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(new AudioPlaybackPolicySettingsDto());

    public Task UpdateAudioPlaybackPolicyAsync(Guid id, AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task AssignContentRestrictionAsync(Guid id, Guid? contentRestrictionProfileId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UpdateAgeRestrictionAsync(Guid id, UpdateAgeRestrictionRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<Guid>> GetPlaylistIdsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    public Task SharePlaylistAsync(Guid id, Guid playlistId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UnsharePlaylistAsync(Guid id, Guid playlistId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<HomeLayoutDto?> GetHomeLayoutAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<HomeLayoutDto?>(null);

    public Task UpdateHomeLayoutAsync(Guid id, HomeLayoutDto layout, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task DeleteHomeLayoutAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UploadAvatarAsync(Guid id, Stream stream, string fileName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RemoveAvatarAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class MockSharedProfileSessionService : ISharedProfileSessionService
{
    public Guid? ActiveGroupId => null;
    public SharedProfileDto? ActiveGroup => null;
#pragma warning disable CS0067
    public event Action? ActiveGroupChanged;
#pragma warning restore CS0067
    public void SetActiveGroup(SharedProfileDto? group) { }
    public void ClearActiveGroup() { }
    public Task RestoreLastActiveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockSharedProfileLocalCache : ISharedProfileLocalCache
{
    public IReadOnlyList<SharedProfileDto> GetCached() => [];
    public SharedProfileDto? FindById(Guid id) => null;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void UpdateCache(IReadOnlyList<SharedProfileDto> groups) { }
    public void Remove(Guid id) { }
}

public sealed class MockSharedProfileDevicePinService : ISharedProfileDevicePinService
{
    public IReadOnlySet<Guid> GetPinnedGroupIds() => new HashSet<Guid>();

    public bool IsPinned(Guid groupId) => false;

    public void SetPinned(Guid groupId, bool pinned) { }
}

public sealed class MockPlaybackJournal : IPlaybackJournal
{
    public Task RecordProgressAsync(Guid mediaId, Guid indexedFileId, double position, double duration, string identityUserId, Guid? sharedProfileId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RecordCompletedAsync(Guid mediaId, Guid indexedFileId, double duration, string identityUserId, Guid? sharedProfileId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RecordSkippedAsync(Guid mediaId, Guid indexedFileId, double position, double duration, string identityUserId, Guid? sharedProfileId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RecordRatingAsync(Guid mediaId, int value, string identityUserId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<PendingPlaybackEvent>> GetPendingEventsAsync(string identityUserId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PendingPlaybackEvent>>([]);
    public Task MarkSyncedAsync(IEnumerable<Guid> eventIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockPlaybackSyncService : IPlaybackSyncService
{
    public Task SyncPendingEventsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockCastService : ICastService
{
    public bool IsAvailable => true;
    public bool IsLocalNetworkDenied => false;
    public bool ListsDevices => true;
    public bool IsCasting => false;
    public IReadOnlyList<CastDeviceInfo> DiscoveredDevices { get; } = [new("living-room", "Living room")];
#pragma warning disable CS0067
    public event Action? StateChanged;
    public event Action<IReadOnlyList<CastDeviceInfo>>? DevicesDiscovered;
    public event Action<CastMediaStatus>? MediaStatusUpdated;
#pragma warning restore CS0067
    public Task StartDiscoveryAsync() => Task.CompletedTask;
    public Task StopDiscoveryAsync() => Task.CompletedTask;
    public Task<bool> CastAsync(CastMediaRequest request) => Task.FromResult(true);
    public Task StopCastingAsync() => Task.CompletedTask;
    public Task SendTransportCommandAsync(CastTransportCommand command) => Task.CompletedTask;
    public Task<bool> SetActiveTextTrackAsync(int? trackId) => Task.FromResult(true);
    public Task SeekAsync(double positionSeconds) => Task.CompletedTask;
    public Task SetVolumeAsync(double volume) => Task.CompletedTask;
}

public sealed class MockCastOrchestrationService : ICastOrchestrationService
{
    public Task<bool> CastCurrentVideoAsync(CastDeviceInfo device, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<bool> CastCurrentAudioAsync(CastDeviceInfo device, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<bool> CastMediaAsync(CastDeviceInfo device, CastMediaItem item, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task StopCastingAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class MockRemoteControlService : IRemoteControlService
{
    public bool IsControlling => false;
    public bool IsAudio => false;
    public bool IsCastSession => false;
    public Guid? TargetDeviceId => Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    public string? TargetDeviceName => "Living room";
    public RemotePlaybackState PlaybackState => RemotePlaybackState.Playing;
    public double Position => 754;
    public double Duration => 169 * 60;
    public double Volume => 1;
    public double PlaybackRate => 1;
    public AspectRatioMode AspectRatio => AspectRatioMode.Fit;
    public int? SelectedAudioTrackIndex => null;
    public int? SelectedSubtitleTrackIndex => null;
    public IReadOnlyList<RemoteTrackInfoDto> AudioTracks => [];
    public IReadOnlyList<RemoteTrackInfoDto> SubtitleTracks => [];
    public IReadOnlyList<ChapterMarkerDto> Chapters => [];
    public string? Title => "Interstellar";
    public string? Artist => "Hans Zimmer";
    public string? AlbumTitle => "Interstellar";
    public string? CoverUrl => "https://picsum.photos/seed/interstellar/400/400";
    public string? ThumbnailsUrl => null;
    public Guid? MediaId => null;
    public Guid? IndexedFileId => null;
#pragma warning disable CS0067
    public event Action? SessionChanged;
    public event Action? StateChanged;
    public event Func<int, Task<bool>>? CastAudioTrackRequested;
    public event Func<int?, Task<bool>>? CastSubtitleTrackRequested;
#pragma warning restore CS0067
    public void StartSession(Guid targetDeviceId, string targetDeviceName, RemotePlaybackRequestDto request) { }
    public void StartCastSession(string deviceName, bool isAudio, string? title, string? artist, string? albumTitle, string? coverUrl, double duration, double startPosition, CastSessionTracks? tracks = null, CastSessionMedia? media = null) { }
    public void EndSession() { }
    public Task SendPlayAsync() => Task.CompletedTask;
    public Task SendPauseAsync() => Task.CompletedTask;
    public Task SendStopAsync() => Task.CompletedTask;
    public Task ReleaseControlAsync() => Task.CompletedTask;
    public Task SendSeekAsync(double position) => Task.CompletedTask;
    public Task SendVolumeAsync(double volume) => Task.CompletedTask;
    public Task SendAudioTrackAsync(int trackIndex) => Task.CompletedTask;
    public Task SendSubtitleTrackAsync(int trackIndex) => Task.CompletedTask;
    public Task SendPlaybackRateAsync(double rate) => Task.CompletedTask;
    public Task SendAspectRatioAsync(AspectRatioMode mode) => Task.CompletedTask;
}

public sealed class MockSyncPlayService : ISyncPlayService
{
    public bool IsInGroup { get; set; } = false;
    public bool IsEnabled { get; set; } = true;
    public bool ShowChat { get; set; } = true;
    public bool ShowReactions { get; set; } = true;

    public SyncPlayGroupDto? CurrentGroup { get; set; } = null;
    public IReadOnlyList<SyncPlayChatMessageDto> ChatMessages { get; set; } = new List<SyncPlayChatMessageDto>();
    public IReadOnlyList<SyncPlayOnlineUserDto> OnlineUsers { get; set; } = new List<SyncPlayOnlineUserDto>();

    public event Action? GroupUpdated;
    public event Action<SyncPlayCommandDto>? CommandReceived;
    public event Action<long, double>? PlayAtReceived;
    public event Action<double>? SeekCorrectionReceived;
    public event Action<SyncPlayChatMessageDto>? ChatMessageReceived;
    public event Action<SyncPlayReactionDto>? ReactionReceived;
    public event Action<string>? ErrorReceived;
    public event Action<SyncPlayInvitationDto>? InvitationReceived;
    public event Action? OnlineUsersUpdated;
    public event Action<SyncPlayInviteLinkDto>? InviteLinkReceived;
    public event Action? RejoinRequested;

    public Task CreateGroupAsync(Guid? mediaReferenceId = null, string? mediaTitle = null, double mediaDuration = 0, string? mediaCoverUrl = null, double initialPosition = 0, bool isPlaying = false)
    {
        IsInGroup = true;
        GroupUpdated?.Invoke();
        return Task.CompletedTask;
    }

    public Task JoinGroupAsync(Guid groupId, string? guestToken = null, string? guestDisplayName = null)
    {
        IsInGroup = true;
        GroupUpdated?.Invoke();
        return Task.CompletedTask;
    }

    public Task JoinViaInviteTokenAsync(string token, string? guestDisplayName = null)
    {
        IsInGroup = true;
        GroupUpdated?.Invoke();
        return Task.CompletedTask;
    }

    public Task LeaveGroupAsync()
    {
        IsInGroup = false;
        CurrentGroup = null;
        GroupUpdated?.Invoke();
        return Task.CompletedTask;
    }

    public Task AddToQueueAsync(Guid mediaReferenceId, string title, double duration, string? coverUrl) => Task.CompletedTask;
    public Task BulkAddToQueueAsync(IReadOnlyList<SyncPlayQueueItemDto> items) => Task.CompletedTask;
    public Task RemoveFromQueueAsync(Guid queueItemId) => Task.CompletedTask;
    public Task SetCurrentMediaAsync(Guid mediaReferenceId, string title, double duration, string? coverUrl) => Task.CompletedTask;

    public Task IssueCommandAsync(SyncPlayCommandType commandType, double? value = null) => Task.CompletedTask;
    public Task ReportPositionAsync(double position) => Task.CompletedTask;
    public Task ReportReadyAsync() => Task.CompletedTask;

    public Task SendChatAsync(string text) => Task.CompletedTask;
    public Task SendReactionAsync(string emoji) => Task.CompletedTask;

    public Task GenerateGuestTokenAsync() => Task.CompletedTask;
    public Task GetInviteLinkAsync() => Task.CompletedTask;
    public Task InviteUserAsync(string targetUserId) => Task.CompletedTask;
    public Task KickAsync(Guid targetDeviceId) => Task.CompletedTask;
    public Task RefreshOnlineUsersAsync() => Task.CompletedTask;

    public void RequestRejoin()
    {
        RejoinRequested?.Invoke();
    }

    public bool IsOwnMessage(Guid messageId)
    {
        return false;
    }

    public void TriggerGroupUpdated() => GroupUpdated?.Invoke();
    public void TriggerCommandReceived(SyncPlayCommandDto cmd) => CommandReceived?.Invoke(cmd);
    public void TriggerPlayAtReceived(long timestamp, double pos) => PlayAtReceived?.Invoke(timestamp, pos);
    public void TriggerSeekCorrectionReceived(double pos) => SeekCorrectionReceived?.Invoke(pos);
    public void TriggerChatMessageReceived(SyncPlayChatMessageDto msg) => ChatMessageReceived?.Invoke(msg);
    public void TriggerReactionReceived(SyncPlayReactionDto reaction) => ReactionReceived?.Invoke(reaction);
    public void TriggerErrorReceived(string err) => ErrorReceived?.Invoke(err);
    public void TriggerInvitationReceived(SyncPlayInvitationDto invite) => InvitationReceived?.Invoke(invite);
    public void TriggerOnlineUsersUpdated() => OnlineUsersUpdated?.Invoke();
    public void TriggerInviteLinkReceived(SyncPlayInviteLinkDto link) => InviteLinkReceived?.Invoke(link);
}

public sealed class MockSleepTimerService : ISleepTimerService
{
    public bool IsActive => false;

    public SleepTimerMode Mode => SleepTimerMode.Off;

    public TimeSpan Remaining => TimeSpan.Zero;

    public event Action? TimerChanged;
    public event Action? TimerExpired;

    public void Cancel()
    {
        return;
    }

    public void Start(SleepTimerMode mode, TimeSpan? duration = null)
    {
        TimerChanged?.Invoke();
        TimerExpired?.Invoke();
    }
}

public sealed class MockDownloadManager : IDownloadManager
{
#pragma warning disable CS0067
    public event Action<DownloadProgressInfo>? ProgressChanged;
    public event Action<DownloadCompletedInfo>? DownloadCompleted;
    public event Action<DownloadFailedInfo>? DownloadFailed;
#pragma warning restore CS0067

    public IReadOnlyList<DownloadQueueItem> Queue => [];

    public Task EnqueueAsync(DownloadRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task CancelAsync(Guid downloadId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task CancelAllAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void SetMusicCacheDownloadsPaused(bool paused) { }
}

public sealed class MockMusicIntelligenceClientService : IMusicIntelligenceClientService
{
    public Task<List<MusicIntelligenceTrackMatchDto>> GetSimilarTracksAsync(Guid trackId, int count = 20, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<MusicIntelligenceTrackMatchDto>());

    public Task<List<Guid>> GetSonicPathAsync(Guid fromId, Guid toId, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<Guid>());

    public Task<List<MusicIntelligenceTrackMatchDto>> GetSuggestionsAsync(IEnumerable<Guid> recentTrackIds, int count = 20, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<MusicIntelligenceTrackMatchDto>());

    public Task<List<Guid>> CreateSmartPlaylistAsync(string prompt, int count = 30, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<Guid>());

    public Task<List<Guid>> SearchTracksBySonicTextAsync(string query, int count = 50, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<Guid>());

    public Task<List<Guid>> SearchTracksByLyricsAsync(string query, int count = 50, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<Guid>());
}

public sealed class MockMusicSessionApi : IMusicSessionApi
{
    public Task<IReadOnlyList<MusicSessionSummaryDto>> GetMusicSessionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MusicSessionSummaryDto>>([]);

    public Task<MusicSessionSnapshotDto?> GetMusicSessionAsync(Guid deviceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<MusicSessionSnapshotDto?>(null);

    public Task UpsertMusicSessionAsync(UpsertMusicSessionRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task DeleteMusicSessionAsync(Guid deviceId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
