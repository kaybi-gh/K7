using K7.Server.Application.Common;
using K7.Server.Application.Common.Helpers;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Domain.Interfaces;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Commands.UpdatePlaybackProgress;

// Share visitors only reach this through ReportShareProgressCommand, which checks the share first.
[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator},{Roles.ShareVisitor}")]
public record UpdatePlaybackProgressCommand(
    Guid MediaId,
    Guid SessionId,
    Guid ReferenceId,
    double Position,
    double Duration,
    PlaybackState State,
    Guid? DeviceId = null,
    Guid? PlaylistId = null,
    Guid? SharedProfileId = null,
    Guid? SyncPlayGroupId = null,
    int? AudioTrackIndex = null,
    int? SubtitleTrackIndex = null,
    Guid? IndexedFileId = null) : IRequest;

public class UpdatePlaybackProgressCommandHandler(
    IApplicationDbContext context,
    IUser currentUserService,
    IPlaybackProgressNotifier progressNotifier,
    IMediaAccessGuard accessGuard,
    IActiveStreamTracker activeStreamTracker,
    IIdentityService identityService,
    IMediaQueryCacheInvalidator cacheInvalidator,
    IUserMediaStateUpdater userMediaStateUpdater,
    ISharedProfileMediaStateUpdater sharedProfileMediaStateUpdater,
    IPlaybackPolicySettingsProvider playbackPolicySettingsProvider,
    ISharedProfilePlaybackResolver viewingGroupPlaybackResolver,
    ISyncPlayPlaybackContextResolver syncPlayPlaybackContextResolver,
    IFfmpegCapabilitiesService ffmpegCapabilitiesService,
    ScrobbleDispatcher scrobbleDispatcher,
    ITranscodeJobManager transcodeJobManager,
    INowPlayingNotifier nowPlayingNotifier,
    ILogger<UpdatePlaybackProgressCommandHandler> logger) : IRequestHandler<UpdatePlaybackProgressCommand>
{
    private readonly ITranscodeJobManager _transcodeJobManager = transcodeJobManager;
    private readonly IApplicationDbContext _context = context;
    private readonly IUser _currentUser = currentUserService;
    private readonly IPlaybackProgressNotifier _progressNotifier = progressNotifier;
    private readonly IMediaAccessGuard _accessGuard = accessGuard;
    private readonly IActiveStreamTracker _activeStreamTracker = activeStreamTracker;
    private readonly IIdentityService _identityService = identityService;
    private readonly IMediaQueryCacheInvalidator _cacheInvalidator = cacheInvalidator;
    private readonly IUserMediaStateUpdater _userMediaStateUpdater = userMediaStateUpdater;
    private readonly ISharedProfileMediaStateUpdater _sharedProfileMediaStateUpdater = sharedProfileMediaStateUpdater;
    private readonly IPlaybackPolicySettingsProvider _playbackPolicySettingsProvider = playbackPolicySettingsProvider;
    private readonly ISharedProfilePlaybackResolver _viewingGroupPlaybackResolver = viewingGroupPlaybackResolver;
    private readonly ISyncPlayPlaybackContextResolver _syncPlayPlaybackContextResolver = syncPlayPlaybackContextResolver;
    private readonly IFfmpegCapabilitiesService _ffmpegCapabilitiesService = ffmpegCapabilitiesService;
    private readonly ScrobbleDispatcher _scrobbleDispatcher = scrobbleDispatcher;
    private readonly INowPlayingNotifier _nowPlayingNotifier = nowPlayingNotifier;
    private readonly ILogger _logger = logger;

    // A resumed session reports the position it restored. The session it carries on last
    // reported at most one progress interval (30 s) earlier.
    private const double ResumeToleranceSeconds = 30;
    private const double ResumeMinPositionSeconds = 1;

    private static readonly string[] DuplicatePlaybackInsertMarkers =
    [
        // Postgres names the index, Sqlite the columns.
        "IX_PlaybackBookmarks_UserId_MediaId_Item",
        "IX_PlaybackBookmarks_SharedProfileId_MediaId_Item",
        "PlaybackBookmarks.UserId, PlaybackBookmarks.MediaId",
        "PlaybackBookmarks.SharedProfileId, PlaybackBookmarks.MediaId",
        "IX_UserMediaStates_UserId_MediaId",
        "UserMediaStates.UserId, UserMediaStates.MediaId",
        "IX_SharedProfileMediaStates_SharedProfileId_MediaId",
        "SharedProfileMediaStates.SharedProfileId, SharedProfileMediaStates.MediaId",
        "IX_MediaPlaybackSessionCoViewers_ReferenceId_UserId",
        "MediaPlaybackSessionCoViewers.ReferenceId, MediaPlaybackSessionCoViewers.UserId"
    ];

    public async Task Handle(UpdatePlaybackProgressCommand request, CancellationToken cancellationToken)
    {
        if (_currentUser.Id is not { } userId)
            return;

        await _accessGuard.EnsureAccessAsync(request.MediaId, cancellationToken);

        var media = await _context.Medias
            .FirstOrDefaultAsync(m => m.Id == request.MediaId, cancellationToken);

        if (media is null) return;

        var timeNow = DateTime.UtcNow;
        // A public share visitor is recorded like a guest: session history and live streams,
        // no personal state.
        var isGuest = _currentUser.IsInRole(Roles.ShareVisitor)
            || (!string.IsNullOrEmpty(_currentUser.IdentityId)
                && await _identityService.IsInRoleAsync(_currentUser.IdentityId, Roles.Guest));

        if (request.State is PlaybackState.Playing or PlaybackState.Buffering or PlaybackState.Paused or PlaybackState.Ended)
            await TryHydrateStreamDecisionAsync(request.SessionId, cancellationToken);

        if (request.AudioTrackIndex is not null || request.SubtitleTrackIndex is not null)
            await ApplyReportedTrackSelectionAsync(request, cancellationToken);

        var existingSession = await _context.MediaPlaybackSessions
            .FirstOrDefaultAsync(s => s.SessionId == request.SessionId, cancellationToken);

        var previousState = existingSession?.State ?? PlaybackState.Unknown;

        MediaPlaybackSession session;
        var isNewSession = existingSession is null;
        if (existingSession is not null)
        {
            session = existingSession;

            // A client may keep one SessionId across tracks. When the media changes, the row
            // carries on as the new play: the play it held is first kept as a row of its own,
            // otherwise a finished listen would vanish from history and stats.
            if (session.MediaId != request.MediaId)
            {
                _context.MediaPlaybackSessions.Add(ArchivePreviousPlay(session, timeNow));

                session.MediaId = request.MediaId;
                session.ReferenceId = request.ReferenceId;
                session.StartedAt = timeNow;
                session.LastUpdateAt = timeNow;
                session.PositionSeconds = 0;
                session.WatchedDurationSeconds = 0;
                session.DurationSeconds = 0;
                session.CompletedAt = null;
                session.StoppedAt = null;
                session.State = request.State;
                session.DeviceId = request.DeviceId ?? session.DeviceId;
                previousState = PlaybackState.Unknown;
            }
            else
            {
                ApplyExistingSessionProgress(session, request, timeNow);
            }

            await SyncSessionDetailsFromStreamDecisionAsync(
                session,
                request.SessionId,
                updateTracks: session.CompletedAt is null,
                cancellationToken);
        }
        else
        {
            session = new MediaPlaybackSession
            {
                UserId = userId,
                MediaId = request.MediaId,
                SessionId = request.SessionId,
                ReferenceId = await ResolveResumedReferenceIdAsync(userId, request, cancellationToken)
                    ?? request.ReferenceId,
                StartedAt = timeNow,
                LastUpdateAt = timeNow,
                State = request.State,
                DeviceId = request.DeviceId
            };
            _context.MediaPlaybackSessions.Add(session);

            var streamInfo = _activeStreamTracker.GetStreamInfo(request.SessionId);
            if (streamInfo?.StreamDecision is { } sd)
            {
                session.Details = CreateDetailsFromStreamDecision(sd);
            }
        }

        session.PositionSeconds = request.State is PlaybackState.Ended or PlaybackState.Idle
            ? Math.Max(session.PositionSeconds, request.Position)
            : request.Position;
        session.DurationSeconds = request.Duration > 0
            ? request.Duration
            : session.DurationSeconds;

        SharedProfilePlaybackContext? viewingGroup = null;
        var requestedSharedProfileId = request.SharedProfileId ?? await _currentUser.GetSharedProfileIdAsync(cancellationToken);
        if (requestedSharedProfileId is { } sharedProfileId)
        {
            viewingGroup = await _viewingGroupPlaybackResolver.ResolveAsync(sharedProfileId, userId, cancellationToken);
            if (viewingGroup is not null)
            {
                session.SharedProfileId ??= viewingGroup.SharedProfileId;
                session.SharedProfileNameSnapshot ??= viewingGroup.GroupName;
                await EnsureCoViewersAsync(session.ReferenceId, viewingGroup.CoViewerUserIds, cancellationToken);
            }
        }

        SyncPlayPlaybackContext? syncPlay = null;
        if (request.SyncPlayGroupId is { } syncPlayGroupId)
        {
            syncPlay = await _syncPlayPlaybackContextResolver.ResolveAsync(
                syncPlayGroupId,
                userId,
                _currentUser.IdentityId,
                cancellationToken);

            if (syncPlay is not null)
            {
                session.CoWatchingWithSnapshot ??= syncPlay.CoWatchingWithSnapshot;
                await EnsureCoViewersAsync(session.ReferenceId, syncPlay.CoViewerUserIds, cancellationToken);
            }
        }

        // Guests record sessions for admin history / active streams, but do not keep personal
        // continue-watching or watched state.
        var hostResult = !isGuest && viewingGroup is null
            ? await _userMediaStateUpdater.ApplyAsync(
                userId, media, request.MediaId, session.PositionSeconds,
                session.DurationSeconds > 0 ? session.DurationSeconds : request.Duration,
                timeNow, cancellationToken)
            : null;

        var sharedResult = !isGuest && viewingGroup is not null
            ? await _sharedProfileMediaStateUpdater.ApplyAsync(
                viewingGroup.SharedProfileId,
                media,
                request.MediaId,
                session.PositionSeconds,
                session.DurationSeconds > 0 ? session.DurationSeconds : request.Duration,
                timeNow,
                cancellationToken)
            : null;

        var activeSharedProfileId = viewingGroup?.SharedProfileId;
        var videoPolicy = await _playbackPolicySettingsProvider.GetEffectiveVideoPolicyAsync(
            userId, activeSharedProfileId, cancellationToken);
        var audioPolicy = await _playbackPolicySettingsProvider.GetEffectiveAudioPolicyAsync(
            userId, activeSharedProfileId, cancellationToken);
        var progressDuration = session.DurationSeconds > 0 ? session.DurationSeconds : request.Duration;
        var progressPosition = Math.Max(session.PositionSeconds, request.Position);
        var progress = progressDuration > 0 ? progressPosition / progressDuration : 0;
        var isMusic = media.Type == MediaType.MusicTrack;
        var completed = isMusic
            ? progress >= audioPolicy.CompletedThresholdPercent / 100.0
              || progressPosition >= audioPolicy.CompletedMinDurationSeconds
            : progress >= videoPolicy.CompletedThresholdPercent / 100.0;

        if (!completed && (hostResult?.WasNewlyCompleted == true || sharedResult?.WasNewlyCompleted == true))
            completed = true;

        if (!completed && progressDuration > 0 && session.WatchedDurationSeconds > 0)
        {
            var watchedRatio = session.WatchedDurationSeconds / progressDuration;
            var threshold = (isMusic ? audioPolicy.CompletedThresholdPercent : videoPolicy.CompletedThresholdPercent) / 100.0;
            if (watchedRatio >= threshold)
                completed = true;
        }

        var newlyCompletedSession = false;
        var newlyCompletedPlay = false;
        if (completed && session.CompletedAt is null)
        {
            session.CompletedAt = timeNow;
            newlyCompletedSession = true;

            // A play resumed in a second session is still one play: the row is marked completed
            // so its time counts, but the play is neither counted nor announced a second time.
            newlyCompletedPlay = !await _context.MediaPlaybackSessions
                .AnyAsync(
                    s => s.ReferenceId == session.ReferenceId
                        && s.SessionId != session.SessionId
                        && s.CompletedAt != null,
                    cancellationToken);
            if (newlyCompletedPlay)
                session.AddDomainEvent(MediaPlaybackCompletedEvent<BaseMedia>.Create(session, media));
        }

        // Music re-listens: UserMediaState.IsCompleted stays true after the first completion, so
        // RecordProgress would skip PlayCount. Count each newly completed play.
        if (newlyCompletedPlay && isMusic && !isGuest && hostResult is { WasNewlyCompleted: false })
        {
            var state = await _context.UserMediaStates
                .FirstOrDefaultAsync(s => s.UserId == userId && s.MediaId == request.MediaId, cancellationToken);
            if (state is not null)
            {
                state.PlayCount++;
                state.LastInteractedAt = timeNow;
            }
        }

        var isTerminalEnd = request.State is PlaybackState.Ended or PlaybackState.Idle;
        var wasAlreadyTerminal = previousState is PlaybackState.Ended or PlaybackState.Idle;
        var watchedForSkip = PlaybackSkipRules.EffectiveWatchedSeconds(
            session.WatchedDurationSeconds,
            session.PositionSeconds);
        if (!isGuest
            && isTerminalEnd
            && !wasAlreadyTerminal
            && PlaybackSkipRules.IsSkippedListen(completed, isFinished: true, watchedForSkip))
        {
            await IncrementSkipCountAsync(
                userId,
                request.MediaId,
                viewingGroup?.SharedProfileId,
                timeNow,
                cancellationToken);
        }

        // Shared-profile mid-progress stays on SharedProfileMediaState only (personal CW stays clean).
        // On completion, mark the media watched for every member so personal "Vu" badges match the group watch.
        if (!isGuest && viewingGroup is not null && newlyCompletedSession)
        {
            var memberIds = viewingGroup.CoViewerUserIds
                .Append(userId)
                .Distinct()
                .ToList();
            await MarkMembersWatchedAsync(memberIds, request.MediaId, timeNow, cancellationToken);
        }

        var notifiedUsers = new List<(Guid UserId, UserMediaStateUpdateResult Result)>();
        if (hostResult is not null)
            notifiedUsers.Add((userId, hostResult));
        else if (sharedResult is not null)
        {
            notifiedUsers.Add((userId, new UserMediaStateUpdateResult(
                sharedResult.ProgressPercentage,
                sharedResult.IsCompleted,
                sharedResult.WasNewlyCompleted,
                sharedResult.CompletedEpisodeId)));
        }

        if (request.State != previousState
            && request.State is not PlaybackState.Unknown)
        {
            var libraryTitle = await _context.IndexedFiles
                .Where(f => f.MediaId == request.MediaId)
                .Join(_context.Libraries, f => f.LibraryId, l => l.Id, (_, l) => l.Title)
                .FirstOrDefaultAsync(cancellationToken);

            var deviceInfo = request.DeviceId.HasValue
                ? await _context.Devices
                    .Where(d => d.Id == request.DeviceId.Value)
                    .Select(d => new { d.DeviceName, DeviceType = d.DeviceType.ToString() })
                    .FirstOrDefaultAsync(cancellationToken)
                : null;

            var identityId = _currentUser.IdentityId;
            var notifUserName = !string.IsNullOrEmpty(identityId)
                ? await _identityService.GetUserNameAsync(identityId)
                : null;

            session.AddDomainEvent(new PlaybackStateChangedEvent(
                request.State,
                previousState,
                userId,
                notifUserName,
                request.MediaId,
                media.Title ?? "",
                media.Type.ToString(),
                request.SessionId,
                request.Position,
                request.Duration,
                libraryTitle,
                deviceInfo?.DeviceName,
                deviceInfo?.DeviceType,
                viewingGroup?.SharedProfileId));
        }

        if (!isGuest && request.PlaylistId is { } playlistId)
            await UserPlaylistStateHelper.TouchLastListenedAsync(_context, userId, playlistId, cancellationToken);

        try
        {
            await SavePlaybackChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (isNewSession && IsDuplicateSessionId(ex))
        {
            DetachSessionGraph(session);

            session = await _context.MediaPlaybackSessions
                .FirstOrDefaultAsync(s => s.SessionId == request.SessionId, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Playback session {request.SessionId} was not found after duplicate insert conflict.");

            ApplyExistingSessionProgress(session, request, timeNow);
            await SyncSessionDetailsFromStreamDecisionAsync(
                session,
                request.SessionId,
                updateTracks: session.CompletedAt is null,
                cancellationToken);

            session.PositionSeconds = request.State is PlaybackState.Ended or PlaybackState.Idle
                ? Math.Max(session.PositionSeconds, request.Position)
                : request.Position;
            session.DurationSeconds = request.Duration > 0
                ? request.Duration
                : session.DurationSeconds;

            if (completed && session.CompletedAt is null)
            {
                session.CompletedAt = timeNow;
                if (newlyCompletedPlay)
                    session.AddDomainEvent(MediaPlaybackCompletedEvent<BaseMedia>.Create(session, media));
            }

            await SavePlaybackChangesAsync(cancellationToken);
        }

        if (!isGuest
            && request.State is PlaybackState.Playing
            && previousState is PlaybackState.Playing
            && session.CompletedAt is null)
        {
            var identityIdForScrobble = _currentUser.IdentityId;
            var scrobbleUserName = !string.IsNullOrEmpty(identityIdForScrobble)
                ? await _identityService.GetUserNameAsync(identityIdForScrobble)
                : null;

            await _scrobbleDispatcher.DispatchProgressAsync(
                request.SessionId,
                userId,
                scrobbleUserName,
                request.MediaId,
                request.State,
                request.Position,
                request.Duration > 0 ? request.Duration : session.DurationSeconds,
                viewingGroup?.SharedProfileId ?? session.SharedProfileId,
                cancellationToken);
        }

        if (request.State is PlaybackState.Playing or PlaybackState.Buffering or PlaybackState.Paused)
        {
            var device = request.DeviceId.HasValue
                ? await _context.Devices
                    .Where(d => d.Id == request.DeviceId.Value)
                    .Select(d => new { d.DeviceName, ClientType = d.ClientType.ToString(), DeviceType = d.DeviceType.ToString() })
                    .FirstOrDefaultAsync(cancellationToken)
                : null;

            var identityId = _currentUser.IdentityId;
            var userName = !string.IsNullOrEmpty(identityId)
                ? await _identityService.GetUserNameAsync(identityId)
                : null;

            string? thumbnailUrl = null;
            var thumbnailPictureId = await _context.Medias
                .Where(m => m.Id == request.MediaId)
                .SelectMany(m => m.Pictures)
                .Where(p => p.Type == MetadataPictureType.Backdrop
                    || p.Type == MetadataPictureType.Still
                    || p.Type == MetadataPictureType.Poster
                    || p.Type == MetadataPictureType.Cover)
                .OrderBy(p => p.Type)
                .Select(p => (Guid?)p.Id)
                .FirstOrDefaultAsync(cancellationToken);

            // Fallback to parent (album/serie) pictures for tracks/episodes
            if (!thumbnailPictureId.HasValue && media is MusicTrack mt)
            {
                thumbnailPictureId = await _context.Medias
                    .Where(m => m.Id == mt.AlbumId)
                    .SelectMany(m => m.Pictures)
                    .Where(p => p.Type == MetadataPictureType.Cover || p.Type == MetadataPictureType.Poster)
                    .OrderBy(p => p.Type)
                    .Select(p => (Guid?)p.Id)
                    .FirstOrDefaultAsync(cancellationToken);
            }
            else if (!thumbnailPictureId.HasValue && media is SerieEpisode episode)
            {
                thumbnailPictureId = await _context.Medias
                    .Where(m => m.Id == episode.SerieId)
                    .SelectMany(m => m.Pictures)
                    .Where(p => p.Type == MetadataPictureType.Backdrop || p.Type == MetadataPictureType.Poster)
                    .OrderBy(p => p.Type)
                    .Select(p => (Guid?)p.Id)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (thumbnailPictureId.HasValue)
            {
                thumbnailUrl = $"/api/metadata-pictures/{thumbnailPictureId.Value}?size=Small";
            }

            Guid? parentId = null;
            int? seasonNumber = null;
            int? episodeNumber = null;
            string? artist = null;
            string? albumTitle = null;
            string? seriesTitle = null;
            if (media is MusicTrack track)
            {
                parentId = track.AlbumId;
                var labels = await _context.Medias.OfType<MusicTrack>()
                    .AsNoTracking()
                    .Where(t => t.Id == track.Id)
                    .Select(t => new
                    {
                        Artist = t.Artist != null
                            ? t.Artist.Title
                            : t.Album.Artist != null ? t.Album.Artist.Title : null,
                        Album = t.Album.Title
                    })
                    .FirstOrDefaultAsync(cancellationToken);
                artist = labels?.Artist;
                albumTitle = labels?.Album;
            }
            else if (media is SerieEpisode ep)
            {
                parentId = ep.SerieId;
                episodeNumber = ep.EpisodeNumber;
                seriesTitle = await _context.Medias
                    .Where(m => m.Id == ep.SerieId)
                    .Select(m => m.Title)
                    .FirstOrDefaultAsync(cancellationToken);
                seasonNumber = ep.Season?.SeasonNumber
                    ?? await _context.Medias.OfType<SerieSeason>()
                        .Where(s => s.Id == ep.SeasonId)
                        .Select(s => (int?)s.SeasonNumber)
                        .FirstOrDefaultAsync(cancellationToken);
            }

            _activeStreamTracker.Upsert(request.SessionId, new ActiveStreamInfo
            {
                SessionId = request.SessionId,
                IdentityUserId = identityId ?? userId.ToString(),
                UserId = userId,
                UserName = userName,
                MediaId = request.MediaId,
                MediaTitle = media.Title,
                Artist = artist,
                AlbumTitle = albumTitle,
                SeriesTitle = seriesTitle,
                MediaType = media.Type.ToString(),
                ParentId = parentId,
                IndexedFileId = request.IndexedFileId,
                SeasonNumber = seasonNumber,
                EpisodeNumber = episodeNumber,
                DeviceId = request.DeviceId,
                DeviceName = device?.DeviceName,
                DeviceClient = device?.ClientType,
                DeviceType = device?.DeviceType,
                ThumbnailUrl = thumbnailUrl,
                StartedAt = session.StartedAt,
                Position = request.Position,
                Duration = request.Duration,
                State = (int)request.State,
                SharedProfileName = session.SharedProfileNameSnapshot ?? session.CoWatchingWithSnapshot,
                AudioTrackIndex = request.AudioTrackIndex,
                SubtitleTrackIndex = request.SubtitleTrackIndex
            });
        }
        else
        {
            _activeStreamTracker.Remove(request.SessionId);
        }

        var nowPlayingIdentity = _currentUser.IdentityId;
        if (!string.IsNullOrEmpty(nowPlayingIdentity))
            await _nowPlayingNotifier.NotifyAsync(nowPlayingIdentity, cancellationToken);

        // Player closed (Idle) or media finished (Ended): stop ffmpeg for jobs this session
        // was the last consumer of. Otherwise the AAC window / remux head ran on to its
        // target and the next launch paid its stop on the first segment request.
        if (request.State is PlaybackState.Idle or PlaybackState.Ended)
        {
            try
            {
                await _transcodeJobManager.ReleaseSessionAsync(request.SessionId, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to release transcode jobs for session {SessionId}", request.SessionId);
            }
        }

        // A plain progress tick only changes the reporting user's own rows (Continue Watching,
        // progress bars), so it bumps that user's cache version. Completion, shared profiles and
        // co-watching also change what other users see (watched badges, trending, group state).
        var affectsOtherUsers = newlyCompletedSession
            || hostResult?.WasNewlyCompleted == true
            || sharedResult?.WasNewlyCompleted == true
            || viewingGroup is not null
            || syncPlay is not null;
        var reportingIdentityId = _currentUser.IdentityId;
        if (affectsOtherUsers || string.IsNullOrEmpty(reportingIdentityId))
            _cacheInvalidator.InvalidateAll();
        else
            _cacheInvalidator.InvalidateUser(reportingIdentityId);

        var identityByUserId = await _context.Users
            .AsNoTracking()
            .Where(u => notifiedUsers.Select(n => n.UserId).Contains(u.Id) && u.IdentityUserId != null)
            .Select(u => new { u.Id, u.IdentityUserId })
            .ToDictionaryAsync(u => u.Id, u => u.IdentityUserId!, cancellationToken);

        foreach (var (notifiedUserId, result) in notifiedUsers)
        {
            _logger.LogDebug(
                "Playback progress updated: userId={UserId}, mediaId={MediaId}, progress={Progress:F1}%",
                notifiedUserId, request.MediaId, result.ProgressPercentage);

            if (!identityByUserId.TryGetValue(notifiedUserId, out var identityUserId))
                continue;

            await _progressNotifier.NotifyProgressUpdatedAsync(
                identityUserId,
                request.MediaId,
                result.ProgressPercentage,
                result.IsCompleted,
                media.Type,
                cancellationToken);
        }
    }

    private async Task IncrementSkipCountAsync(
        Guid userId,
        Guid mediaId,
        Guid? sharedProfileId,
        DateTime timeNow,
        CancellationToken cancellationToken)
    {
        if (sharedProfileId is { } profileId)
        {
            var sharedState = await FindSharedProfileMediaStateAsync(profileId, mediaId, cancellationToken);
            if (sharedState is null)
            {
                sharedState = new SharedProfileMediaState
                {
                    SharedProfileId = profileId,
                    MediaId = mediaId,
                    SkipCount = 1,
                    LastInteractedAt = timeNow
                };
                _context.SharedProfileMediaStates.Add(sharedState);
            }
            else
            {
                sharedState.SkipCount++;
                sharedState.LastInteractedAt = timeNow;
            }

            return;
        }

        var state = await FindUserMediaStateAsync(userId, mediaId, cancellationToken);
        if (state is null)
        {
            _context.UserMediaStates.Add(new UserMediaState
            {
                UserId = userId,
                MediaId = mediaId,
                SkipCount = 1,
                LastInteractedAt = timeNow
            });
            return;
        }

        state.SkipCount++;
        state.LastInteractedAt = timeNow;
    }

    private async Task<SharedProfileMediaState?> FindSharedProfileMediaStateAsync(
        Guid profileId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var state = await _context.SharedProfileMediaStates
            .FirstOrDefaultAsync(s => s.SharedProfileId == profileId && s.MediaId == mediaId, cancellationToken);
        if (state is not null)
            return state;

        // ApplyAsync may already have Added a row in this SaveChanges batch.
        return _context.SharedProfileMediaStates.Local
            .FirstOrDefault(s => s.SharedProfileId == profileId && s.MediaId == mediaId);
    }

    private async Task<UserMediaState?> FindUserMediaStateAsync(
        Guid userId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var state = await _context.UserMediaStates
            .FirstOrDefaultAsync(s => s.UserId == userId && s.MediaId == mediaId, cancellationToken);
        if (state is not null)
            return state;

        return _context.UserMediaStates.Local
            .FirstOrDefault(s => s.UserId == userId && s.MediaId == mediaId);
    }

    private static void ApplyExistingSessionProgress(
        MediaPlaybackSession session,
        UpdatePlaybackProgressCommand request,
        DateTime timeNow)
    {
        if (session.State == PlaybackState.Playing && session.LastUpdateAt.HasValue)
        {
            var delta = (timeNow - session.LastUpdateAt.Value).TotalSeconds;
            if (delta > 0)
            {
                // Native clients heartbeat often (< 2 min). OpenSubsonic / reportPlayback may
                // only send start + pause/end, so credit longer gaps when playback stops.
                var maxDelta = request.State is PlaybackState.Ended or PlaybackState.Idle or PlaybackState.Paused
                    ? (session.DurationSeconds > 0 ? session.DurationSeconds : delta)
                    : 120;
                if (delta <= maxDelta)
                    session.WatchedDurationSeconds += delta;
                else if (request.State is PlaybackState.Ended or PlaybackState.Idle or PlaybackState.Paused)
                    session.WatchedDurationSeconds += maxDelta;
            }
        }

        if (request.State is PlaybackState.Paused or PlaybackState.Ended or PlaybackState.Idle
            && session.State == PlaybackState.Playing)
        {
            session.StoppedAt = timeNow;
        }
        else if (request.State is PlaybackState.Ended or PlaybackState.Idle)
        {
            session.StoppedAt ??= timeNow;
        }

        session.LastUpdateAt = timeNow;
        session.State = request.State;

        // Prefer a visible history duration when the client reported a position but we
        // never accumulated watched time (e.g. first pause right after start).
        if (request.State is PlaybackState.Paused or PlaybackState.Ended or PlaybackState.Idle
            && session.WatchedDurationSeconds <= 0
            && request.Position > 0)
        {
            session.WatchedDurationSeconds = request.Position;
        }
    }

    private void DetachSessionGraph(MediaPlaybackSession session)
    {
        if (session.Details is not null)
            _context.Entry(session.Details).State = EntityState.Detached;

        _context.Entry(session).State = EntityState.Detached;
    }

    /// <summary>
    /// Progress ticks race on bookmark delete / state updates. Without row versions EF still
    /// throws concurrency when a DELETE/UPDATE affects 0 rows. Retry so completion domain
    /// events (scrobble Watched) are not dropped. Concurrent ticks can also both insert the
    /// same resume bookmark, media state or co-viewer; the loser folds its values into the
    /// row that won and retries.
    /// </summary>
    private async Task SavePlaybackChangesAsync(CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                _logger.LogWarning(
                    ex,
                    "Playback progress concurrency conflict on attempt {Attempt}, retrying",
                    attempt);

                foreach (var entry in ex.Entries)
                {
                    if (entry.State is EntityState.Deleted)
                    {
                        entry.State = EntityState.Detached;
                        continue;
                    }

                    var databaseValues = await entry.GetDatabaseValuesAsync(cancellationToken);
                    if (databaseValues is null)
                    {
                        entry.State = EntityState.Detached;
                        continue;
                    }

                    // Keep our intended values, refresh originals so the next UPDATE matches.
                    entry.OriginalValues.SetValues(databaseValues);
                }
            }
            catch (DbUpdateException ex) when (attempt < maxAttempts && IsDuplicatePlaybackInsert(ex))
            {
                _logger.LogWarning(
                    ex,
                    "Playback insert conflict on attempt {Attempt}, retrying",
                    attempt);

                if (!await MergeDuplicateInsertsAsync(cancellationToken))
                    throw;
            }
        }
    }

    /// <summary>
    /// Replaces pending inserts that lost a race with an update of the stored row.
    /// Returns false when nothing could be reconciled, so the caller does not retry blindly.
    /// </summary>
    private async Task<bool> MergeDuplicateInsertsAsync(CancellationToken cancellationToken)
    {
        var merged = await MergeDuplicateItemBookmarksAsync(cancellationToken);
        merged |= await MergeDuplicateUserMediaStatesAsync(cancellationToken);
        merged |= await MergeDuplicateSharedProfileMediaStatesAsync(cancellationToken);
        merged |= await DropDuplicateCoViewersAsync(cancellationToken);
        return merged;
    }

    private async Task<bool> MergeDuplicateItemBookmarksAsync(CancellationToken cancellationToken)
    {
        var pending = _context.PlaybackBookmarks.Local
            .OfType<ItemPlaybackBookmark>()
            .Where(b => _context.Entry(b).State is EntityState.Added)
            .ToList();

        var merged = false;
        foreach (var bookmark in pending)
        {
            var query = _context.PlaybackBookmarks
                .OfType<ItemPlaybackBookmark>()
                .Where(b => b.Id != bookmark.Id && b.MediaId == bookmark.MediaId);

            query = bookmark.UserId is { } userId
                ? query.Where(b => b.UserId == userId)
                : query.Where(b => b.SharedProfileId == bookmark.SharedProfileId);

            var stored = await query.FirstOrDefaultAsync(cancellationToken);
            if (stored is null)
                continue;

            _context.Entry(bookmark).State = EntityState.Detached;
            stored.PositionSeconds = bookmark.PositionSeconds;
            stored.DurationSeconds = bookmark.DurationSeconds > 0 ? bookmark.DurationSeconds : stored.DurationSeconds;
            stored.UpdatedAt = bookmark.UpdatedAt;
            merged = true;
        }

        return merged;
    }

    // Both ticks saw no row for the same play, so they count the same play, skip or
    // completion: the stored row keeps the higher counts, never their sum.
    private async Task<bool> MergeDuplicateUserMediaStatesAsync(CancellationToken cancellationToken)
    {
        var pending = _context.UserMediaStates.Local
            .Where(s => _context.Entry(s).State is EntityState.Added)
            .ToList();

        var merged = false;
        foreach (var state in pending)
        {
            var stored = await _context.UserMediaStates
                .FirstOrDefaultAsync(
                    s => s.Id != state.Id && s.UserId == state.UserId && s.MediaId == state.MediaId,
                    cancellationToken);
            if (stored is null)
                continue;

            _context.Entry(state).State = EntityState.Detached;
            stored.IsCompleted |= state.IsCompleted;
            stored.PlayCount = Math.Max(stored.PlayCount, state.PlayCount);
            stored.SkipCount = Math.Max(stored.SkipCount, state.SkipCount);
            stored.LastInteractedAt = Latest(stored.LastInteractedAt, state.LastInteractedAt);
            merged = true;
        }

        return merged;
    }

    private async Task<bool> MergeDuplicateSharedProfileMediaStatesAsync(CancellationToken cancellationToken)
    {
        var pending = _context.SharedProfileMediaStates.Local
            .Where(s => _context.Entry(s).State is EntityState.Added)
            .ToList();

        var merged = false;
        foreach (var state in pending)
        {
            var stored = await _context.SharedProfileMediaStates
                .FirstOrDefaultAsync(
                    s => s.Id != state.Id && s.SharedProfileId == state.SharedProfileId && s.MediaId == state.MediaId,
                    cancellationToken);
            if (stored is null)
                continue;

            _context.Entry(state).State = EntityState.Detached;
            stored.IsCompleted |= state.IsCompleted;
            stored.PlayCount = Math.Max(stored.PlayCount, state.PlayCount);
            stored.SkipCount = Math.Max(stored.SkipCount, state.SkipCount);
            stored.LastInteractedAt = Latest(stored.LastInteractedAt, state.LastInteractedAt);
            merged = true;
        }

        return merged;
    }

    // A co-viewer row only says who watched along: the stored one already says it.
    private async Task<bool> DropDuplicateCoViewersAsync(CancellationToken cancellationToken)
    {
        var pending = _context.MediaPlaybackSessionCoViewers.Local
            .Where(c => _context.Entry(c).State is EntityState.Added)
            .ToList();

        var merged = false;
        foreach (var coViewer in pending)
        {
            var exists = await _context.MediaPlaybackSessionCoViewers
                .AnyAsync(
                    c => c.Id != coViewer.Id && c.ReferenceId == coViewer.ReferenceId && c.UserId == coViewer.UserId,
                    cancellationToken);
            if (!exists)
                continue;

            _context.Entry(coViewer).State = EntityState.Detached;
            merged = true;
        }

        return merged;
    }

    private static DateTime? Latest(DateTime? first, DateTime? second) =>
        first is null || (second is not null && second > first) ? second : first;

    private static bool IsDuplicatePlaybackInsert(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return DuplicatePlaybackInsertMarkers.Any(marker => message.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Copies the play a reused session row held into a closed row of its own.
    /// </summary>
    private static MediaPlaybackSession ArchivePreviousPlay(MediaPlaybackSession session, DateTime timeNow) =>
        new()
        {
            UserId = session.UserId,
            MediaId = session.MediaId,
            SessionId = Guid.NewGuid(),
            ReferenceId = session.ReferenceId,
            StartedAt = session.StartedAt,
            LastUpdateAt = session.LastUpdateAt,
            CompletedAt = session.CompletedAt,
            StoppedAt = session.StoppedAt ?? session.LastUpdateAt ?? timeNow,
            PositionSeconds = session.PositionSeconds,
            DurationSeconds = session.DurationSeconds,
            WatchedDurationSeconds = session.WatchedDurationSeconds,
            State = session.State is PlaybackState.Ended or PlaybackState.Idle
                ? session.State
                : PlaybackState.Ended,
            DeviceId = session.DeviceId,
            SharedProfileId = session.SharedProfileId,
            SharedProfileNameSnapshot = session.SharedProfileNameSnapshot,
            CoWatchingWithSnapshot = session.CoWatchingWithSnapshot
        };

    /// <summary>
    /// Finds the play a new session carries on. A session that starts where an interrupted one
    /// of the same media stopped (app restarted, queue restored, session taken over on another
    /// device) is the same play: it takes its ReferenceId, so history and stats count it once.
    /// </summary>
    private async Task<Guid?> ResolveResumedReferenceIdAsync(
        Guid userId,
        UpdatePlaybackProgressCommand request,
        CancellationToken cancellationToken)
    {
        if (request.Position <= ResumeMinPositionSeconds)
            return null;

        var previous = await _context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.MediaId == request.MediaId)
            .OrderByDescending(s => s.LastUpdateAt ?? s.StartedAt)
            .Select(s => new { s.ReferenceId, s.State, s.PositionSeconds })
            .FirstOrDefaultAsync(cancellationToken);

        // Ended or Idle means the client closed that play itself: what follows is a new one.
        if (previous is null || previous.State is PlaybackState.Ended or PlaybackState.Idle)
            return null;

        return Math.Abs(request.Position - previous.PositionSeconds) <= ResumeToleranceSeconds
            ? previous.ReferenceId
            : null;
    }

    private static bool IsDuplicateSessionId(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("IX_MediaPlaybackSessions_SessionId", StringComparison.OrdinalIgnoreCase)
            || message.Contains("MediaPlaybackSessions.SessionId", StringComparison.OrdinalIgnoreCase);
    }

    private async Task EnsureCoViewersAsync(
        Guid referenceId,
        IReadOnlyList<Guid> coViewerUserIds,
        CancellationToken cancellationToken)
    {
        if (coViewerUserIds.Count == 0)
            return;

        var existing = await _context.MediaPlaybackSessionCoViewers
            .Where(c => c.ReferenceId == referenceId)
            .Select(c => c.UserId)
            .ToListAsync(cancellationToken);

        foreach (var coViewerUserId in coViewerUserIds.Where(id => !existing.Contains(id)))
        {
            _context.MediaPlaybackSessionCoViewers.Add(new MediaPlaybackSessionCoViewer
            {
                ReferenceId = referenceId,
                UserId = coViewerUserId
            });
        }
    }

    private async Task MarkMembersWatchedAsync(
        IReadOnlyList<Guid> memberUserIds,
        Guid mediaId,
        DateTime timeNow,
        CancellationToken cancellationToken)
    {
        if (memberUserIds.Count == 0)
            return;

        var existingStates = await _context.UserMediaStates
            .Where(s => memberUserIds.Contains(s.UserId) && s.MediaId == mediaId)
            .ToDictionaryAsync(s => s.UserId, cancellationToken);

        foreach (var memberId in memberUserIds)
        {
            if (existingStates.TryGetValue(memberId, out var state))
            {
                if (!state.IsCompleted)
                    state.PlayCount++;

                state.IsCompleted = true;
                state.LastInteractedAt = timeNow;
                continue;
            }

            _context.UserMediaStates.Add(new UserMediaState
            {
                UserId = memberId,
                MediaId = mediaId,
                PlayCount = 1,
                IsCompleted = true,
                LastInteractedAt = timeNow
            });
        }
    }

    private async Task TryHydrateStreamDecisionAsync(
        Guid streamSessionId,
        CancellationToken cancellationToken)
    {
        await StreamDecisionHydrator.TryHydrateTrackerAsync(
            streamSessionId,
            _activeStreamTracker,
            _context,
            _ffmpegCapabilitiesService,
            _logger,
            cancellationToken);
    }

    private async Task SyncSessionDetailsFromStreamDecisionAsync(
        MediaPlaybackSession session,
        Guid streamSessionId,
        bool updateTracks,
        CancellationToken cancellationToken)
    {
        var streamInfo = _activeStreamTracker.GetStreamInfo(streamSessionId);
        if (streamInfo?.StreamDecision is not { } sd)
            return;

        var details = session.Details
            ?? await _context.PlaybackSessionDetails
                .FirstOrDefaultAsync(d => d.MediaPlaybackSessionId == session.Id, cancellationToken);

        if (details is null)
        {
            details = CreateDetailsFromStreamDecision(sd);
            details.MediaPlaybackSessionId = session.Id;
            _context.PlaybackSessionDetails.Add(details);
            session.Details = details;
            return;
        }

        ApplyStreamDecisionToDetails(details, sd, updateTracks);
    }

    private static PlaybackSessionDetails CreateDetailsFromStreamDecision(StreamDecisionDto sd)
    {
        var details = new PlaybackSessionDetails();
        ApplyStreamDecisionToDetails(details, sd, updateTracks: true);
        return details;
    }

    private static void ApplyStreamDecisionToDetails(
        PlaybackSessionDetails details,
        StreamDecisionDto sd,
        bool updateTracks)
    {
        var videoIsTranscoded = IsVideoTranscoded(sd);
        var audioIsTranscoded = sd.SourceAudioCodec is not null
            && sd.StreamAudioCodec is not null
            && !string.Equals(sd.SourceAudioCodec, sd.StreamAudioCodec, StringComparison.OrdinalIgnoreCase);
        var isTransmux = sd.Mode == PlaybackMode.Transmux;

        details.IsTranscode = videoIsTranscoded || audioIsTranscoded;
        details.VideoDecision = videoIsTranscoded ? "Transcode" : isTransmux ? "Transmux" : "Direct";
        details.AudioDecision = audioIsTranscoded ? "Transcode" : isTransmux ? "Transmux" : "Direct";
        details.TranscodeReason = sd.Reason != TranscodeReason.None ? sd.Reason : null;
        details.Bitrate = sd.Bitrate;
        details.SourceVideoCodec = sd.SourceVideoCodec;
        details.SourceAudioCodec = sd.SourceAudioCodec;
        details.SourceVideoWidth = ParseResolutionWidth(sd.SourceResolution);
        details.SourceVideoHeight = ParseResolutionHeight(sd.SourceResolution);
        details.StreamVideoCodec = sd.StreamVideoCodec;
        details.StreamAudioCodec = sd.StreamAudioCodec;

        if (!updateTracks)
            return;

        details.AudioTrackLanguage = sd.AudioTrackLanguage;
        details.AudioTrackTitle = sd.AudioTrackTitle;
        details.AudioChannelLayout = sd.AudioChannelLayout;
        details.SubtitleTrackLanguage = sd.SubtitleTrackLanguage;
        details.SubtitleTrackTitle = sd.SubtitleTrackTitle;
    }

    private async Task ApplyReportedTrackSelectionAsync(
        UpdatePlaybackProgressCommand request,
        CancellationToken cancellationToken)
    {
        var existing = _activeStreamTracker.GetStreamInfo(request.SessionId)?.StreamDecision;
        if (existing is null)
            return;

        var streamSession = await _context.StreamSessions
            .FirstOrDefaultAsync(s => s.Id == request.SessionId, cancellationToken);
        if (streamSession?.IndexedFileId is not { } indexedFileId)
            return;

        var indexedFile = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstOrDefaultAsync(x => x.Id == indexedFileId, cancellationToken);

        if (indexedFile?.FileMetadata is not VideoFileMetadata videoMeta)
            return;

        await _context.Entry(videoMeta).Collection(v => v.AudioTracks).LoadAsync(cancellationToken);
        await _context.Entry(videoMeta).Collection(v => v.SubtitleTracks).LoadAsync(cancellationToken);

        var audio = videoMeta.AudioTracks.FirstOrDefault(t => t.Index == request.AudioTrackIndex);
        var subtitle = request.SubtitleTrackIndex is int subIdx
            ? videoMeta.SubtitleTracks.FirstOrDefault(t => t.Index == subIdx)
            : null;

        var updated = StreamDecisionTrackSelection.Apply(
            existing,
            audio,
            subtitle,
            subtitleSpecified: true);
        _activeStreamTracker.UpdateStreamDecision(request.SessionId, updated);

        var settings = DeserializePlaybackSettings(streamSession.PlaybackSettingsJson);
        if (request.AudioTrackIndex is int audioIndex)
            settings.AudioTrackIndex = audioIndex;
        settings.SubtitleTrackIndex = request.SubtitleTrackIndex;
        streamSession.PlaybackSettingsJson = System.Text.Json.JsonSerializer.Serialize(settings);
    }

    private static PlaybackSettingsDto DeserializePlaybackSettings(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<PlaybackSettingsDto>(json) ?? new PlaybackSettingsDto();
        }
        catch (System.Text.Json.JsonException)
        {
            return new PlaybackSettingsDto();
        }
    }

    private static bool IsVideoTranscoded(StreamDecisionDto sd) =>
        sd.Mode == PlaybackMode.Transcode
        || sd.IsSubtitleBurnIn
        || sd.Reason.HasFlag(TranscodeReason.SubtitlesBurnIn)
        || sd.Reason.HasFlag(TranscodeReason.ResolutionNotSupported)
        || sd.Reason.HasFlag(TranscodeReason.QualityDownscale)
        || (sd.SourceResolution is not null
            && sd.StreamResolution is not null
            && !string.Equals(sd.SourceResolution, sd.StreamResolution, StringComparison.OrdinalIgnoreCase))
        || (sd.SourceVideoCodec is not null
            && sd.StreamVideoCodec is not null
            && !string.Equals(sd.SourceVideoCodec, sd.StreamVideoCodec, StringComparison.OrdinalIgnoreCase));

    private static int? ParseResolutionWidth(string? resolution)
    {
        if (resolution is null) return null;
        var parts = resolution.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out var w) ? w : null;
    }

    private static int? ParseResolutionHeight(string? resolution)
    {
        if (resolution is null) return null;
        var parts = resolution.Split('x');
        return parts.Length == 2 && int.TryParse(parts[1], out var h) ? h : null;
    }
}
