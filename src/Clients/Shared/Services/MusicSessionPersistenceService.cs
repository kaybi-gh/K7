using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Dtos.Requests;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services;

public sealed class MusicSessionPersistenceService : IMusicSessionPersistence, IDisposable
{
    private static readonly TimeSpan PositionInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StructureDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan PositionDelay = TimeSpan.FromSeconds(2);

    private readonly IAudioPlayerService _audio;
    private readonly IMusicRadioPlaybackService _radio;
    private readonly IMusicSessionStore _store;
    private readonly IMusicSessionApi _api;
    private readonly IDeviceStorageService _deviceStorage;
    private readonly IUserPreferencesService _preferences;
    private readonly IMediaService _media;
    private readonly IPlaylistService _playlists;
    private readonly IK7ServerService _server;
    private readonly ISyncPlayService _syncPlay;
    private readonly ISharedProfileSessionService _sharedProfiles;
    private readonly IConnectivityService _connectivity;
    private readonly IUserRatingSync _ratings;
    private readonly AudioPlayerSettingsApplier _settingsApplier;
    private readonly ILogger<MusicSessionPersistenceService> _logger;

    // One server write at a time: an upload still running must not land after the delete of a stop.
    private readonly SemaphoreSlim _serverWrites = new(1, 1);

    private string? _scopeKey;
    private string? _boundUser;
    private int _bindVersion;
    private bool _ready;
    private bool _remember = true;
    private string? _fingerprint;
    private DateTimeOffset _lastPositionWrite = DateTimeOffset.MinValue;
    private int _localRevision;
    private CancellationTokenSource? _saveCts;

    public MusicSessionPersistenceService(
        IAudioPlayerService audio,
        IMusicRadioPlaybackService radio,
        IMusicSessionStore store,
        IMusicSessionApi api,
        IDeviceStorageService deviceStorage,
        IUserPreferencesService preferences,
        IMediaService media,
        IPlaylistService playlists,
        IK7ServerService server,
        ISyncPlayService syncPlay,
        ISharedProfileSessionService sharedProfiles,
        IConnectivityService connectivity,
        IUserRatingSync ratings,
        AudioPlayerSettingsApplier settingsApplier,
        ILogger<MusicSessionPersistenceService> logger)
    {
        _audio = audio;
        _radio = radio;
        _store = store;
        _api = api;
        _deviceStorage = deviceStorage;
        _preferences = preferences;
        _media = media;
        _playlists = playlists;
        _server = server;
        _syncPlay = syncPlay;
        _sharedProfiles = sharedProfiles;
        _connectivity = connectivity;
        _ratings = ratings;
        _settingsApplier = settingsApplier;
        _logger = logger;
        _sharedProfiles.ActiveGroupChanged += OnActiveGroupChanged;
        _audio.QueueChanged += OnQueueChanged;
        _audio.PlaybackStateChanged += OnPlaybackStateChanged;
        _audio.CurrentTimeChanged += OnTimeChanged;
        _audio.RepeatModeChanged += OnStructureChanged;
        _audio.ShuffleChanged += OnStructureChanged;
    }

    public async Task BindAndRestoreAsync(string identityUserId, CancellationToken cancellationToken = default)
    {
        var version = ++_bindVersion;
        var scopeKey = ScopeKey(identityUserId, _sharedProfiles.ActiveGroupId);
        var userChanged = _boundUser is not null
            && !string.Equals(_boundUser, identityUserId, StringComparison.Ordinal);
        var profileChanged = _boundUser is not null
            && !string.Equals(_scopeKey, scopeKey, StringComparison.Ordinal);
        var switching = userChanged || profileChanged;

        if (switching)
        {
            await ResetForUserSwitchAsync();
            if (version != _bindVersion)
                return;

            // Notes are per account. Drop the previous overlay before the new queue is shown.
            if (userChanged)
                _ratings.Clear();
        }

        _scopeKey = scopeKey;
        var settings = await ReadSettingsAsync(cancellationToken);
        if (version != _bindVersion)
            return;

        // The device plays with the last settings it got until the ones of this account arrive:
        // a change made on another device, or a new default of the server.
        if (settings is not null)
            _settingsApplier.Apply(settings);

        _remember = settings?.RememberMusicSession != false;

        if (!switching && _boundUser == identityUserId && _ready)
            return;

        _boundUser = identityUserId;
        // A queue already on screen belongs to this scope only. After a user or profile
        // change it is the previous listener's session and must not be saved under the new key.
        if (!_remember || _syncPlay.IsInGroup || (!switching && _audio.Queue.Count > 0))
        {
            _ready = true;
            return;
        }

        var local = _store.Read(scopeKey);
        var startup = await ResolveStartupSnapshotAsync(local, cancellationToken);
        if (version != _bindVersion)
            return;

        if (startup.Snapshot is { Items.Count: > 0 })
            Adopt(startup.Snapshot, replace: false);

        if (version != _bindVersion)
            return;

        _ready = true;
        if (startup.Upload)
            await FlushAsync();
    }

    /// <summary>
    /// Sign-out. The next account must not inherit this queue just because the player is still full.
    /// </summary>
    public async Task ReleaseAsync()
    {
        ++_bindVersion;
        _ready = false;
        _boundUser = null;
        _scopeKey = null;
        _saveCts?.Cancel();
        _fingerprint = null;
        _droppedFinishedQueue = false;
        _ratings.Clear();
        _radio.StopRefill();
        _audio.Stop();
        _audio.ClearQueue();
        await _audio.HideAsync();
    }

    /// <summary>
    /// Another identity or shared profile takes the device. The previous queue must neither stay
    /// on screen nor be saved under the new scope. A non-empty queue used to skip restore, so a
    /// switch kept the other listener's session and the notes stored on its tracks. Local and
    /// server copies were already written under the previous scope on each change.
    /// </summary>
    private async Task ResetForUserSwitchAsync()
    {
        _ready = false;
        _saveCts?.Cancel();
        _fingerprint = null;
        _droppedFinishedQueue = false;
        _radio.StopRefill();
        _audio.Stop();
        _audio.ClearQueue();
        await _audio.HideAsync();
    }

    public void Adopt(MusicSessionSnapshotDto snapshot, bool replace)
    {
        var version = _bindVersion;
        var scope = _scopeKey;
        // Online restore asks the server for this account's notes. Until that returns,
        // keep the other account's stars off the queue.
        var shown = _connectivity.IsOnline ? WithoutRatings(snapshot) : snapshot;
        if (shown.Radio is not null)
            _radio.AttachWithoutPlaying(MusicSessionMapper.ToRadioRequest(shown.Radio));

        _audio.RestorePaused(shown, replace);
        if (Capture() is { } captured)
            _fingerprint = Fingerprint(captured);
        _ = RefillAsync(snapshot, version, scope);
        if (_connectivity.IsOnline)
            _ = RefreshRatingsAsync(version, scope, CancellationToken.None);
    }

    public async Task ApplyRememberSettingAsync(bool remember, CancellationToken cancellationToken = default)
    {
        _remember = remember;
        if (remember)
            return;

        await DeleteCurrentAsync(cancellationToken);
    }

    public void DiscardLocal()
    {
        if (_scopeKey is null)
            return;

        _store.Delete(_scopeKey);
        _fingerprint = null;
    }

    public void Flush() => _ = FlushAsync();

    public async Task FlushAsync()
    {
        try
        {
            if (!_ready || !_remember || _scopeKey is null || _syncPlay.IsInGroup)
                return;

            var version = _bindVersion;
            var scope = _scopeKey;
            var snapshot = Capture();
            if (snapshot is null || version != _bindVersion || scope != _scopeKey)
                return;

            _store.Write(scope, snapshot);
            MarkUnsynced(scope);
            await PushServerAsync(snapshot, positionOnly: false, scope, version, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Music session flush failed");
        }
    }

    public void Dispose()
    {
        _sharedProfiles.ActiveGroupChanged -= OnActiveGroupChanged;
        _audio.QueueChanged -= OnQueueChanged;
        _audio.PlaybackStateChanged -= OnPlaybackStateChanged;
        _audio.CurrentTimeChanged -= OnTimeChanged;
        _audio.RepeatModeChanged -= OnStructureChanged;
        _audio.ShuffleChanged -= OnStructureChanged;
        _saveCts?.Cancel();
        _saveCts?.Dispose();
    }

    private bool _droppedFinishedQueue;

    private void OnPlaybackStateChanged(PlaybackState state)
    {
        if (_audio.IsQueueExhausted)
        {
            if (_droppedFinishedQueue || !ReadyToPersist())
                return;

            _droppedFinishedQueue = true;
            _ = DeleteCurrentAsync(CancellationToken.None);
            return;
        }

        if (!_droppedFinishedQueue || state is not (PlaybackState.Playing or PlaybackState.Buffering))
            return;

        _droppedFinishedQueue = false;
        ScheduleStructure();
    }

    private void OnQueueChanged() => ScheduleStructure();

    private void OnStructureChanged(RepeatMode _) => ScheduleStructure();

    private void OnStructureChanged(bool _) => ScheduleStructure();

    private void OnTimeChanged(double _)
    {
        if (!CanPersist())
            return;

        var now = DateTimeOffset.UtcNow;
        if (now - _lastPositionWrite < PositionInterval)
            return;

        _lastPositionWrite = now;
        ScheduleSave(positionOnly: true);
    }

    private void ScheduleStructure()
    {
        if (!CanPersist())
            return;

        if (_audio.Queue.Count == 0)
        {
            _ = DeleteCurrentAsync(CancellationToken.None);
            return;
        }

        ScheduleSave(positionOnly: false);
    }

    private bool CanPersist() =>
        ReadyToPersist() && !_audio.IsQueueExhausted;

    private bool ReadyToPersist() =>
        _ready && _remember && _scopeKey is not null && !_syncPlay.IsInGroup;

    private void ScheduleSave(bool positionOnly)
    {
        var version = _bindVersion;
        var scope = _scopeKey;
        WriteLocal(scope, version);
        _saveCts?.Cancel();
        _saveCts?.Dispose();
        _saveCts = new CancellationTokenSource();
        var token = _saveCts.Token;
        _ = SaveAfterDelayAsync(positionOnly, scope, version, token);
    }

    private void WriteLocal(string? scope, int version)
    {
        if (scope is null || version != _bindVersion || scope != _scopeKey)
            return;

        var snapshot = Capture();
        if (snapshot is null || version != _bindVersion || scope != _scopeKey)
            return;

        _store.Write(scope, snapshot);
        MarkUnsynced(scope);
    }

    private async Task SaveAfterDelayAsync(bool positionOnly, string? scope, int version, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(positionOnly ? PositionDelay : StructureDelay, cancellationToken);
            if (version != _bindVersion || scope is null || scope != _scopeKey || _audio.IsQueueExhausted)
                return;

            var snapshot = Capture();
            if (snapshot is null || version != _bindVersion || scope != _scopeKey)
                return;

            _store.Write(scope, snapshot);
            MarkUnsynced(scope);
            var fingerprint = Fingerprint(snapshot);
            var sameShape = fingerprint == _fingerprint;
            _fingerprint = fingerprint;
            await PushServerAsync(snapshot, positionOnly && sameShape, scope, version, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Music session save failed");
        }
    }

    private async Task PushServerAsync(
        MusicSessionSnapshotDto snapshot,
        bool positionOnly,
        string scope,
        int version,
        CancellationToken cancellationToken)
    {
        if (version != _bindVersion || scope != _scopeKey || !_connectivity.IsOnline || !TryGetDeviceId(out var deviceId))
            return;

        var revision = _localRevision;
        try
        {
            await _serverWrites.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (version != _bindVersion || scope != _scopeKey || _audio.Queue.Count == 0)
                    return;

                // Not cancelled once sent: the server may apply it anyway, and the next write
                // must know that it is over.
                await _api.UpsertMusicSessionAsync(new UpsertMusicSessionRequest
                {
                    DeviceId = deviceId,
                    PositionOnly = positionOnly,
                    Snapshot = snapshot
                }, CancellationToken.None).ConfigureAwait(false);

                // The queue was emptied meanwhile: the delete that waits behind this upload
                // still has to run.
                if (version != _bindVersion || scope != _scopeKey || _audio.Queue.Count == 0)
                    return;

                if (!_audio.IsQueueExhausted)
                {
                    // A position alone does not replace the session that was stopped.
                    if (!positionOnly)
                        _store.SetDeletePending(scope, false);

                    if (revision == _localRevision)
                        _store.SetSynced(scope, true);
                }
            }
            finally
            {
                _serverWrites.Release();
            }

            if (_audio.IsQueueExhausted)
            {
                await DeleteCurrentAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogDebug(ex, "Music session upload failed for device {DeviceId}", deviceId);
        }
    }

    private async Task DeleteCurrentAsync(CancellationToken cancellationToken)
    {
        var version = _bindVersion;
        var scope = _scopeKey;
        _saveCts?.Cancel();
        _fingerprint = null;
        if (scope is null)
            return;

        _store.Delete(scope);
        _store.SetDeletePending(scope, true);
        await DeleteOnServerAsync(scope, version, cancellationToken);
    }

    /// <summary>
    /// The delete stays pending until the server confirms it, so a stop made offline or just
    /// before the app closes is finished on the next start instead of restoring the session.
    /// </summary>
    private async Task DeleteOnServerAsync(string scope, int version, CancellationToken cancellationToken)
    {
        if (!_connectivity.IsOnline || !TryGetDeviceId(out var deviceId))
            return;

        try
        {
            await _serverWrites.WaitAsync(cancellationToken);
            try
            {
                if (version != _bindVersion || scope != _scopeKey)
                    return;

                // Something else plays since the stop: its upload replaces the old session.
                if (_remember && _audio.Queue.Count > 0 && !_audio.IsQueueExhausted)
                    return;

                await _api.DeleteMusicSessionAsync(deviceId, cancellationToken);
                _store.SetDeletePending(scope, false);
            }
            finally
            {
                _serverWrites.Release();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogDebug(ex, "Music session delete failed for device {DeviceId}", deviceId);
        }
    }

    private MusicSessionSnapshotDto? Capture()
    {
        // Queue is mutated on the player thread while flush runs elsewhere.
        // CopyTo on the live list throws when the count changes mid-copy.
        if (!TryCopyQueue(out var queue))
            return null;

        var index = _audio.CurrentIndex;
        if (index < 0 || index >= queue.Count)
            return null;

        var radio = _audio.ActiveRadioTitle is not null ? _radio.ActiveRequest : null;
        var kind = radio is not null ? MusicSessionSourceKind.Radio : _audio.SessionSource;
        var hasSource = kind != MusicSessionSourceKind.AdHoc;
        var slice = MusicSessionWindow.Slice(queue, index, hasSource);
        var current = queue[index];

        return new MusicSessionSnapshotDto
        {
            SourceKind = kind,
            SourceId = kind == MusicSessionSourceKind.Radio ? null : _audio.SessionSourceId,
            Radio = radio is null ? null : MusicSessionMapper.ToRadioDto(radio),
            CurrentMediaId = current.MediaId,
            CurrentIndexedFileId = current.IndexedFileId,
            CurrentIndex = slice.CurrentIndex,
            PositionSeconds = _audio.CurrentTime,
            RepeatMode = (int)_audio.Repeat,
            Shuffle = _audio.Shuffle,
            ShuffleSeed = _audio.ShuffleSeed,
            Items = slice.Items.Select(MusicSessionMapper.ToSnapshotTrack).ToList(),
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    private bool TryCopyQueue(out List<AudioQueueItem> queue)
    {
        queue = [];
        var live = _audio.Queue;
        try
        {
            var count = live.Count;
            if (count == 0)
                return false;

            var copy = new List<AudioQueueItem>(count);
            for (var i = 0; i < count; i++)
            {
                if ((uint)i >= (uint)live.Count)
                    break;

                copy.Add(live[i]);
            }

            if (copy.Count == 0)
                return false;

            queue = copy;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task RefillAsync(MusicSessionSnapshotDto snapshot, int version, string? scope)
    {
        if (snapshot.CurrentMediaId is null)
            return;

        try
        {
            var tracks = snapshot.SourceKind switch
            {
                MusicSessionSourceKind.Playlist when snapshot.SourceId is Guid playlistId =>
                    await LoadPlaylistAsync(playlistId),
                MusicSessionSourceKind.Album when snapshot.SourceId is Guid albumId =>
                    await LoadAlbumAsync(albumId),
                MusicSessionSourceKind.Artist when snapshot.SourceId is Guid artistId =>
                    await LoadArtistAsync(artistId),
                _ => null
            };

            if (version != _bindVersion || scope != _scopeKey)
                return;

            // Stopped, or something else was started, while the source was loading.
            if (_audio.CurrentTrack is not { } current
                || _audio.SessionSource != snapshot.SourceKind
                || _audio.SessionSourceId != snapshot.SourceId)
                return;

            if (tracks is not { Count: > 0 } || tracks.All(t => t.MediaId != current.MediaId))
                return;

            _audio.ReplaceQueueFromSource(tracks, current.MediaId, snapshot.Shuffle, snapshot.ShuffleSeed);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogDebug(ex, "Music session refill failed for {Source}", snapshot.SourceKind);
        }
    }

    private async Task<List<AudioQueueItem>?> LoadAlbumAsync(Guid albumId)
    {
        var media = await _media.GetMediaAsync(albumId);
        if (media is not MusicAlbumDto album || album.Tracks is not { Count: > 0 } tracks)
            return null;

        return tracks
            .Select(t => MusicTrackQueueMapper.ToQueueItem(t, _server))
            .Where(t => t is not null)
            .Select(t => t!)
            .ToList();
    }

    private async Task<List<AudioQueueItem>?> LoadArtistAsync(Guid artistId)
    {
        var items = new List<AudioQueueItem>();
        for (var page = 1; page <= 5 && items.Count < 1000; page++)
        {
            var result = await _media.GetLiteMediasAsync(new GetMediasWithPaginationQuery
            {
                MediaTypes = [MediaType.MusicTrack],
                ArtistIds = [artistId],
                OrderBy = [MediaOrderingOption.TitleAsc],
                PageNumber = page,
                PageSize = 200
            });

            var batch = (result?.Items ?? [])
                .OfType<LiteMusicTrackDto>()
                .Select(t => MusicTrackQueueMapper.ToQueueItem(t, _server))
                .Where(t => t is not null)
                .Select(t => t!)
                .ToList();

            if (batch.Count == 0)
                break;

            items.AddRange(batch);
            if (result?.HasNextPage != true)
                break;
        }

        return items;
    }

    private async Task<List<AudioQueueItem>?> LoadPlaylistAsync(Guid playlistId)
    {
        var items = new List<AudioQueueItem>();
        var page = 1;

        while (true)
        {
            var result = await _playlists.GetPlaylistItemsAsync(playlistId, page, 100);
            var batch = result?.Items ?? [];
            if (batch.Count == 0)
                break;

            foreach (var item in batch)
            {
                if (ToPlaylistQueueItem(item) is { } track)
                    items.Add(track);
            }

            if (result?.HasNextPage != true)
                break;

            page++;
        }

        return items;
    }

    private AudioQueueItem? ToPlaylistQueueItem(PlaylistItemDto item)
    {
        if (item.IndexedFileId is not Guid fileId)
            return null;

        var cover = item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster);

        return new AudioQueueItem
        {
            IndexedFileId = fileId,
            MediaId = item.MediaId,
            Title = item.MediaTitle ?? string.Empty,
            Artist = item.ArtistName,
            ArtistId = item.ArtistId,
            AlbumTitle = item.AlbumTitle,
            Genre = item.Genre,
            Duration = item.Duration,
            UserRating = item.UserRating,
            CoverUrl = _server.GetAbsoluteUri(cover?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri
        };
    }

    private async Task<(MusicSessionSnapshotDto? Snapshot, bool Upload)> ResolveStartupSnapshotAsync(
        MusicSessionSnapshotDto? local,
        CancellationToken cancellationToken)
    {
        if (!_connectivity.IsOnline || !TryGetDeviceId(out var deviceId))
            return (local, false);

        if (_scopeKey is { } scope && _store.IsDeletePending(scope))
        {
            // The server copy is the one that was stopped. Only a newer local queue counts.
            if (local is not null)
                return (local, true);

            await DeleteOnServerAsync(scope, _bindVersion, cancellationToken);
            return (null, false);
        }

        try
        {
            var remote = await _api.GetMusicSessionAsync(deviceId, cancellationToken);
            if (remote is { Items.Count: > 0 })
                return (remote, false);

            if (local is null || _scopeKey is null)
                return (null, false);

            if (_store.IsSynced(_scopeKey))
            {
                _store.Delete(_scopeKey);
                return (null, false);
            }

            return (local, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogDebug(ex, "Music session fetch failed for device {DeviceId}", deviceId);
            return (local, false);
        }
    }

    private void MarkUnsynced(string scope)
    {
        _store.SetSynced(scope, false);
        _localRevision++;
    }

    private void OnActiveGroupChanged()
    {
        if (_boundUser is null)
            return;

        _ = RebindAfterProfileChangeAsync();
    }

    private async Task RebindAfterProfileChangeAsync()
    {
        try
        {
            if (_boundUser is not { } userId)
                return;

            await BindAndRestoreAsync(userId);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Music session rebind after profile change failed");
        }
    }

    private async Task RefreshRatingsAsync(int version, string? scope, CancellationToken cancellationToken)
    {
        if (scope is null || !_connectivity.IsOnline)
            return;

        try
        {
            if (!TryCopyQueue(out var queued))
                return;

            var ids = queued.Select(track => track.MediaId).Distinct().ToArray();
            if (ids.Length == 0)
                return;

            var ratings = new Dictionary<Guid, int?>();
            const int batchSize = 100;
            for (var offset = 0; offset < ids.Length; offset += batchSize)
            {
                var batch = ids.Skip(offset).Take(batchSize).ToArray();
                var page = await _media.GetLiteMediasAsync(new GetMediasWithPaginationQuery
                {
                    Ids = batch,
                    MediaTypes = [MediaType.MusicTrack],
                    PageNumber = 1,
                    PageSize = batch.Length
                }, cancellationToken);

                if (version != _bindVersion || scope != _scopeKey)
                    return;

                foreach (var item in page?.Items ?? [])
                    ratings[item.Id] = item.UserRating is > 0 ? item.UserRating : null;
            }

            if (version != _bindVersion || scope != _scopeKey || !TryCopyQueue(out var current))
                return;

            foreach (var track in current)
            {
                var rating = ratings.TryGetValue(track.MediaId, out var value) ? value : null;
                track.UserRating = rating;
                _ratings.Set(track.MediaId, rating);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogDebug(ex, "Music session rating refresh failed");
        }
    }

    private static MusicSessionSnapshotDto WithoutRatings(MusicSessionSnapshotDto snapshot) =>
        snapshot with
        {
            Items = snapshot.Items.Select(item => item with { UserRating = null }).ToList()
        };

    private static string ScopeKey(string identityUserId, Guid? profileId) =>
        profileId is Guid profile
            ? $"{identityUserId}.{profile:D}"
            : $"{identityUserId}.none";

    private async Task<AudioPlayerSettingsDto?> ReadSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _preferences.GetEffectiveAudioPlayerSettingsAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    private bool TryGetDeviceId(out Guid deviceId)
    {
        var raw = _deviceStorage.Get(PreferenceKeys.DEVICE_ID);
        return Guid.TryParse(raw, out deviceId) && deviceId != Guid.Empty;
    }

    private static string Fingerprint(MusicSessionSnapshotDto snapshot) =>
        string.Join(
            '|',
            snapshot.SourceKind,
            snapshot.SourceId,
            snapshot.Shuffle,
            snapshot.ShuffleSeed,
            snapshot.RepeatMode,
            snapshot.CurrentMediaId,
            string.Join(',', snapshot.Items.Select(i => i.MediaId)));
}
