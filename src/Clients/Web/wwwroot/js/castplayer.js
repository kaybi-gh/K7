// K7 Chromecast integration for the web, on the Cast Application Framework (CAF) sender.
// cast_sender.js?loadCastFramework=1 loads it (App.razor) and calls __onGCastApiAvailable.
// The framework owns the session: one CastContext, one RemotePlayer that follows the receiver.

let dotNetRef = null;
let castReady = false;
let initRequested = false;
let castContext = null;
let remotePlayer = null;
let remotePlayerController = null;
let statusInterval = null;
// True while a media loads: the previous one reports IDLE, which is not the end of the cast.
let loadInProgress = false;
// True once a media of this session loaded: its disappearance then means the cast ended.
let mediaSeen = false;
// Seconds in a row without a media. A fresh session lists the loaded media only after its
// first status: a short gap right after the load is not the end of the cast.
let missingMediaTicks = 0;

const MEDIA_LOAD_TIMEOUT_MS = 30000;
const MISSING_MEDIA_TICKS_BEFORE_END = 5;

window.__onGCastApiAvailable = function (isAvailable) {
    if (!isAvailable) return;
    castReady = true;
    if (initRequested) {
        setupCastContext();
        notify('OnCastInitialized');
    }
};

window.K7Cast = {
    init: function (ref) {
        dotNetRef = ref;
        initRequested = true;

        // The framework script loads async: __onGCastApiAvailable finishes the setup later.
        if (!castReady && !(window.cast && window.cast.framework)) return false;
        castReady = true;
        setupCastContext();
        return true;
    },

    requestSession: async function () {
        if (!castContext) return false;
        try {
            await castContext.requestSession();
            return !!castContext.getCurrentSession();
        } catch (error) {
            console.warn('Cast session request failed:', error);
            return false;
        }
    },

    // Resolves true once the receiver has loaded the media, false when it refused it.
    castMedia: async function (url, contentType, title, subtitle, thumbnailUrl, duration, startPosition, textTracks, textStyle) {
        const session = getSession();
        if (!session) return false;

        const mediaInfo = new chrome.cast.media.MediaInfo(url, contentType);
        mediaInfo.streamType = chrome.cast.media.StreamType.BUFFERED;
        if (duration) mediaInfo.duration = duration;

        const metadata = new chrome.cast.media.GenericMediaMetadata();
        if (title) metadata.title = title;
        if (subtitle) metadata.subtitle = subtitle;
        if (thumbnailUrl) metadata.images = [new chrome.cast.Image(thumbnailUrl)];
        mediaInfo.metadata = metadata;

        if (textTracks && textTracks.length > 0) {
            mediaInfo.tracks = textTracks.map((t) => {
                const track = new chrome.cast.media.Track(t.id, chrome.cast.media.TrackType.TEXT);
                track.trackContentId = t.url;
                track.trackContentType = 'text/vtt';
                track.subtype = chrome.cast.media.TextTrackType.SUBTITLES;
                track.name = t.name || t.language || null;
                track.language = t.language || null;
                return track;
            });
        }

        // The user's subtitle settings; without them the receiver uses its own default look.
        if (textStyle) {
            const style = new chrome.cast.media.TextTrackStyle();
            style.foregroundColor = textStyle.foregroundColor;
            style.backgroundColor = textStyle.backgroundColor;
            style.edgeType = textStyle.edgeType;
            style.edgeColor = textStyle.edgeColor;
            style.fontScale = textStyle.fontScale;
            style.fontGenericFamily = textStyle.fontGenericFamily;
            style.windowType = 'NONE';
            mediaInfo.textTrackStyle = style;
        }

        const request = new chrome.cast.media.LoadRequest(mediaInfo);
        request.autoplay = true;
        request.currentTime = startPosition || 0;

        loadInProgress = true;
        let timer = null;
        try {
            const timeout = new Promise((_, reject) => {
                timer = setTimeout(() => reject('timeout'), MEDIA_LOAD_TIMEOUT_MS);
            });
            await Promise.race([session.loadMedia(request), timeout]);
            mediaSeen = true;
            missingMediaTicks = 0;
            notify('OnMediaLoaded');
            startStatusUpdates();
            return true;
        } catch (error) {
            console.error('Cast media error:', error);
            notify('OnMediaError', String(error || 'Unknown error'));
            return false;
        } finally {
            clearTimeout(timer);
            loadInProgress = false;
        }
    },

    // Shows one side-loaded text track, or none when trackId is null.
    setActiveTextTrack: function (trackId) {
        const media = getMediaSession();
        if (!media) return Promise.resolve(false);

        const ids = trackId === null || trackId === undefined ? [] : [trackId];
        const request = new chrome.cast.media.EditTracksInfoRequest(ids);
        return new Promise((resolve) => {
            media.editTracksInfo(request,
                () => resolve(true),
                (error) => {
                    console.error('Cast subtitle change failed:', error);
                    resolve(false);
                });
        });
    },

    play: function () {
        const media = getMediaSession();
        if (media) media.play(null, () => { }, logError);
    },

    pause: function () {
        const media = getMediaSession();
        if (media) media.pause(null, () => { }, logError);
    },

    stop: function () {
        const media = getMediaSession();
        if (media) media.stop(null, () => { }, logError);
    },

    seek: function (seconds) {
        const media = getMediaSession();
        if (!media) return;
        const request = new chrome.cast.media.SeekRequest();
        request.currentTime = seconds;
        media.seek(request, () => { }, logError);
    },

    setVolume: function (volume) {
        const session = getSession();
        if (session) session.setVolume(volume).catch(logError);
    },

    stopCasting: function () {
        stopStatusUpdates();
        mediaSeen = false;
        if (castContext && castContext.getCurrentSession()) castContext.endCurrentSession(true);
    },

    isAvailable: function () {
        return castReady;
    },

    isCasting: function () {
        return !!getSession();
    },

    dispose: function () {
        dotNetRef = null;
        stopStatusUpdates();
    }
};

function setupCastContext() {
    if (castContext) return;

    castContext = cast.framework.CastContext.getInstance();
    castContext.setOptions({
        receiverApplicationId: chrome.cast.media.DEFAULT_MEDIA_RECEIVER_APP_ID,
        autoJoinPolicy: chrome.cast.AutoJoinPolicy.ORIGIN_SCOPED
    });

    remotePlayer = new cast.framework.RemotePlayer();
    remotePlayerController = new cast.framework.RemotePlayerController(remotePlayer);

    castContext.addEventListener(cast.framework.CastContextEventType.CAST_STATE_CHANGED, (event) => {
        notify('OnReceiverAvailabilityChanged', event.castState !== cast.framework.CastState.NO_DEVICES_AVAILABLE);
    });

    // A stop from the TV or the browser Cast menu ends the session here too.
    castContext.addEventListener(cast.framework.CastContextEventType.SESSION_STATE_CHANGED, (event) => {
        switch (event.sessionState) {
            case cast.framework.SessionState.SESSION_STARTED:
            case cast.framework.SessionState.SESSION_RESUMED:
                notify('OnCastStateChanged', true);
                break;
            case cast.framework.SessionState.SESSION_ENDED:
                stopStatusUpdates();
                mediaSeen = false;
                notify('OnCastStateChanged', false);
                break;
        }
    });
}

function getSession() {
    return castContext ? castContext.getCurrentSession() : null;
}

function getMediaSession() {
    const session = getSession();
    return session ? session.getMediaSession() : null;
}

function startStatusUpdates() {
    stopStatusUpdates();
    statusInterval = setInterval(reportStatus, 1000);
}

function stopStatusUpdates() {
    if (statusInterval) {
        clearInterval(statusInterval);
        statusInterval = null;
    }
}

// Every second: the RemotePlayer keeps currentTime moving while the receiver plays.
function reportStatus() {
    if (!dotNetRef || loadInProgress || !getSession()) return;

    const media = getMediaSession();
    let state;
    if (!media) {
        // The media is gone after having played (stopped from the TV): the cast is over.
        missingMediaTicks++;
        if (!mediaSeen || missingMediaTicks < MISSING_MEDIA_TICKS_BEFORE_END) return;
        state = 'idle';
    } else {
        missingMediaTicks = 0;
        switch (media.playerState) {
            case chrome.cast.media.PlayerState.PLAYING:
                state = 'playing';
                break;
            case chrome.cast.media.PlayerState.PAUSED:
                state = 'paused';
                break;
            case chrome.cast.media.PlayerState.IDLE:
                // The receiver also reports IDLE while it starts the stream, and when a newer
                // load (other audio track) replaces the media: only a real end stops the cast.
                state = isEndOfMedia(media.idleReason) ? 'idle' : 'buffering';
                break;
            default:
                state = 'buffering';
                break;
        }
    }

    // The media session extrapolates from the last status the receiver sent.
    const position = media && typeof media.getEstimatedTime === 'function'
        ? media.getEstimatedTime()
        : (remotePlayer ? remotePlayer.currentTime : 0);
    const duration = (remotePlayer && remotePlayer.duration) || (media && media.media && media.media.duration) || 0;
    const volume = remotePlayer ? remotePlayer.volumeLevel : 1;

    if (state === 'idle') {
        stopStatusUpdates();
        mediaSeen = false;
    }
    dotNetRef.invokeMethodAsync('OnMediaStatusUpdate', state, position || 0, duration, volume || 1);
}

function isEndOfMedia(idleReason) {
    const reasons = chrome.cast.media.IdleReason;
    return idleReason === reasons.FINISHED || idleReason === reasons.CANCELLED || idleReason === reasons.ERROR;
}

function notify(method, ...args) {
    if (dotNetRef) dotNetRef.invokeMethodAsync(method, ...args);
}

function logError(error) {
    console.error('Cast command failed:', error);
}
