let players = {};

// Match AndroidExoHlsTuning: VHS disables subtitle tracks on the first segment error.
// Server returns 503 while ffmpeg extracts the sidecar VTT; retry before VHS sees it.
// 500 ms, 1 s, 2 s, 4 s, then 8 s per attempt: 80 attempts cover about ten minutes of 503,
// the same bound as SubtitleVttRetryPolicy on the native clients (a large remux extraction).
const K7_VTT_503_MAX_ATTEMPTS = 80;
const K7_VTT_503_MAX_BACKOFF_MS = 15_000;

function isVttSubtitleUrl(uri) {
    if (!uri || typeof uri !== 'string')
        return false;

    // Segment cues (.../segments/N.vtt) and any other sidecar VTT URL.
    if (/\.vtt(\?|#|$)/i.test(uri))
        return true;

    return /\/hls-stream\/subtitles\/\d+\/segments\//i.test(uri);
}

function vtt503RetryDelayMs(attemptOneBased) {
    const exponent = Math.min(Math.max(attemptOneBased, 1) - 1, 4);
    return Math.min(500 * (1 << exponent), K7_VTT_503_MAX_BACKOFF_MS);
}

function getXhrStatusCode(err, response) {
    if (response) {
        if (typeof response.statusCode === 'number')
            return response.statusCode;

        if (typeof response.status === 'number')
            return response.status;

        if (response.rawRequest && typeof response.rawRequest.status === 'number')
            return response.rawRequest.status;
    }

    if (err && typeof err.statusCode === 'number')
        return err.statusCode;

    return 0;
}

// Native XHR patch: VHS / @videojs/xhr often bypass module wrappers. Retry 503 on
// .vtt before onload / onreadystatechange see the failure (so VHS does not disable).
function installNativeXhrVtt503Retry() {
    if (typeof XMLHttpRequest === 'undefined')
        return false;

    if (XMLHttpRequest.prototype.__k7Vtt503Patched)
        return true;

    XMLHttpRequest.prototype.__k7Vtt503Patched = true;

    const nativeOpen = XMLHttpRequest.prototype.open;
    const nativeSend = XMLHttpRequest.prototype.send;
    const nativeSetRequestHeader = XMLHttpRequest.prototype.setRequestHeader;

    // Windows MAUI replaces K7._xhrSend so hls.js XHR hits the C# stream bridge.
    // The VTT retry calls these delegates, not the originals captured here.
    window.K7 = window.K7 || {};
    K7._xhrOpen = nativeOpen;
    K7._xhrSetRequestHeader = nativeSetRequestHeader;
    if (!K7._xhrSend || !K7._xhrSend.__k7WindowsStreamBridge) {
        K7._xhrSend = function (xhr, body) {
            return nativeSend.call(xhr, body);
        };
    }

    XMLHttpRequest.prototype.open = function (method, url, async, user, password) {
        this.__k7Method = method;
        this.__k7Url = url == null ? '' : String(url);
        this.__k7Async = async !== false;
        this.__k7User = user;
        this.__k7Password = password;
        this.__k7Headers = [];
        this.__k7VttHooked = false;
        return K7._xhrOpen.apply(this, arguments);
    };

    XMLHttpRequest.prototype.setRequestHeader = function (name, value) {
        if (this.__k7Headers)
            this.__k7Headers.push([name, value]);

        return K7._xhrSetRequestHeader.apply(this, arguments);
    };

    XMLHttpRequest.prototype.send = function (body) {
        const xhr = this;
        const segmentUrl = xhr.__k7Url || '';
        if (/\/hls-stream\/video\/[^/]+\/segments\//i.test(segmentUrl)) {
            const started = k7NowMs();
            xhr.addEventListener('progress', function (ev) {
                if (!ev.loaded)
                    return;

                if (!xhr.__k7FirstByteAt)
                    xhr.__k7FirstByteAt = k7NowMs();

                if (ev.loaded < 32768 || k7NowMs() - xhr.__k7FirstByteAt < 250)
                    return;

                if (xhr.__k7AbrProgressAt && k7NowMs() - xhr.__k7AbrProgressAt < 400)
                    return;

                xhr.__k7AbrProgressAt = k7NowMs();
                noteHlsVideoSegment(segmentUrl, xhr.__k7FirstByteAt, null, {
                    statusCode: 200,
                    headers: '',
                    body: { byteLength: ev.loaded }
                }, true);
            });
            xhr.addEventListener('loadend', function () {
                noteHlsVideoSegment(segmentUrl, started, null, {
                    statusCode: xhr.status,
                    headers: typeof xhr.getAllResponseHeaders === 'function' ? xhr.getAllResponseHeaders() : '',
                    body: xhr.response
                }, false);
            });
        }

        if (!isVttSubtitleUrl(xhr.__k7Url) || xhr.__k7VttHooked)
            return K7._xhrSend(xhr, body);

        xhr.__k7VttHooked = true;
        xhr.__k7VttAttempt = 0;
        xhr.__k7VttBody = body;

        const userOnLoad = xhr.onload;
        const userOnError = xhr.onerror;
        const userOnReady = xhr.onreadystatechange;
        const userOnLoadEnd = xhr.onloadend;
        const userOnTimeout = xhr.ontimeout;

        const clearUserHandlers = function () {
            xhr.onload = null;
            xhr.onerror = null;
            xhr.onreadystatechange = null;
            xhr.onloadend = null;
            xhr.ontimeout = null;
        };

        const finishWithUserHandlers = function () {
            xhr.onload = userOnLoad;
            xhr.onerror = userOnError;
            xhr.onreadystatechange = userOnReady;
            xhr.onloadend = userOnLoadEnd;
            xhr.ontimeout = userOnTimeout;

            // Prefer onreadystatechange (video.js sets it and schedules the real callback).
            if (typeof userOnReady === 'function')
                userOnReady.call(xhr);
            else if (xhr.status >= 200 && xhr.status < 300 && typeof userOnLoad === 'function')
                userOnLoad.call(xhr);
            else if (typeof userOnError === 'function')
                userOnError.call(xhr);

            if (typeof userOnLoadEnd === 'function')
                userOnLoadEnd.call(xhr);
        };

        const armHandlers = function () {
            clearUserHandlers();
            xhr.onreadystatechange = function () {
                if (xhr.readyState !== 4)
                    return;

                xhr.__k7VttAttempt += 1;
                if (xhr.status === 503 && xhr.__k7VttAttempt < K7_VTT_503_MAX_ATTEMPTS) {
                    const delay = vtt503RetryDelayMs(xhr.__k7VttAttempt);
                    setTimeout(function () {
                        try {
                            K7._xhrOpen.call(
                                xhr,
                                xhr.__k7Method,
                                xhr.__k7Url,
                                xhr.__k7Async,
                                xhr.__k7User,
                                xhr.__k7Password);
                            const headers = xhr.__k7Headers || [];
                            for (let i = 0; i < headers.length; i++)
                                K7._xhrSetRequestHeader.call(xhr, headers[i][0], headers[i][1]);

                            armHandlers();
                            K7._xhrSend(xhr, xhr.__k7VttBody);
                        }
                        catch (e) {
                            finishWithUserHandlers();
                        }
                    }, delay);
                    return;
                }

                finishWithUserHandlers();
            };
        };

        armHandlers();
        return K7._xhrSend(xhr, body);
    };

    return true;
}

function wrapXhrForVtt503Retry(originalXhr) {
    const wrappedXhr = function (options, callback) {
        const uri = options && (options.uri || options.url);
        if (!isVttSubtitleUrl(uri) || typeof callback !== 'function') {
            if (typeof callback !== 'function')
                return originalXhr(options, callback);

            const started = k7NowMs();
            return originalXhr(options, function (err, response) {
                noteHlsVideoSegment(uri, started, err, response);
                callback(err, response);
            });
        }

        let attempt = 0;
        let aborted = false;
        let pendingTimer = null;
        let activeRequest = null;

        const request = {
            abort: function () {
                aborted = true;
                if (pendingTimer !== null) {
                    clearTimeout(pendingTimer);
                    pendingTimer = null;
                }
                if (activeRequest && typeof activeRequest.abort === 'function')
                    activeRequest.abort();
            }
        };

        const tryRequest = function () {
            if (aborted)
                return;

            attempt += 1;
            activeRequest = originalXhr(options, function (err, response) {
                activeRequest = null;
                if (aborted)
                    return;

                const status = getXhrStatusCode(err, response);
                if (status === 503 && attempt < K7_VTT_503_MAX_ATTEMPTS) {
                    pendingTimer = setTimeout(function () {
                        pendingTimer = null;
                        tryRequest();
                    }, vtt503RetryDelayMs(attempt));
                    return;
                }

                callback(err, response);
            });

            if (activeRequest && typeof activeRequest.abort === 'function') {
                const innerAbort = activeRequest.abort.bind(activeRequest);
                request.abort = function () {
                    aborted = true;
                    if (pendingTimer !== null) {
                        clearTimeout(pendingTimer);
                        pendingTimer = null;
                    }
                    innerAbort();
                };
            }
        };

        tryRequest();
        return request;
    };

    Object.keys(originalXhr).forEach(function (key) {
        if (key === 'original')
            return;

        const value = originalXhr[key];
        wrappedXhr[key] = typeof value === 'function' ? value.bind(originalXhr) : value;
    });

    wrappedXhr.__k7Vtt503Retry = true;
    return wrappedXhr;
}

function ensureVtt503RetryXhr() {
    installNativeXhrVtt503Retry();

    if (!window.videojs || !videojs.xhr)
        return false;

    // VHS picks (!0 === Vhs.xhr.original ? videojs : Vhs).xhr.
    // Only wrap videojs.xhr. Wrapping Vhs.xhr and forcing original=false makes the
    // default Vhs xhr factory re-enter itself (no retries, request dies).
    if (!videojs.xhr.__k7Vtt503Retry)
        videojs.xhr = wrapXhrForVtt503Retry(videojs.xhr);

    const vhs = videojs.Vhs || videojs.VHS;
    if (vhs && vhs.xhr)
        vhs.xhr.original = true;

    return true;
}

window.K7 = window.K7 || {};
K7.ensureVtt503RetryXhr = ensureVtt503RetryXhr;

// Native patch installs immediately (before video.js). Module wrap when available.
installNativeXhrVtt503Retry();
ensureVtt503RetryXhr();

// Optional Windows MAUI stream bridge hooks (defined by MAUI wwwroot/js/windowsStreamFetch.js).
// VTT 503 retry must stay outermost so bridge 503 responses are retried.
function ensurePlatformStreamBridge() {
    if (window.K7 && typeof K7.ensureWindowsStreamBridge === 'function')
        K7.ensureWindowsStreamBridge();
    ensureVtt503RetryXhr();
}

function notifyPlatformVideoJsPlayerCreated(player, id) {
    if (window.K7 && typeof K7.onVideoJsPlayerCreated === 'function')
        K7.onVideoJsPlayerCreated(player, id);
    ensureVtt503RetryXhr();
}

function normalizeHlsMimeType(type) {
    if (!type || type.indexOf('mpegurl') !== -1)
        return 'application/x-mpegURL';

    return type;
}

function getPlayerBufferedEnd(player) {
    try {
        const buffered = player?.buffered?.();
        if (buffered && buffered.length > 0)
            return buffered.end(buffered.length - 1);
    } catch (e) {
    }

    return 0;
}

function ensurePlaybackStarted(player, id) {
    if (!player || typeof player.paused !== 'function')
        return;

    if (!player.paused())
        return;

    const bufferedEnd = getPlayerBufferedEnd(player);
    if (!(bufferedEnd > 0) && player.readyState() < 2)
        return;

    var promise = player.play();
    if (promise !== undefined) {
        promise.catch(function () {
        });
    }
}

// WebKitGTK's user agent ends in "Version/x Safari/605.1.15", so Video.js reports
// browser.IS_ANY_SAFARI (and, with touch events present, IS_IPAD / IS_IOS). VHS then attaches
// MSE the Safari way: two <source> children (the MediaSource blob URL, then the manifest as
// Safari's native-HLS fallback) instead of video.src = blob. Inside the Flatpak runtime that
// left the element on the manifest in NETWORK_NO_SOURCE with no MediaError and no request
// (endless spinner). Hand VHS a browser table without the Safari / iOS flags so it takes the
// video.src path like Chromium, Firefox and WebView2 (videojs.browser is a frozen module
// namespace: the object is replaced, its keys cannot be).
function applyLinuxGtkVideoJsQuirks() {
    if (!window.K7_LINUX_GTK || !window.videojs || !videojs.browser || videojs.browser.__k7LinuxGtk)
        return;

    var patched = {};
    Object.keys(videojs.browser).forEach(function (key) {
        patched[key] = videojs.browser[key];
    });
    patched.IS_SAFARI = false;
    patched.IS_ANY_SAFARI = false;
    patched.IS_IPAD = false;
    patched.IS_IOS = false;
    patched.__k7LinuxGtk = true;
    videojs.browser = patched;
}

function k7IsHlsSource(type, src) {
    if (type && String(type).toLowerCase().indexOf('mpegurl') !== -1)
        return true;

    if (!src)
        return false;

    return src.indexOf('.m3u8') !== -1 || src.indexOf('/hls-stream/') !== -1;
}

function k7WhenVideoJsDefined(name) {
    if (typeof customElements !== 'undefined' && customElements.get(name))
        return Promise.resolve();

    return new Promise(function (resolve, reject) {
        const timer = setTimeout(function () {
            reject(new Error('Video.js 10 element not registered: ' + name));
        }, 8000);
        customElements.whenDefined(name).then(function () {
            clearTimeout(timer);
            resolve();
        }, function (err) {
            clearTimeout(timer);
            reject(err);
        });
    });
}

function k7EnsureVideoJsElements() {
    return Promise.all([
        k7WhenVideoJsDefined('video-player'),
        k7WhenVideoJsDefined('media-container'),
        k7WhenVideoJsDefined('hlsjs-video')
    ]);
}

// hlsjs-video defaults autoStartLoad to false and starts on play when preload is none.
// Call startLoad as well so a play() that raced element attach still fetches the master.
function k7HlsStartAt(player) {
    const pos = player && player._k7StartAt;
    return typeof pos === 'number' && pos > 0.5 ? pos : -1;
}

function k7NoteResumeReached(player) {
    const target = k7HlsStartAt(player);
    if (target < 0)
        return;

    if (Math.abs((player.currentTime() || 0) - target) < 2)
        player._k7StartAt = null;
}

// hls.js only honours #EXT-X-START when startPosition is still -1. Its default is 0,
// which ignores the resume tag and plays from the beginning. Pass the offset to startLoad
// before the media playlist is parsed.
function k7KickHlsLoad(media, player) {
    if (!media || String(media.tagName).toLowerCase() !== 'hlsjs-video')
        return;

    const kick = function () {
        const engine = media.engine;
        if (!engine || typeof engine.startLoad !== 'function')
            return;

        const pos = k7HlsStartAt(player);
        // A startLoad issued before levels exist drops the argument. The manifest
        // autostart then reads config.startPosition. -1 lets #EXT-X-START apply.
        if (engine.config)
            engine.config.startPosition = pos;
        engine.startLoad(pos);
    };

    if (media.engine)
        kick();
    else
        media.addEventListener('loadstart', kick, { once: true });
}

function k7AssignMediaSource(media, src, type, player) {
    if (!media)
        return;

    media.preload = 'none';
    if (k7IsHlsSource(type, src)) {
        media.source = {
            src: src,
            type: 'application/vnd.apple.mpegurl',
            preferPlayback: 'mse'
        };
        k7TuneHls(media);
        // After loadSource: it calls stopLoad, which would drop a start issued earlier.
        k7KickHlsLoad(media, player);
        return;
    }

    media.src = src;
}

function k7MountPlayerMedia(player, src, type) {
    const hls = k7IsHlsSource(type, src);
    const tag = hls ? 'hlsjs-video' : 'video';
    const current = player.media;
    if (current && String(current.tagName).toLowerCase() === tag) {
        k7AssignMediaSource(current, src, type, player);
        k7ApplyAspect(player);
        return;
    }

    if (current && current.parentNode)
        current.parentNode.removeChild(current);

    const media = document.createElement(tag);
    media.setAttribute('playsinline', '');
    media.preload = 'none';
    media.className = 'k7-media vjs-tech';
    player._container.appendChild(media);
    player.media = media;
    player._bindListeners(media);
    const cueVideo = k7VisibleVideo(media);
    if (cueVideo && cueVideo !== media && !player._k7CueClock) {
        player._k7CueClock = true;
        cueVideo.addEventListener('timeupdate', function () {
            k7RenderCueOverlay(player);
        });
    }
    if (typeof player._volume === 'number')
        media.volume = player._volume;
    media.muted = !!player._muted;
    if (typeof player._rate === 'number')
        media.playbackRate = player._rate;
    k7AssignMediaSource(media, src, type, player);
    k7ApplyAspect(player);
}

function k7HostPaintsCuesOutsideVideoJs() {
    // Windows MAUI draws the same VTT in an XAML popup. This overlay would stack a second copy.
    // Linux keeps this overlay and skips the GTK label.
    const root = document.documentElement;
    return !!(root && root.classList.contains('platform-maui') && !window.K7_LINUX_GTK);
}

function k7RenderCueOverlay(player) {
    const root = player && player._cues;
    if (!root)
        return;

    if (k7HostPaintsCuesOutsideVideoJs()) {
        if (root._k7Text) {
            root._k7Text = '';
            root.textContent = '';
        }
        return;
    }

    const tracks = player.textTracks && player.textTracks();
    const lines = [];
    if (tracks) {
        for (let i = 0; i < tracks.length; i++) {
            const track = tracks[i];
            if (!track || track.mode === 'disabled' || !isSelectableTextTrack(track) || !track.activeCues)
                continue;

            for (let c = 0; c < track.activeCues.length; c++) {
                const text = track.activeCues[c] && track.activeCues[c].text;
                if (text)
                    lines.push(text);
            }
        }
    }

    const next = lines.join('\n');
    if (root._k7Text === next)
        return;

    root._k7Text = next;
    root.textContent = '';
    lines.forEach(function (line) {
        const cue = document.createElement('div');
        cue.className = 'vjs-text-track-cue';
        const inner = document.createElement('span');
        inner.textContent = line;
        cue.appendChild(inner);
        root.appendChild(cue);
    });
}

function k7CreateVideoJsPlayer(anchorVideo) {
    const host = document.createElement('video-player');
    host.className = 'k7-video-player video-js';
    const container = document.createElement('media-container');
    container.className = 'k7-media-container';
    const cues = document.createElement('div');
    cues.className = 'k7-text-track-display vjs-text-track-display';
    host.appendChild(container);
    host.appendChild(cues);

    if (anchorVideo && anchorVideo.parentNode)
        anchorVideo.parentNode.insertBefore(host, anchorVideo);
    if (anchorVideo && anchorVideo.style)
        anchorVideo.style.display = 'none';

    const player = {
        media: null,
        _host: host,
        _container: container,
        _cues: cues,
        _anchor: anchorVideo,
        _disposed: false,
        _listeners: [],
        _remote: [],
        _volume: 1,
        _muted: false,
        _rate: 1,
        _bindListeners: function (media) {
            if (!media)
                return;

            this._listeners.forEach(function (item) {
                if (item.done || item.media === media)
                    return;

                const target = item.event === 'texttrackchange' ? media.textTracks : media;
                const type = item.event === 'texttrackchange' ? 'change' : item.event;
                if (!target || typeof target.addEventListener !== 'function')
                    return;

                const wrapped = function (event) {
                    if (item.once)
                        item.done = true;
                    item.fn(event);
                };
                target.addEventListener(type, wrapped, { once: item.once });
                item.media = media;
            });
        },
        on: function (event, fn) {
            const item = { event: event, fn: fn, once: false, media: null, done: false };
            this._listeners.push(item);
            this._bindListeners(this.media);
        },
        one: function (event, fn) {
            const item = { event: event, fn: fn, once: true, media: null, done: false };
            this._listeners.push(item);
            this._bindListeners(this.media);
        },
        ready: function (fn) {
            if (this.media && this.media.isConnected)
                queueMicrotask(fn);
            else
                this.one('loadstart', fn);
        },
        el: function () {
            return this._disposed ? null : this._host;
        },
        isDisposed: function () {
            return this._disposed;
        },
        tech: function () {
            return this.media && this.media.isConnected ? this.media : null;
        },
        dispose: function () {
            this._disposed = true;
            try {
                if (this.media)
                    this.media.pause();
            } catch (e) {
            }
            try {
                if (this.media && typeof this.media.destroy === 'function')
                    this.media.destroy();
            } catch (e2) {
            }
            if (this._host && this._host.parentNode)
                this._host.parentNode.removeChild(this._host);
            this.media = null;
            this._host = null;
        },
        play: function () {
            if (!this.media)
                return undefined;

            k7KickHlsLoad(this.media, this);
            return this.media.play();
        },
        pause: function () {
            if (this.media)
                this.media.pause();
        },
        paused: function () {
            return !this.media || this.media.paused;
        },
        readyState: function () {
            return this.media ? this.media.readyState : 0;
        },
        seeking: function () {
            return !!(this.media && this.media.seeking);
        },
        buffered: function () {
            return this.media ? this.media.buffered : null;
        },
        duration: function () {
            return this.media ? this.media.duration : 0;
        },
        currentTime: function (value) {
            if (!this.media)
                return 0;
            if (arguments.length > 0)
                this.media.currentTime = value;
            return this.media.currentTime;
        },
        volume: function (value) {
            if (arguments.length > 0) {
                this._volume = value;
                if (this.media)
                    this.media.volume = value;
            }
            return this.media ? this.media.volume : this._volume;
        },
        muted: function (value) {
            if (arguments.length > 0) {
                this._muted = !!value;
                if (this.media)
                    this.media.muted = this._muted;
            }
            return this.media ? this.media.muted : this._muted;
        },
        playbackRate: function (value) {
            if (arguments.length > 0) {
                this._rate = value;
                if (this.media)
                    this.media.playbackRate = value;
            }
            return this.media ? this.media.playbackRate : this._rate;
        },
        error: function (value) {
            if (arguments.length > 0)
                return null;

            const err = this.media && this.media.error;
            if (!err)
                return null;

            return { code: err.code || 0, message: err.message || '' };
        },
        src: function (source) {
            if (!source)
                return this.media ? (this.media.currentSrc || this.media.src || '') : '';

            const url = typeof source === 'string' ? source : source.src;
            const type = typeof source === 'string' ? '' : (source.type || '');
            k7MountPlayerMedia(this, url, type);
        },
        fill: function () {
        },
        audioTracks: function () {
            const video = k7VisibleVideo(this.media);
            return (video && video.audioTracks) || { length: 0 };
        },
        textTracks: function () {
            const video = k7VisibleVideo(this.media);
            return video ? video.textTracks : null;
        },
        remoteTextTracks: function () {
            return this._remote;
        },
        addRemoteTextTrack: function (opts) {
            const video = k7VisibleVideo(this.media);
            if (!video || typeof video.addTextTrack !== 'function')
                return null;

            const track = video.addTextTrack(
                (opts && opts.kind) || 'subtitles',
                (opts && opts.label) || '',
                (opts && (opts.srclang || opts.language)) || '');
            const id = opts && opts.id;
            if (id) {
                try {
                    track.id = id;
                } catch (e) {
                }
                if (!track.id) {
                    try {
                        Object.defineProperty(track, 'id', { value: id, configurable: true });
                    } catch (e2) {
                    }
                }
            }
            track.mode = (opts && opts.mode) || 'showing';
            this._remote.push(track);
            return { track: track };
        },
        removeRemoteTextTrack: function (trackOrHandle) {
            const track = trackOrHandle && (trackOrHandle.track || trackOrHandle);
            if (!track)
                return;

            track.mode = 'disabled';
            try {
                while (track.cues && track.cues.length > 0)
                    track.removeCue(track.cues[0]);
            } catch (e) {
            }
        }
    };

    player.on('timeupdate', function () {
        k7RenderCueOverlay(player);
    });
    player.on('cuechange', function () {
        k7RenderCueOverlay(player);
    });

    return player;
}

window.initVideoJs = async function (id, videoPlayer, videoContainer, options, dotNetRef) {
    ensurePlatformStreamBridge();
    applyLinuxGtkVideoJsQuirks();
    // The Blazor element reference can be stale after a native-player session blanked the
    // surfaces (MAUI hosts): fall back to the live <video> in the container.
    if (!videoPlayer || !videoPlayer.isConnected) {
        videoPlayer = (videoContainer && videoContainer.querySelector && videoContainer.querySelector('video'))
            || document.getElementById('video-player');
        if (!videoPlayer) {
            console.warn('initVideoJs: no <video> element available for', id);
            return;
        }
    }
    // If a player already exists for this id, dispose it first to avoid duplicate streams/listeners
    if (players[id]) {
        k7InvalidateSidecar(players[id]);
        try {
            players[id].dispose();
        } catch (e) {
            console.warn('Error disposing existing player before re-init', e);
        }
        delete players[id];
    }

    try {
        await k7EnsureVideoJsElements();
    } catch (e) {
        console.warn('initVideoJs: Video.js 10 failed to load', e);
        return;
    }

    const player = k7CreateVideoJsPlayer(videoPlayer);
    if (options && typeof options.volume === 'number')
        player.volume(options.volume);

    const otherEvents = [
        'beforepluginsetup', // Signals that a plugin is about to be set up on a player.
        'languagechange', // Fires when the player language change
        'playerresize', // Called when the player size has changed // Can be done in Blazor 
        'pluginsetup', // Signals that a plugin has just been set up on a player.


        'resize', // Fires when the video's intrinsic dimensions change
        'ratechange', // Fires when the playing speed of the audio/video is changed
        'texttrackchange', // Fires when the text track has been changed
        'textdata', // Fires when we get a textdata event from tech

    ];

    const genericPlayerEvents = [
        'stalled', // Fires when the browser is trying to get media data, but data is not available.
        'abort', // Fires when the loading of an audio/video is aborted.
        'dispose', // Called when the player is being disposed of.
        'emptied', // Fires when the current playlist is empty.
        'loadstart', // Fired when the user agent begins looking for media data
        'loadeddata', // Fires when the browser has loaded the current frame of the audio/video.

        'ready', // Triggered when a Component is ready.

        'play', // Triggered whenever a play event happens. Indicates that playback has started or resumed
        'pause', // Fired whenever the media has been paused
        'ended', // Fired when the end of the media resource is reached (currentTime == duration)

        'waiting', // A readyState change on the DOM element has caused playback to stop.
        'seeking', // Fired whenever the player is jumping to a new time
        'playing', // The media is no longer blocked from playback, and has started playing.

        'seeked', // Fired when the player has finished jumping to a new time
        'enterpictureinpicture', // This event fires when the player enters picture in picture mode
        'leavepictureinpicture', // This event fires when the player leaves picture in picture mode
        'canplay', // The media has a readyState of HAVE_FUTURE_DATA or greater.
        'canplaythrough', // The media has a readyState of HAVE_ENOUGH_DATA or greater. This means that the entire media file can be played without buffering.
    ];

    genericPlayerEvents.forEach(event => {
        player.on(event, () => {
            dotNetRef.invokeMethodAsync('OnGenericPlayerEvent', event)
                .catch((err) => console.error(`${methodName} not implemented in C#`, err));
        });
    });

    player.on('error', function () {
        dotNetRef.invokeMethodAsync('OnPlayerError', player.error()?.code ?? 0, player.error()?.message ?? '')
            .catch((error) => console.error('Error invoking OnPlayerError', error));
    });

    notifyPlatformVideoJsPlayerCreated(player, id);

    // Fires when the browser has loaded meta data for the audio/video.ed.
    player.on('loadedmetadata', function () {
        const duration = player.duration();
        dotNetRef.invokeMethodAsync('OnDurationChanged', duration)
            .catch((error) => console.error('Error invoking C# method', error));
    });

    // Remux seek keeps the same HLS source; VHS often drops EXT-X-MEDIA text tracks.
    player.on('seeked', function () {
        window.reapplyActiveSubtitleTrack(id);
    });

    // Fired when the current playback position has changed * During playback this is fired every 15-250 milliseconds, depending on the playback technology in use.
    player.on('timeupdate', function () {
        dotNetRef.invokeMethodAsync('OnTimeUpdated', player.currentTime())
            .catch((error) => console.error('Error invoking C# method', error));
    });

    // Fired while the user agent is downloading media data.
    player.on('progress', function () {
        const bufferedEnd = getPlayerBufferedEnd(player);
        dotNetRef.invokeMethodAsync('OnBufferedUpdated', bufferedEnd)
            .catch((error) => console.error('Error invoking C# method', error));
    });

    // Autoplay may be blocked until media is buffered; retry once media can play.
    player.on('canplay', function () {
        ensurePlaybackStarted(player, id);
    });

    player.on('loadeddata', function () {
        ensurePlaybackStarted(player, id);
    });

    // // Fires when the volume has been changed
    player.on('volumechange', function () {
        dotNetRef.invokeMethodAsync('OnVolumeChanged', player.volume(), player.muted())
            .catch(error => console.error('Error invoking OnVolumeChanged', error));
    });

    player.on('ratechange', () => {
        dotNetRef.invokeMethodAsync('OnPlaybackRateChanged', player.playbackRate())
            .catch(error => console.error('Error invoking OnVolumeChanged', error));
    });

    const onFullscreenChange = function () {
        dotNetRef.invokeMethodAsync('OnFullscreenChanged', document.fullscreenElement === videoContainer)
            .catch(error => console.error('Error invoking OnFullscreenChanged', error));
    };
    document.addEventListener('fullscreenchange', onFullscreenChange);
    // Every disposal path (disposeVideoJs, re-init, surface blanking) fires 'dispose': without
    // this, each past playback kept a document listener calling a released DotNetObjectReference.
    player.on('dispose', function () {
        document.removeEventListener('fullscreenchange', onFullscreenChange);
    });

    players[id] = player;
    k7AttachSubtitleStyleHooks(player);
    window.showVideoJs(id);
    return player;
}

window.pauseAllK7Video = function () {
    Object.keys(players || {}).forEach(function (id) {
        try { players[id].pause(); } catch (e) { }
    });
    document.querySelectorAll('video').forEach(function (video) {
        try { video.pause(); } catch (e2) { }
    });
};

window.playAllK7Video = function () {
    Object.keys(players || {}).forEach(function (id) {
        try { players[id].play(); } catch (e) { }
    });
};

window.blankK7VideoSurfaces = function () {
    Object.keys(players || {}).forEach(function (id) {
        try {
            window.disposeVideoJs(id);
        } catch (e0) { }
    });
    document.querySelectorAll('video').forEach(function (video) {
        try {
            video.pause();
            video.removeAttribute('src');
            video.removeAttribute('poster');
            while (video.firstChild)
                video.removeChild(video.firstChild);
            video.load();
        } catch (e3) { }
        video.style.display = 'none';
        video.style.visibility = 'hidden';
        video.style.opacity = '0';
        video.style.background = '#0d0907';
    });
    document.querySelectorAll('.video-container, .video-js, .vjs-error-display, .vjs-modal-dialog, .vjs-poster').forEach(function (node) {
        if (!node || !node.style)
            return;
        node.style.display = 'none';
        node.style.visibility = 'hidden';
        node.style.opacity = '0';
        node.style.background = '#0d0907';
    });
};

// Lightweight diagnostics sink shared with Blazor (k7PlayerLog). Off unless
// window.K7_PLAYER_DEBUG = true in the console.
window.k7PlayerLog = function (event, detail) {
    if (window.K7_PLAYER_DEBUG !== true)
        return;
    if (detail === undefined)
        console.log('[K7:player]', event);
    else
        console.log('[K7:player]', event, detail);
};

function k7ShowVideoNode(node) {
    if (!node || !node.style)
        return;

    node.style.display = '';
    node.style.visibility = '';
    node.style.opacity = '';
    node.style.background = '';
}

// Undo hideVideoJs on the same player (re-init / new source / play). hideVideoJs used
// to hide every .video-container on the page and nothing ever showed them again.
window.showVideoJs = function (id) {
    var player = players[id];
    try {
        if (player && player.el()) {
            k7ShowVideoNode(player.el());
            var container = player.el().closest && player.el().closest('.video-container');
            k7ShowVideoNode(container);
        }
    } catch (e) {
    }
};

// Hide only this player. Never call blankK7VideoSurfaces here: it dispose()s every
// Video.js instance, including the one a resume is about to use. Real teardown is
// disposeVideoJs once IsVisible is false.
window.hideVideoJs = function (id) {
    var player = players[id];
    var hideNode = function (node) {
        if (!node || !node.style)
            return;
        node.style.display = 'none';
        node.style.visibility = 'hidden';
        node.style.opacity = '0';
        node.style.background = '#0d0907';
    };
    try {
        if (player) {
            try { player.error(null); } catch (e) { }
            try { player.pause(); } catch (e2) { }
            hideNode(player.el());
            var container = player.el() && player.el().closest && player.el().closest('.video-container');
            hideNode(container);
        }
    } catch (e3) {
    }
};

window.disposeVideoJs = function (id) {
    const player = players[id];
    if (player) {
        // An in-flight sidecar VTT fetch must not land on a disposed player.
        k7InvalidateSidecar(player);
        window.k7PgsStop(id);
        try {
            // Clear the default "media could not be loaded" poster before dispose.
            // A late error after close otherwise stays painted on the WebView.
            try {
                player.error(null);
            } catch (clearErr) {
            }
            var el = player.el();
            if (el) {
                el.style.display = 'none';
                el.querySelectorAll('.vjs-error-display, .vjs-modal-dialog, .vjs-poster').forEach(function (node) {
                    node.style.display = 'none';
                });
            }
            player.dispose();
        } catch (e) {
            console.warn('Error disposing Video.js player', e);
        }
        delete players[id];
    }
}

window.play = function (id) {
    const player = players[id];
    if (player) {
        window.showVideoJs(id);
        player.ready(function () {
            var promise = player.play();
            if (promise !== undefined) {
                promise.catch(function (error) {
                    console.warn('Auto-play was prevented', error);
                });
            }
        });
    }
}

window.pause = function (id) {
    players[id]?.pause();
}

window.stop = function (id) {
    players[id]?.pause();
}

window.changeSource = function (id, src, type, subtitleSlug) {
    ensurePlatformStreamBridge();
    const player = players[id];
    if (player) {
        const normalizedType = normalizeHlsMimeType(type);
        const savedRate = player.playbackRate() || 1;
        window.showVideoJs(id);
        player._k7StartAt = null;
        player.src({ src: src, type: normalizedType });
        player.ready(function () {
            if (savedRate && Math.abs(savedRate - 1) > 0.01)
                player.playbackRate(savedRate);
            var promise = player.play();
            if (promise !== undefined) {
                promise.catch(function (error) {
                    console.warn('Auto-play was prevented after changing source', error);
                });
            }
        });
        // Sidecar path (C# passes null): do not disable tracks here. loadSidecar /
        // loadedmetadata re-apply owns text subs. HLS-only slug still waits for VHS.
        if (subtitleSlug)
            window.switchSubtitleTrackWhenReady(id, subtitleSlug);
    }
}

window.changeSourceAndSeek = function (id, src, type, seekTime, subtitleSlug) {
    ensurePlatformStreamBridge();
    const player = players[id];
    if (!player) return;

    const normalizedType = normalizeHlsMimeType(type);

    // The server emits #EXT-X-START:TIME-OFFSET=<resume> on the media playlists when the
    // URL carries startSeconds. Video.js VHS honours it itself: setupFirstPlay() calls
    // setCurrentTime(TIME-OFFSET) on the first play() and only then starts loading
    // segments. Seeking here as well produced two or three back-to-back seeks on the
    // same MSE (ours, then VHS, then a correction), and Firefox never completed the
    // last one (seeking stuck with readyState HAVE_METADATA while data was buffered).
    // Own seek only when the playlist cannot anchor the position (no startSeconds).
    const playlistAnchorsStart = /[?&]startSeconds=/.test(src);
    player._k7StartAt = seekTime > 0.5 ? seekTime : null;
    if (!player._k7ResumeWatch) {
        player._k7ResumeWatch = true;
        player.on('timeupdate', function () { k7NoteResumeReached(player); });
    }
    window.showVideoJs(id);
    const savedRate = player.playbackRate() || 1;

    let seekApplied = false;
    const applySeekAndPlay = function () {
        if (seekApplied) return;
        seekApplied = true;
        if (!playlistAnchorsStart && Math.abs(player.currentTime() - seekTime) > 0.5)
            player.currentTime(seekTime);

        if (savedRate && Math.abs(savedRate - 1) > 0.01)
            player.playbackRate(savedRate);

        var promise = player.play();
        if (promise !== undefined) {
            promise.catch(function (error) {
                console.warn('Auto-play was prevented after seek', error);
            });
        }
        if (subtitleSlug)
            window.switchSubtitleTrackWhenReady(id, subtitleSlug);
        k7NoteResumeReached(player);
    };

    player.one('loadedmetadata', applySeekAndPlay);
    // Safety net for techs that ignore #EXT-X-START: correct once real media arrived,
    // never while a seek is still in flight (a second seek aborts the VHS fetch).
    player.one('loadeddata', function () {
        if (!seekApplied)
            applySeekAndPlay();
    });
    player.src({ src: src, type: normalizedType });

    // hlsjs-video applies the source on a microtask. play() before that fires
    // while no engine is listening, so the load never starts and the picture
    // stays black until a later Play click. ready() runs after that microtask.
    player.ready(function () {
        var kick = player.play();
        if (kick !== undefined) {
            kick.catch(function () {
            });
        }
    });
}

window.switchAudioTrack = function (id, trackName) {
    const player = players[id];
    if (!player) return false;

    if (k7SelectHlsAudio(player, trackName))
        return true;

    const audioTracks = player.audioTracks();
    if (!audioTracks || !audioTracks.length) return false;

    let targetIndex = -1;
    if (typeof trackName === 'string') {
        for (let i = 0; i < audioTracks.length; i++) {
            const label = audioTracks[i].label || '';
            const trackId = audioTracks[i].id != null ? String(audioTracks[i].id) : '';
            if (label === trackName || trackId.indexOf(trackName) !== -1) {
                targetIndex = i;
                break;
            }
        }

        if (targetIndex < 0 && trackName.indexOf('audio-') === 0) {
            const parsed = parseInt(trackName.slice(6), 10);
            if (!isNaN(parsed)) {
                for (let i = 0; i < audioTracks.length; i++) {
                    const trackId = audioTracks[i].id != null ? String(audioTracks[i].id) : '';
                    if (trackId === String(parsed) || trackId.endsWith('-' + parsed)) {
                        targetIndex = i;
                        break;
                    }
                }
                if (targetIndex < 0 && parsed >= 0 && parsed < audioTracks.length)
                    targetIndex = parsed;
            }
        }
    }

    if (targetIndex < 0) return false;

    for (let i = 0; i < audioTracks.length; i++)
        audioTracks[i].enabled = i === targetIndex;
    return true;
}

function isSelectableTextTrack(track) {
    if (!track)
        return false;

    const kind = track.kind;
    return kind === 'subtitles' || kind === 'captions';
}

function textTrackMatchesSlug(track, slug) {
    if (!track || !slug)
        return false;

    if (track.label === slug)
        return true;

    if (track.id && String(track.id).indexOf(slug) !== -1)
        return true;

    // Some VHS builds surface NAME in id / language only.
    if (track.language && track.language === slug)
        return true;

    return false;
}

window.switchSubtitleTrack = function (id, slug) {
    const player = players[id];
    if (!player) return false;

    // Remember selection so seek / track resets can re-apply.
    player._k7ActiveSubtitleSlug = slug || null;

    k7ShowSubtitleTrack(player, slug || null);
    if (!slug) {
        k7SelectHlsSubtitle(player, null);
        k7RenderCueOverlay(player);
        return true;
    }

    const selected = k7SelectHlsSubtitle(player, slug) || k7SubtitleTrackVisible(player, slug);
    k7RenderCueOverlay(player);
    return selected;
}

function isActiveSubtitleShowing(player, slug) {
    if (!player || !slug)
        return false;

    const textTracks = player.textTracks && player.textTracks();
    if (!textTracks)
        return false;

    for (let i = 0; i < textTracks.length; i++) {
        if (!isSelectableTextTrack(textTracks[i]))
            continue;

        if (textTrackMatchesSlug(textTracks[i], slug)
            && (textTracks[i].mode === 'showing' || textTracks[i].mode === 'hidden'))
            return true;
    }

    return false;
}

// VHS often disables EXT-X-MEDIA subs after seek / segment errors. Re-bind the
// last selected slug when the track is no longer showing.
window.reapplyActiveSubtitleTrack = function (id) {
    const player = players[id];
    if (!player)
        return;

    // Sidecar VTT (Web / Windows Video.js): keep the existing cue set after seek.
    // Re-injecting without remove stacked duplicate tracks and looked like an offset.
    const pending = player._k7PendingSidecar;
    if (pending && pending.vttUrl && pending.slug) {
        if (!k7SidecarPlayerIsLive(player, id))
            return;
        if (k7EnsureSidecarTrackShowing(player, pending.slug))
            return;
        k7RemoveSidecarRemoteTracks(player);
        k7FetchAndInjectSidecarVtt(
            player,
            id,
            pending.vttUrl,
            pending.slug,
            player._k7SidecarLoadToken).catch(function () {});
        return;
    }

    const slug = player._k7ActiveSubtitleSlug;
    if (!slug)
        return;

    if (isActiveSubtitleShowing(player, slug))
        return;

    window.switchSubtitleTrackWhenReady(id, slug);
}

function k7RemoveSidecarRemoteTracks(player) {
    if (!player)
        return;
    try {
        const remoteTracks = player.remoteTextTracks && player.remoteTextTracks();
        if (!remoteTracks)
            return;
        for (let i = remoteTracks.length - 1; i >= 0; i--) {
            const track = remoteTracks[i];
            if (track && track.id && String(track.id).indexOf('k7-sidecar-') === 0)
                player.removeRemoteTextTrack(track);
        }
    } catch (e) {
    }
}

function k7EnsureSidecarTrackShowing(player, slug) {
    if (!player || !slug)
        return false;

    const sidecarId = 'k7-sidecar-' + slug;
    const textTracks = player.textTracks && player.textTracks();
    if (!textTracks)
        return false;

    let match = null;
    for (let i = 0; i < textTracks.length; i++) {
        const track = textTracks[i];
        if (!track || track.id !== sidecarId)
            continue;
        if (track.cues && track.cues.length > 0) {
            match = track;
            break;
        }
    }

    if (!match)
        return false;

    for (let i = 0; i < textTracks.length; i++) {
        if (!isSelectableTextTrack(textTracks[i]))
            continue;
        textTracks[i].mode = textTracks[i] === match ? 'hidden' : 'disabled';
    }

    return true;
}

// VHS registers EXT-X-MEDIA text tracks asynchronously; retry until the slug appears.
window.switchSubtitleTrackWhenReady = function (id, slug, maxAttempts) {
    const player = players[id];
    if (!player)
        return;

    player._k7ActiveSubtitleSlug = slug || null;

    if (player._k7SubtitleReadyToken)
        player._k7SubtitleReadyToken += 1;
    else
        player._k7SubtitleReadyToken = 1;

    const token = player._k7SubtitleReadyToken;
    const attempts = typeof maxAttempts === 'number' ? maxAttempts : 40;

    if (!slug) {
        window.switchSubtitleTrack(id, null);
        return;
    }

    const tracks = player.textTracks && player.textTracks();
    let onAddTrack = null;
    const cleanup = function () {
        if (onAddTrack && tracks && typeof tracks.removeEventListener === 'function')
            tracks.removeEventListener('addtrack', onAddTrack);
        onAddTrack = null;
    };

    const trySwitch = function (attempt) {
        if (player._k7SubtitleReadyToken !== token)
            return;

        if (window.switchSubtitleTrack(id, slug)) {
            cleanup();
            return;
        }

        if (attempt >= attempts) {
            cleanup();
            return;
        }

        setTimeout(function () {
            trySwitch(attempt + 1);
        }, 250);
    };

    if (tracks && typeof tracks.addEventListener === 'function') {
        onAddTrack = function () {
            if (player._k7SubtitleReadyToken !== token)
                return;

            if (window.switchSubtitleTrack(id, slug))
                cleanup();
        };
        tracks.addEventListener('addtrack', onAddTrack);
    }

    trySwitch(0);
}

// Mirror of WebVttCueParser.cs - inject cues without a second Video.js XHR.
// blob: + addRemoteTextTrack fails when the media element uses credentials
// (ProgressEvent statusCode 0). preloadTextTracks only delays load, it does not fix that.
function k7ParseVttTimestamp(timestamp) {
    const parts = String(timestamp || '').trim().split(':');
    try {
        if (parts.length === 3)
            return parseFloat(parts[0]) * 3600 + parseFloat(parts[1]) * 60 + parseFloat(parts[2]);
        if (parts.length === 2)
            return parseFloat(parts[0]) * 60 + parseFloat(parts[1]);
    } catch (e) {
    }
    return 0;
}

function k7StripVttCueMarkup(line) {
    let out = '';
    let inTag = false;
    for (let i = 0; i < line.length; i++) {
        const c = line[i];
        if (c === '<') {
            inTag = true;
            continue;
        }
        if (c === '>') {
            inTag = false;
            continue;
        }
        if (!inTag)
            out += c;
    }
    return out
        .replace(/&nbsp;/gi, ' ')
        .replace(/&amp;/gi, '&')
        .replace(/&lt;/gi, '<')
        .replace(/&gt;/gi, '>')
        .trim();
}

function k7ParseWebVttCues(vtt) {
    if (!vtt || typeof vtt !== 'string')
        return [];

    const lines = vtt.replace(/\r\n/g, '\n').replace(/\r/g, '\n').split('\n');
    const cues = [];
    let i = 0;

    while (i < lines.length) {
        if (lines[i].indexOf('-->') !== -1)
            break;
        i++;
    }

    while (i < lines.length) {
        const line = lines[i].trim();
        if (line.indexOf('-->') === -1) {
            i++;
            continue;
        }

        const parts = line.split('-->');
        if (parts.length < 2) {
            i++;
            continue;
        }

        let endPart = parts[1].trim();
        const endSpace = endPart.indexOf(' ');
        if (endSpace > 0)
            endPart = endPart.slice(0, endSpace);

        const start = k7ParseVttTimestamp(parts[0]);
        const end = k7ParseVttTimestamp(endPart);
        i++;

        const textLines = [];
        while (i < lines.length && lines[i].trim().length > 0) {
            const text = k7StripVttCueMarkup(lines[i].replace(/\s+$/, ''));
            if (text.length > 0)
                textLines.push(text);
            i++;
        }

        const body = textLines.join('\n');
        if (end > start && body.length > 0)
            cues.push({ start: start, end: end, text: body });
    }

    return cues;
}

function k7NormalizeWebVttText(text) {
    if (typeof text !== 'string')
        return null;

    // Strip UTF-8 BOM if present.
    if (text.charCodeAt(0) === 0xfeff)
        text = text.slice(1);

    const trimmed = text.replace(/^\uFEFF/, '');
    if (trimmed.indexOf('#EXTM3U') === 0)
        return null;

    if (trimmed.indexOf('WEBVTT') === 0 || trimmed.toLowerCase().indexOf('webvtt') === 0)
        return trimmed;

    return null;
}

function k7InvalidateSidecar(player) {
    if (!player)
        return;
    player._k7SidecarLoadToken = (player._k7SidecarLoadToken || 0) + 1;
    player._k7PendingSidecar = null;
}

function k7SidecarPlayerIsLive(player, id) {
    if (!player || players[id] !== player)
        return false;
    try {
        if (typeof player.isDisposed === 'function' && player.isDisposed())
            return false;
        if (!player.el())
            return false;
        if (typeof player.tech === 'function'
            && !player.tech({ IWillNotUseThisInPlugins: true }))
            return false;
    } catch (e) {
        return false;
    }
    return true;
}

async function k7WaitForSidecarHost(player, id, loadToken) {
    for (let i = 0; i < 50; i++) {
        if (player._k7SidecarLoadToken !== loadToken)
            return false;
        if (k7SidecarPlayerIsLive(player, id) && player.readyState() >= 1)
            return true;
        await new Promise(function (resolve) { setTimeout(resolve, 50); });
    }
    return k7SidecarPlayerIsLive(player, id) && player.readyState() >= 1;
}

function k7EnsureSidecarSourceHook(player, id) {
    if (!player || player._k7SidecarSourceHooked)
        return;

    player._k7SidecarSourceHooked = true;
    // Quality / encode swaps call player.src(). Video.js drops auto remote text tracks
    // on source change - re-apply pending sidecar after the new master is ready.
    // Do not call loadSidecarSubtitleTrack here: that bumps the load token and
    // addRemoteTextTrack during loadTech_ throws (Invalid target for one).
    player.on('loadedmetadata', function () {
        const pending = player._k7PendingSidecar;
        if (!pending || !pending.slug || !pending.vttUrl)
            return;
        if (!k7SidecarPlayerIsLive(player, id))
            return;
        if (k7EnsureSidecarTrackShowing(player, pending.slug))
            return;
        k7RemoveSidecarRemoteTracks(player);
        k7FetchAndInjectSidecarVtt(
            player,
            id,
            pending.vttUrl,
            pending.slug,
            player._k7SidecarLoadToken).catch(function () {});
    });
}

// Windows MAUI HLS: VHS EXT-X-MEDIA subtitle playlists often never surface cues in WebView2.
// Load the full sidecar VTT (same endpoint as native Direct), then inject cues in-memory.
// Do not set track.src (blob or https): Video.js emulated tracks re-XHR and can fail
// (503 disable, or blob + withCredentials -> ProgressEvent status 0).
window.loadSidecarSubtitleTrack = async function (id, vttUrl, slug) {
    const player = players[id];
    if (!player)
        return false;

    ensurePlatformStreamBridge();
    k7EnsureSidecarSourceHook(player, id);

    const intendedSlug = slug || null;
    if (!intendedSlug || !vttUrl) {
        player._k7PendingSidecar = null;
        player._k7SidecarVttCache = null;
    } else {
        player._k7PendingSidecar = { vttUrl: vttUrl, slug: intendedSlug };
    }

    if (player._k7SidecarLoadToken)
        player._k7SidecarLoadToken += 1;
    else
        player._k7SidecarLoadToken = 1;
    const loadToken = player._k7SidecarLoadToken;

    try {
        k7RemoveSidecarRemoteTracks(player);
    } catch (e) {
    }

    // Prefer sidecar over HLS group tracks so we do not race two sources.
    window.switchSubtitleTrack(id, null);
    player._k7ActiveSubtitleSlug = intendedSlug;

    if (!intendedSlug || !vttUrl)
        return true;

    // Return before 503 retries so Blazor InvokeVoidAsync does not gate A/V play.
    k7FetchAndInjectSidecarVtt(player, id, vttUrl, intendedSlug, loadToken).catch(function () {});
    return true;
};

// Sidecar VTT polling, kept in step with SubtitleVttRetryPolicy (native clients): the
// server answers 503 while it extracts the track.
const K7_SIDECAR_FAST_ATTEMPTS = 15;
const K7_SIDECAR_FAST_DELAY_MS = 1000;
const K7_SIDECAR_SLOW_DELAY_MS = 3000;
const K7_SIDECAR_MAX_WAIT_MS = 10 * 60 * 1000;

// Same marker as SubtitleVttFormat.PartialNote: the body only holds the cues around the
// position sent with the request, the full track is still being extracted.
const K7_SIDECAR_PARTIAL_NOTE = 'NOTE k7-partial';
const K7_SIDECAR_PARTIAL_REFRESH_MS = 5000;
const K7_SIDECAR_MAX_REFRESH_FAILURES = 5;

function k7IsPartialSidecarVtt(text) {
    return typeof text === 'string' && text.slice(0, 64).indexOf(K7_SIDECAR_PARTIAL_NOTE) !== -1;
}

// The position lets the server answer with the cues around it before the whole track is
// extracted. Cue times stay on the media timeline either way.
function k7SidecarRequestUrl(player, vttUrl) {
    let position = 0;
    try {
        position = Number(player.currentTime()) || 0;
    } catch (e) {
    }
    if (!isFinite(position) || position < 0)
        position = 0;
    return vttUrl + (vttUrl.indexOf('?') === -1 ? '?' : '&') + 'position=' + position.toFixed(1);
}

function k7DecodeSidecarVttBody(body) {
    if (typeof body === 'string') {
        const normalized = k7NormalizeWebVttText(body);
        if (normalized)
            return normalized;
        // Bridge may return base64 for byte[]; decode if it does not look like WEBVTT.
        try {
            const binary = atob(body);
            return k7NormalizeWebVttText(new TextDecoder('utf-8').decode(
                Uint8Array.from(binary, function (c) { return c.charCodeAt(0); })));
        } catch (e) {
            return k7NormalizeWebVttText(body);
        }
    }

    if (body instanceof ArrayBuffer)
        return k7NormalizeWebVttText(new TextDecoder('utf-8').decode(new Uint8Array(body)));

    if (body instanceof Uint8Array)
        return k7NormalizeWebVttText(new TextDecoder('utf-8').decode(body));

    if (Array.isArray(body))
        return k7NormalizeWebVttText(new TextDecoder('utf-8').decode(new Uint8Array(body)));

    return null;
}

// Fetches the sidecar VTT, waiting through 503 (extraction in progress) for up to 10 minutes.
// Returns the WEBVTT text, or null on failure or when isStale() turns true.
async function k7FetchSidecarVttText(player, vttUrl, isStale) {
    const startedAt = Date.now();
    for (let attempt = 1; ; attempt++) {
        const requestUrl = k7SidecarRequestUrl(player, vttUrl);
        let status = 0;
        let body = null;

        if (window.K7 && K7._windowsStreamFetchRef) {
            const result = await K7._windowsStreamFetchRef.invokeMethodAsync(
                'FetchStreamAsync',
                requestUrl,
                null);
            if (result) {
                status = result.statusCode || 0;
                body = result.body;
            }
        } else {
            const response = await fetch(requestUrl, { credentials: 'include' });
            status = response.status;
            if (status >= 200 && status < 300)
                body = await response.text();
        }

        if (isStale())
            return null;

        if (status === 503) {
            if (Date.now() - startedAt >= K7_SIDECAR_MAX_WAIT_MS)
                return null;
            const delay = attempt <= K7_SIDECAR_FAST_ATTEMPTS
                ? K7_SIDECAR_FAST_DELAY_MS
                : K7_SIDECAR_SLOW_DELAY_MS;
            await new Promise(function (resolve) { setTimeout(resolve, delay); });
            if (isStale())
                return null;
            continue;
        }

        if (status < 200 || status >= 300 || body == null)
            return null;

        return k7DecodeSidecarVttBody(body);
    }
}

// Adds the cues the track does not hold yet. seen remembers what was added, so a refreshed
// partial VTT (which repeats the earlier cues) never stacks duplicates.
function k7AddSidecarCues(track, cues, seen) {
    const CueType = typeof VTTCue !== 'undefined'
        ? VTTCue
        : (typeof TextTrackCue !== 'undefined' ? TextTrackCue : null);
    if (!CueType) {
        console.warn('loadSidecarSubtitleTrack: VTTCue unavailable');
        return false;
    }

    for (let i = 0; i < cues.length; i++) {
        const key = cues[i].start + '|' + cues[i].end + '|' + cues[i].text;
        if (seen.has(key))
            continue;
        seen.add(key);
        try {
            track.addCue(new CueType(cues[i].start, cues[i].end, cues[i].text));
        } catch (cueErr) {
        }
    }

    return true;
}

// Creates the showing k7-sidecar-* track and fills it. Returns the track, or null.
async function k7InjectSidecarTrack(player, id, intendedSlug, loadToken, isStale, cues, seen) {
    if (!await k7WaitForSidecarHost(player, id, loadToken) || isStale())
        return null;

    // No src: avoid Video.js TextTrack XHR (blob fails with credentials, https can 503 once).
    // manualCleanup true: quality/encode src swaps must not auto-drop the sidecar before
    // loadedmetadata can re-apply (we remove k7-sidecar-* ourselves).
    const handle = player.addRemoteTextTrack({
        kind: 'subtitles',
        srclang: 'und',
        label: intendedSlug,
        id: 'k7-sidecar-' + intendedSlug,
            mode: 'hidden',
            default: true
    }, true);

    if (isStale()) {
        try {
            if (handle)
                player.removeRemoteTextTrack(handle.track || handle);
        } catch (e) {
        }
        return null;
    }

    const track = handle && (handle.track || handle);
    if (!track) {
        console.warn('loadSidecarSubtitleTrack: no text track handle');
        return null;
    }

    if (!track.id)
        track.id = 'k7-sidecar-' + intendedSlug;

    if (!k7AddSidecarCues(track, cues, seen))
        return null;

    track.mode = 'hidden';
    k7AttachSubtitleStyleHooks(player);
    k7RefreshSubtitleStylesForAllPlayers();
    return track;
}

// Resolves after ms, or as soon as the user seeks: a seek usually lands outside the cues
// of a partial VTT, so the next request must not wait for the timer.
function k7WaitForSidecarRefresh(player, ms) {
    return new Promise(function (resolve) {
        let done = false;
        let timer = 0;
        const finish = function () {
            if (done)
                return;
            done = true;
            clearTimeout(timer);
            try {
                player.off('seeked', finish);
            } catch (e) {
            }
            resolve();
        };
        timer = setTimeout(finish, ms);
        try {
            player.on('seeked', finish);
        } catch (e) {
        }
    });
}

async function k7FetchAndInjectSidecarVtt(player, id, vttUrl, intendedSlug, loadToken) {
    // One loader per player: a later call (re-apply after a seek or a source swap) takes
    // over from the one still polling.
    player._k7SidecarRunId = (player._k7SidecarRunId || 0) + 1;
    const runId = player._k7SidecarRunId;
    const isStale = function () {
        return player._k7SidecarLoadToken !== loadToken || player._k7SidecarRunId !== runId;
    };

    try {
        const cached = player._k7SidecarVttCache;
        let text = cached && cached.url === vttUrl && typeof cached.text === 'string'
            ? cached.text
            : await k7FetchSidecarVttText(player, vttUrl, isStale);
        if (isStale())
            return false;

        if (!text) {
            console.warn('loadSidecarSubtitleTrack: no WEBVTT body for', vttUrl);
            return false;
        }

        let partial = k7IsPartialSidecarVtt(text);
        // Only the complete track is reusable as is after a seek or a source swap.
        if (!partial)
            player._k7SidecarVttCache = { url: vttUrl, text: text };

        let cues = k7ParseWebVttCues(text);
        // A partial VTT may hold no cue yet (no dialogue around the position): the track is
        // still created so the cues of the next answers have a place to go.
        if (cues.length === 0 && !partial) {
            console.warn('loadSidecarSubtitleTrack: zero cues for', vttUrl);
            return false;
        }

        let seen = new Set();
        let track = await k7InjectSidecarTrack(player, id, intendedSlug, loadToken, isStale, cues, seen);
        if (!track)
            return false;

        // Partial answer: ask again with the current position until the server returns the
        // complete track, adding the new cues as playback moves on.
        let failures = 0;
        while (partial) {
            await k7WaitForSidecarRefresh(player, K7_SIDECAR_PARTIAL_REFRESH_MS);
            if (isStale() || !k7SidecarPlayerIsLive(player, id))
                return false;

            const next = await k7FetchSidecarVttText(player, vttUrl, isStale);
            if (isStale())
                return false;

            if (!next) {
                failures++;
                if (failures >= K7_SIDECAR_MAX_REFRESH_FAILURES)
                    return true;
                continue;
            }

            failures = 0;
            if (next === text)
                continue;

            text = next;
            cues = k7ParseWebVttCues(text);
            partial = k7IsPartialSidecarVtt(text);
            if (partial) {
                k7AddSidecarCues(track, cues, seen);
                continue;
            }

            // Complete track: rebuild the text track from it, as a load without partial
            // answers would have done.
            player._k7SidecarVttCache = { url: vttUrl, text: text };
            if (cues.length === 0)
                return true;
            k7RemoveSidecarRemoteTracks(player);
            seen = new Set();
            track = await k7InjectSidecarTrack(player, id, intendedSlug, loadToken, isStale, cues, seen);
            if (!track)
                return false;
        }

        return true;
    } catch (err) {
        console.warn('loadSidecarSubtitleTrack failed', err);
        return false;
    }
}

function k7SafeCssValue(value, fallback) {
    if (typeof value !== 'string' || !value)
        return fallback;
    // Allow only CSS-safe characters for injected values.
    if (/[;{}\\]/.test(value))
        return fallback;
    return value;
}

function k7ClearSubtitleCueInlineStyles(root) {
    if (!root || !root.querySelectorAll)
        return;

    root.querySelectorAll('.vjs-text-track-cue').forEach(function (cue) {
        cue.style.removeProperty('background-color');
        cue.style.removeProperty('background');
        cue.style.removeProperty('font-size');
        cue.style.removeProperty('font-family');
        cue.style.removeProperty('color');
        cue.style.removeProperty('text-shadow');
        cue.style.removeProperty('transform');
        cue.style.removeProperty('left');
        cue.style.removeProperty('right');
        cue.style.removeProperty('width');

        cue.querySelectorAll('*').forEach(function (node) {
            node.style.removeProperty('color');
            node.style.removeProperty('background-color');
            node.style.removeProperty('background');
            node.style.removeProperty('font-family');
            node.style.removeProperty('font-size');
            node.style.removeProperty('text-shadow');
            node.style.removeProperty('font-variant');
        });
    });
}

function k7ApplySubtitleStyleSheet(style) {
    var id = 'k7-subtitle-style';
    var el = document.getElementById(id);
    if (!el) {
        el = document.createElement('style');
        el.id = id;
        document.head.appendChild(el);
    }

    if (!style) {
        el.textContent = '';
        return;
    }

    var fontFamily = k7SafeCssValue(style.fontFamily, 'inherit');
    var fontSize = k7SafeCssValue(style.fontSize, '18px');
    var color = k7SafeCssValue(style.color, '#FFFFFF');
    var backgroundColor = k7SafeCssValue(style.backgroundColor, 'rgba(0, 0, 0, 0.5)');
    var textShadow = k7SafeCssValue(style.textShadow, 'none');

    // Video.js textTrackSettings writes inline styles on active cues; use !important
    // on the cue box and direct children, then strip inline overrides after each refresh.
    el.textContent =
        // Neutralize Video.js default .vjs-text-track { font-size: 1.4em } which scales
        // with the player base font and made HLS cues look larger than the XAML sidecar.
        '.video-js .vjs-text-track {' +
        'font-size:inherit !important;' +
        '}' +
        '.video-js .vjs-text-track-display .vjs-text-track-cue {' +
        'background:transparent !important;' +
        'background-color:transparent !important;' +
        'text-align:center !important;' +
        'position:relative !important;' +
        'width:100% !important;' +
        'left:auto !important;' +
        'right:auto !important;' +
        'transform:none !important;' +
        'top:auto !important;' +
        'bottom:auto !important;' +
        'font-family:' + fontFamily + ' !important;' +
        'font-size:' + fontSize + ' !important;' +
        'color:' + color + ' !important;' +
        'text-shadow:' + textShadow + ' !important;' +
        '}' +
        '.video-js .vjs-text-track-display .vjs-text-track-cue > * {' +
        'display:inline-block !important;' +
        'width:fit-content !important;' +
        'max-width:90% !important;' +
        'padding:4px 8px !important;' +
        'border-radius:4px !important;' +
        'line-height:1.25 !important;' +
        'white-space:pre-wrap !important;' +
        'text-align:center !important;' +
        'font-family:' + fontFamily + ' !important;' +
        'font-size:' + fontSize + ' !important;' +
        'color:' + color + ' !important;' +
        'background-color:' + backgroundColor + ' !important;' +
        'text-shadow:' + textShadow + ' !important;' +
        '}' +
        '.video-js ::cue {' +
        'font-family:' + fontFamily + ';' +
        'font-size:' + fontSize + ';' +
        'color:' + color + ';' +
        'background-color:transparent;' +
        '}';
}

function k7RefreshSubtitleStylesForAllPlayers() {
    Object.keys(players).forEach(function (playerId) {
        var player = players[playerId];
        if (!player || typeof player.el !== 'function')
            return;

        k7ClearSubtitleCueInlineStyles(player.el());
    });
}

function k7AttachSubtitleStyleHooks(player) {
    if (!player || player.k7SubtitleStyleHooksAttached)
        return;

    player.k7SubtitleStyleHooksAttached = true;

    var tracks = player.textTracks();
    if (!tracks)
        return;

    var onCueChange = function () {
        k7RefreshSubtitleStylesForAllPlayers();
    };

    tracks.addEventListener('cuechange', onCueChange);
    player.on('texttrackchange', onCueChange);
}

window.applySubtitleStyle = function (style) {
    k7ApplySubtitleStyleSheet(style);
    k7RefreshSubtitleStylesForAllPlayers();
}

window.getAudioTracks = function (id) {
    const player = players[id];
    if (!player) return [];

    const audioTracks = player.audioTracks();
    if (!audioTracks) return [];

    const result = [];
    for (let i = 0; i < audioTracks.length; i++) {
        result.push({
            label: audioTracks[i].label,
            language: audioTracks[i].language,
            enabled: audioTracks[i].enabled,
            index: i
        });
    }
    return result;
}

window.seek = function (id, seconds) {
    const player = players[id];
    if (!player) return;

    const doSeek = function () {
        player.currentTime(seconds);
        // seeked handler also re-applies; call once here for players that skip seeked
        // when the target equals the current time within tolerance.
        setTimeout(function () {
            window.reapplyActiveSubtitleTrack(id);
        }, 0);
    };

    if (player.readyState() >= 1) {
        doSeek();
    } else {
        player.one('loadedmetadata', doSeek);
    }
}

window.mute = function (id) {
    players[id]?.muted(true);
}

window.unmute = function (id) {
    players[id]?.muted(false);
}

window.changeVolume = function (id, volume) {
    players[id]?.volume(volume);
}

window.changePlaybackRate = function (id, rate) {
    players[id]?.playbackRate(rate);
}

window.getCurrentTime = function (id) {
    return players[id]?.currentTime() ?? 0;
}

window.getBufferedTime = function (id) {
    return getPlayerBufferedEnd(players[id]);
}

window.getDuration = function (id) {
    return players[id]?.duration() ?? 0;
}

window.enterFullscreen = function (videoContainer) {
    videoContainer?.requestFullscreen();
}

window.exitFullscreen = function () {
    document?.exitFullscreen();
}

function k7AspectFit(mode) {
    return mode === 'Fill' ? 'cover' : mode === 'Stretch' ? 'fill' : 'contain';
}

function k7ApplyAspect(player) {
    if (!player)
        return;

    const fit = player._aspectFit || 'contain';
    const media = player.media;
    if (media && media.style)
        media.style.setProperty('--media-object-fit', fit);

    const video = k7VisibleVideo(media);
    if (video && video.style)
        video.style.setProperty('object-fit', fit, 'important');
}

window.setAspectRatioMode = function (id, mode) {
    const player = players[id];
    if (!player)
        return;

    player._aspectFit = k7AspectFit(mode);
    k7ApplyAspect(player);
}

window.hideBodyScroll = (hide) => {
    if (hide) {
        document.body.classList.add('no-scroll');
    } else {
        document.body.classList.remove('no-scroll');
    }
};

window.canPlayMediaSource = async function (source) {
    const {
        type,
        audioType,
        subtitleType,
        width,
        height,
        bitrate,
        framerate
    } = source;

    const probe = document.createElement('video');
    const tech = window.videojs && typeof videojs.getTech === 'function'
        ? videojs.getTech('Html5')
        : probe;
    const results = {
        video: '',
        audio: '',
        subtitle: '',
        mediaCapabilities: '',
        nativeVideo: '',
        nativeAudio: '',
    };

    // 1. Video.js
    results.video = tech?.canPlayType?.(type) || '';
    results.audio = audioType ? tech?.canPlayType?.(audioType) || '' : '';

    // 2. MediaCapabilities API
    if ('mediaCapabilities' in navigator && navigator.mediaCapabilities.decodingInfo) {
        try {
            const mediaConfig = {
                type: 'file',
                video: {
                    contentType: type,
                    width,
                    height,
                    bitrate,
                    framerate
                },
                audio: audioType ? { contentType: audioType, channels: 2, bitrate: 128000, samplerate: 48000 } : undefined
            };
            const result = await navigator.mediaCapabilities.decodingInfo(mediaConfig);
            if (result.supported && result.smooth && result.powerEfficient) {
                results.mediaCapabilities = 'probably';
            } else if (result.supported) {
                results.mediaCapabilities = 'maybe';
            }
        } catch (e) {
            console.warn('mediaCapabilities decodingInfo error:', e);
        }
    }

    // 3. Native canPlayType fallback
    try {
        const videoEl = document.createElement('video');
        results.nativeVideo = videoEl.canPlayType(type);
        if (audioType) results.nativeAudio = videoEl.canPlayType(audioType);
    } catch (e) {
        console.warn('native canPlayType error:', e);
    }

    // 4. Subtitles support
    if (subtitleType === 'text/vtt') {
        results.subtitle = 'probably'; // video.js has native support
    } else {
        results.subtitle = 'maybe';
    }

    // 5. Global evaluation
    const isVideoSupported = ['probably', 'maybe'].includes(results.video || results.nativeVideo);
    const isAudioSupported = !audioType || ['probably', 'maybe'].includes(results.audio || results.nativeAudio);
    const isSubtitleSupported = ['probably', 'maybe'].includes(results.subtitle);

    const isMediaCapable = ['probably', 'maybe'].includes(results.mediaCapabilities);
    const isSupported = isVideoSupported && isAudioSupported && isSubtitleSupported;

    return {
        isSupported,
        isMediaCapable,
        details: results
    };
};

// ---- Client-drawn PGS (Blu-ray bitmap) subtitles ------------------------------------
// The .sup sidecar is fetched and decoded in C# (PgsSubtitleLoader / PgsParser), which
// pushes each screen here. This side keeps them ordered and paints, on a canvas over the
// video, the screen active at the player clock. Mirror of PgsTimeline.cs.
const k7PgsStates = {};
const K7_PGS_KEEP_BEHIND_SECONDS = 120;

function k7PgsEnsureCanvas(player) {
    const root = player.el();
    if (!root)
        return null;

    let canvas = root.querySelector('canvas.k7-pgs-layer');
    if (canvas)
        return canvas;

    canvas = document.createElement('canvas');
    canvas.className = 'k7-pgs-layer';
    canvas.style.position = 'absolute';
    canvas.style.left = '0';
    canvas.style.top = '0';
    canvas.style.width = '100%';
    canvas.style.height = '100%';
    canvas.style.pointerEvents = 'none';

    // Above the picture and the text cues, below spinner / controls.
    const textDisplay = root.querySelector('.vjs-text-track-display');
    if (textDisplay && textDisplay.parentNode === root)
        root.insertBefore(canvas, textDisplay.nextSibling);
    else
        root.appendChild(canvas);
    return canvas;
}

function k7PgsFrameAt(state, seconds) {
    // A screen stays up until the next one, but never past what has loaded: the clear
    // that ends it may not have arrived yet.
    if (seconds > state.loadedUntil)
        return null;

    const frames = state.frames;
    let low = 0;
    let high = frames.length - 1;
    let found = null;
    while (low <= high) {
        const middle = (low + high) >> 1;
        if (frames[middle].time <= seconds) {
            found = frames[middle];
            low = middle + 1;
        } else {
            high = middle - 1;
        }
    }

    return found && found.objects.length > 0 ? found : null;
}

function k7PgsPrune(state, seconds) {
    const threshold = seconds - K7_PGS_KEEP_BEHIND_SECONDS;
    let remove = 0;
    while (remove + 1 < state.frames.length && state.frames[remove + 1].time <= threshold)
        remove++;
    if (remove > 0)
        state.frames.splice(0, remove);
}

function k7PgsObjectBitmap(object) {
    if (!object.bitmap) {
        const bitmap = document.createElement('canvas');
        bitmap.width = object.width;
        bitmap.height = object.height;
        bitmap.getContext('2d').putImageData(
            new ImageData(object.rgba, object.width, object.height), 0, 0);
        object.bitmap = bitmap;
    }

    return object.bitmap;
}

function k7PlayerBox(player) {
    const root = player && player.el();
    if (root && root.clientWidth > 0 && root.clientHeight > 0)
        return root;

    // video-player is display:contents, so the host has no box. The picture
    // and the canvas both fill the player container.
    const video = k7VisibleVideo(player && player.media);
    if (video && video.clientWidth > 0 && video.clientHeight > 0)
        return video;

    const parent = root && root.parentElement;
    if (parent && parent.clientWidth > 0 && parent.clientHeight > 0)
        return parent;

    return root;
}

function k7PgsPaint(state, player, frame) {
    const root = player.el();
    const box = k7PlayerBox(player);
    const canvas = state.canvas;
    if (!root || !box || !canvas)
        return;

    const boxWidth = box.clientWidth;
    const boxHeight = box.clientHeight;
    const ratio = window.devicePixelRatio || 1;
    const pixelWidth = Math.max(1, Math.round(boxWidth * ratio));
    const pixelHeight = Math.max(1, Math.round(boxHeight * ratio));
    if (canvas.width !== pixelWidth || canvas.height !== pixelHeight) {
        canvas.width = pixelWidth;
        canvas.height = pixelHeight;
    }

    const context = canvas.getContext('2d');
    context.clearRect(0, 0, canvas.width, canvas.height);
    if (!frame || boxWidth <= 0 || boxHeight <= 0)
        return;

    // Picture rectangle inside the player, for the current object-fit.
    const video = k7VisibleVideo(player.media) || root.querySelector('video');
    const videoWidth = (video && video.videoWidth) || frame.planeWidth;
    const videoHeight = (video && video.videoHeight) || frame.planeHeight;
    const fit = (video && getComputedStyle(video).objectFit) || 'contain';
    let pictureWidth = boxWidth;
    let pictureHeight = boxHeight;
    if (fit !== 'fill') {
        const scale = fit === 'cover'
            ? Math.max(boxWidth / videoWidth, boxHeight / videoHeight)
            : Math.min(boxWidth / videoWidth, boxHeight / videoHeight);
        pictureWidth = videoWidth * scale;
        pictureHeight = videoHeight * scale;
    }

    // The subtitle plane (often 16:9) matches the picture along its uncropped side, so
    // lines authored in a letterbox stay under a cinema-scope picture.
    let scaleX = pictureWidth / frame.planeWidth;
    let scaleY = pictureHeight / frame.planeHeight;
    if (fit !== 'fill')
        scaleX = scaleY = Math.max(scaleX, scaleY);
    const planeLeft = (boxWidth - frame.planeWidth * scaleX) / 2;
    const planeTop = (boxHeight - frame.planeHeight * scaleY) / 2;

    context.imageSmoothingEnabled = true;
    context.imageSmoothingQuality = 'high';
    for (let i = 0; i < frame.objects.length; i++) {
        const object = frame.objects[i];
        let width = object.width * scaleX;
        let height = object.height * scaleY;
        // Keep the object inside the player (Fill crop, or a short player).
        const shrink = Math.min(1, boxWidth / width, boxHeight / height);
        width *= shrink;
        height *= shrink;
        let left = planeLeft + object.x * scaleX;
        let top = planeTop + object.y * scaleY;
        left = Math.min(Math.max(left, 0), boxWidth - width);
        top = Math.min(Math.max(top, 0), boxHeight - height);
        context.drawImage(
            k7PgsObjectBitmap(object),
            left * ratio, top * ratio, width * ratio, height * ratio);
    }
}

function k7PgsTick(id) {
    const state = k7PgsStates[id];
    if (!state)
        return;

    state.raf = requestAnimationFrame(function () { k7PgsTick(id); });

    const player = players[id];
    if (!player || (typeof player.isDisposed === 'function' && player.isDisposed()))
        return;

    let seconds = 0;
    try {
        seconds = player.currentTime() || 0;
    } catch (e) {
        return;
    }

    const frame = k7PgsFrameAt(state, seconds);
    const box = k7PlayerBox(player);
    const video = k7VisibleVideo(player.media);
    const layout = box
        ? box.clientWidth + 'x' + box.clientHeight
            + ':' + (video ? video.videoWidth + 'x' + video.videoHeight + ':' + (video.style.objectFit || '') : '')
        : '';
    if (frame === state.shown && layout === state.layout)
        return;

    if (state.shown && state.shown !== frame) {
        for (let i = 0; i < state.shown.objects.length; i++)
            state.shown.objects[i].bitmap = null;
    }

    state.shown = frame;
    state.layout = layout;
    k7PgsPaint(state, player, frame);
    k7PgsPrune(state, seconds);
}

window.k7PgsStart = function (id) {
    window.k7PgsStop(id);
    const player = players[id];
    if (!player)
        return false;

    const canvas = k7PgsEnsureCanvas(player);
    if (!canvas)
        return false;

    k7PgsStates[id] = { canvas: canvas, frames: [], loadedUntil: 0, shown: null, layout: '', raf: 0 };
    k7PgsTick(id);
    return true;
};

window.k7PgsStop = function (id) {
    const state = k7PgsStates[id];
    if (!state)
        return;

    cancelAnimationFrame(state.raf);
    delete k7PgsStates[id];
    try {
        if (state.canvas && state.canvas.parentNode)
            state.canvas.parentNode.removeChild(state.canvas);
    } catch (e) {
    }
};

window.k7PgsReset = function (id) {
    const state = k7PgsStates[id];
    if (!state)
        return;

    state.frames = [];
    state.loadedUntil = 0;
};

window.k7PgsSetLoadedUntil = function (id, seconds) {
    const state = k7PgsStates[id];
    if (state && seconds > state.loadedUntil)
        state.loadedUntil = seconds;
};

// layout: x, y, width, height per object (a PGS composition holds at most two).
window.k7PgsAddFrame = function (id, time, planeWidth, planeHeight, layout, rgba0, rgba1) {
    const state = k7PgsStates[id];
    if (!state || !planeWidth || !planeHeight)
        return;

    const pixels = [rgba0, rgba1];
    const objects = [];
    for (let i = 0; i * 4 + 3 < (layout ? layout.length : 0); i++) {
        const width = layout[i * 4 + 2];
        const height = layout[i * 4 + 3];
        const rgba = pixels[i];
        if (!rgba || width <= 0 || height <= 0 || rgba.length < width * height * 4)
            continue;

        objects.push({
            x: layout[i * 4],
            y: layout[i * 4 + 1],
            width: width,
            height: height,
            // Copy: the interop buffer is not ours to keep.
            rgba: new Uint8ClampedArray(rgba.subarray(0, width * height * 4)),
            bitmap: null
        });
    }

    const frame = { time: time, planeWidth: planeWidth, planeHeight: planeHeight, objects: objects };
    let index = state.frames.length;
    while (index > 0 && state.frames[index - 1].time > time)
        index--;
    state.frames.splice(index, 0, frame);
    if (time > state.loadedUntil)
        state.loadedUntil = time;
};

function k7NowMs() {
    return (typeof performance !== 'undefined' && performance.now) ? performance.now() : Date.now();
}

function k7Header(response, name) {
    if (!response)
        return '';

    const headers = response.headers;
    if (!headers)
        return '';

    if (typeof headers === 'string') {
        const match = new RegExp('^' + name + ':\\s*(.*)$', 'im').exec(headers);
        return match ? match[1].trim() : '';
    }

    if (typeof headers.get === 'function')
        return headers.get(name) || headers.get(name.toLowerCase()) || '';

    const value = headers[name] || headers[name.toLowerCase()];
    return value == null ? '' : String(value);
}

function k7LevelName(level) {
    const uri = (level && (
        (level.playlist && (level.playlist.resolvedUri || level.playlist.uri))
        || level.id
        || '')) || '';
    const match = /video\/([^/?#]+)\//i.exec(String(uri));
    return match ? decodeURIComponent(match[1]) : '';
}

function k7LadderPlayer() {
    const ids = Object.keys(players);
    for (let i = 0; i < ids.length; i++) {
        const player = players[ids[i]];
        if (player && player.__k7Ladder && player.__k7Ladder.mode === 'auto' && player.__k7Ladder.dotNet)
            return player;
    }

    return null;
}

function k7AbandonSlowFetch(player) {
    if (!player || player.__k7AbrRestart)
        return;

    const hls = k7HlsEngine(player);
    if (!hls || typeof hls.stopLoad !== 'function' || typeof hls.startLoad !== 'function')
        return;

    player.__k7AbrRestart = true;
    try {
        hls.stopLoad();
        hls.startLoad(k7HlsStartAt(player));
    } catch (e) {
    }

    setTimeout(function () {
        player.__k7AbrRestart = false;
    }, 1500);
}

function noteHlsVideoSegment(uri, started, err, response, abandonSlowFetch) {
    if (!uri || !/\/hls-stream\/video\/[^/]+\/segments\//i.test(String(uri)))
        return;

    const player = k7LadderPlayer();
    if (!player || player.__k7Ladder.mode === 'auto')
        return;

    const elapsed = Math.max(0, Math.round(k7NowMs() - started));
    const status = getXhrStatusCode(err, response);
    if (!status)
        return;
    const wait = parseInt(k7Header(response, 'X-K7-Segment-Wait-Ms'), 10);
    const active = parseInt(k7Header(response, 'X-K7-Transcode-Active'), 10);
    const body = response && response.body;
    const bytes = body && (body.byteLength || body.length) ? (body.byteLength || body.length) : 0;
    let bufferAhead = 0;
    try {
        bufferAhead = Math.max(0, getPlayerBufferedEnd(player) - (player.currentTime() || 0));
    } catch (e) {
    }

    const dotNet = player.__k7Ladder.dotNet;
    if (!dotNet || typeof dotNet.invokeMethodAsync !== 'function')
        return;

    dotNet.invokeMethodAsync(
        'OnHlsSegmentSample',
        isNaN(wait) ? 0 : wait,
        isNaN(active) ? 0 : active,
        status,
        elapsed,
        bytes,
        bufferAhead
    ).then(function (index) {
        if (typeof index !== 'number' || index < 0 || !player.__k7Ladder)
            return;

        const previous = player.__k7Ladder.autoIndex;
        player.__k7Ladder.autoIndex = index;
        k7EnableOnly(player, index);
        if (!abandonSlowFetch)
            return;

        if (typeof previous === 'number' && index >= previous)
            return;

        k7AbandonSlowFetch(player);
    }).catch(function () {
    });
}

function k7VisibleVideo(media) {
    if (!media)
        return null;

    if (media.target && String(media.target.tagName).toLowerCase() === 'video')
        return media.target;

    if (media.shadowRoot) {
        const inner = media.shadowRoot.querySelector('video');
        if (inner)
            return inner;
    }

    if (String(media.tagName).toLowerCase() === 'video')
        return media;

    return (media.querySelector && media.querySelector('video')) || media;
}

function k7TrackUrl(track) {
    if (!track)
        return '';

    let url = track.url || track.uri || '';
    if (Array.isArray(url))
        url = url[0] || '';

    return String(url);
}

function k7EachTextTrack(player, visit) {
    const lists = [];
    const media = player && player.media;
    const video = k7VisibleVideo(media);
    if (media && media.textTracks)
        lists.push(media.textTracks);
    if (video && video.textTracks && (!media || video.textTracks !== media.textTracks))
        lists.push(video.textTracks);

    lists.forEach(function (textTracks) {
        for (let i = 0; i < textTracks.length; i++)
            visit(textTracks[i]);
    });
}

function k7ShowSubtitleTrack(player, slug) {
    k7EachTextTrack(player, function (track) {
        if (!isSelectableTextTrack(track))
            return;

        const sidecar = track.id && String(track.id).indexOf('k7-sidecar-') === 0;
        const match = slug && (textTrackMatchesSlug(track, slug) || (sidecar && String(track.id) === 'k7-sidecar-' + slug));
        if (!slug)
            track.mode = 'disabled';
        else if (match)
            track.mode = 'hidden';
        else if (!sidecar)
            track.mode = 'disabled';
    });
}

function k7SubtitleTrackVisible(player, slug) {
    let found = false;
    k7EachTextTrack(player, function (track) {
        if (found || !slug || !isSelectableTextTrack(track))
            return;

        if (textTrackMatchesSlug(track, slug) && track.mode !== 'disabled')
            found = true;
    });
    return found;
}

function k7SelectHlsSubtitle(player, slug) {
    const hls = k7HlsEngine(player);
    if (!hls || !hls.subtitleTracks)
        return false;

    if (!slug) {
        hls.subtitleTrack = -1;
        return true;
    }

    const match = /^sub-(\d+)$/.exec(slug);
    const index = match ? match[1] : null;
    for (let i = 0; i < hls.subtitleTracks.length; i++) {
        const track = hls.subtitleTracks[i];
        const url = k7TrackUrl(track);
        const name = track.name || '';
        if ((index && new RegExp('(?:^|/)subtitles/' + index + '/').test(url)) || name === slug) {
            hls.subtitleTrack = i;
            k7ShowSubtitleTrack(player, slug);
            if (!k7SubtitleTrackVisible(player, slug)) {
                let seen = 0;
                k7EachTextTrack(player, function (track) {
                    if (!isSelectableTextTrack(track) || (track.id && String(track.id).indexOf('k7-sidecar-') === 0))
                        return;

                    track.mode = seen === i ? 'hidden' : 'disabled';
                    seen++;
                });
            }
            return true;
        }
    }

    return false;
}

function k7SelectHlsAudio(player, trackName) {
    const hls = k7HlsEngine(player);
    if (!hls || !hls.audioTracks || !hls.audioTracks.length)
        return false;

    const match = /^audio-(\d+)$/.exec(trackName || '');
    const index = match ? match[1] : null;
    for (let i = 0; i < hls.audioTracks.length; i++) {
        const track = hls.audioTracks[i];
        const url = k7TrackUrl(track);
        const name = track.name || '';
        if ((index && new RegExp('(?:^|/)audio/' + index + '/').test(url)) || (trackName && name === trackName)) {
            if (hls.audioTrack !== i)
                hls.audioTrack = i;
            return true;
        }
    }

    return false;
}

function k7PreferredAutoRow(rows) {
    for (let i = rows.length - 1; i >= 0; i--) {
        if ((rows[i].name || '').toLowerCase() === 'original')
            return rows[i];
    }

    return rows.length ? rows[rows.length - 1] : null;
}

function k7HlsEngine(player) {
    const media = player && player.media;
    const engine = media && media.engine;
    if (!engine || !engine.levels)
        return null;

    return engine;
}

function k7HlsLevelName(level) {
    if (!level)
        return '';

    let url = level.url || level.uri || '';
    if (Array.isArray(url))
        url = url[0] || '';

    const match = /video\/([^/?#]+)\//i.exec(String(url));
    return match ? decodeURIComponent(match[1]) : '';
}

function k7HlsRows(hls) {
    const rows = [];
    for (let i = 0; i < hls.levels.length; i++) {
        const level = hls.levels[i];
        rows.push({
            index: i,
            name: k7HlsLevelName(level),
            bitrate: level.bitrate || 0,
            height: level.height || 0
        });
    }

    rows.sort(function (a, b) {
        return a.bitrate - b.bitrate || a.height - b.height;
    });
    return rows;
}

function k7TuneHls(media) {
    if (!media || String(media.tagName).toLowerCase() !== 'hlsjs-video')
        return;

    try {
        media.capRenditionToPlayerSize = false;
        media.minAutoResolution = '144p';
    } catch (e) {
    }

    const hls = media.engine;
    if (!hls)
        return;

    if (hls.config)
        hls.config.capLevelToPlayerSize = false;
}

function k7SetNextLevel(player, levelIndex) {
    const hls = k7HlsEngine(player);
    if (!hls || levelIndex == null || levelIndex < 0)
        return;

    if (typeof hls.currentLevel === 'number' && hls.currentLevel < 0)
        hls.startLevel = levelIndex;

    // Kyoo: nextLevel switches at the next segment and does not reload the source.
    hls.nextLevel = levelIndex;
}

function k7EnableOnly(player, sortedIndex) {
    const hls = k7HlsEngine(player);
    if (!hls)
        return;

    const rows = k7HlsRows(hls);
    if (!rows.length)
        return;

    const row = rows[Math.max(0, Math.min(sortedIndex, rows.length - 1))];
    k7SetNextLevel(player, row.index);
}

function k7ApplyLadder(player) {
    const cfg = player.__k7Ladder;
    const hls = k7HlsEngine(player);
    if (!cfg || !hls || !hls.levels || !hls.levels.length)
        return;

    k7TuneHls(player.media);
    const rows = k7HlsRows(hls);
    const described = rows.map(function (row) {
        return { name: row.name, bitrate: row.bitrate };
    });

    if (cfg.dotNet && typeof cfg.dotNet.invokeMethodAsync === 'function'
        && cfg.reported !== rows.length) {
        cfg.reported = rows.length;
        cfg.dotNet.invokeMethodAsync('OnHlsLadderReady', JSON.stringify(described)).catch(function () {
        });
    }

    if (cfg.mode === 'auto') {
        // Kyoo: leave the ladder to hls.js. A pinned nextLevel blocks the climb
        // back to original and a restarted load asks every rung at once.
        if (hls.nextLevel !== -1)
            hls.nextLevel = -1;
        return;
    }

    const want = (cfg.qualityName || 'original').toLowerCase();
    let row = null;
    for (let i = 0; i < rows.length; i++) {
        if ((rows[i].name || '').toLowerCase() === want) {
            row = rows[i];
            break;
        }
    }

    if (!row) {
        const height = parseInt(want, 10);
        if (!isNaN(height)) {
            for (let i = 0; i < rows.length; i++) {
                if (rows[i].height === height && (rows[i].name || '').toLowerCase() !== 'original')
                    row = rows[i];
            }
        }
    }

    if (!row)
        row = want === 'original' ? rows[rows.length - 1] : rows[0];

    k7SetNextLevel(player, row.index);
}

window.k7ConfigureLadder = function (id, mode, qualityName, dotNetRef) {
    const player = players[id];
    if (!player)
        return;

    const previous = player.__k7Ladder || {};
    player.__k7Ladder = {
        mode: mode === 'auto' ? 'auto' : 'lock',
        qualityName: qualityName || 'original',
        dotNet: dotNetRef || previous.dotNet || null,
        reported: previous.reported,
        autoIndex: mode === 'auto' ? (typeof previous.autoIndex === 'number' ? previous.autoIndex : null) : null
    };

    k7TuneHls(player.media);
    if (!player.__k7LadderHooked) {
        player.__k7LadderHooked = true;
        const arm = function () {
            const hls = k7HlsEngine(player);
            if (!hls || hls.__k7LadderHook)
                return;

            hls.__k7LadderHook = true;
            if (typeof hls.on === 'function') {
                hls.on('hlsManifestParsed', function () { k7ApplyLadder(player); });
                hls.on('hlsCuesParsed', function () {
                    if (player._k7ActiveSubtitleSlug)
                        k7ShowSubtitleTrack(player, player._k7ActiveSubtitleSlug);
                    k7RenderCueOverlay(player);
                });
            }

            k7ApplyLadder(player);
        };
        player.on('loadedmetadata', arm);
        player.on('loadstart', arm);
        arm();
    }

    k7ApplyLadder(player);
};

;
