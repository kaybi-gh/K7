window.K7 = window.K7 || {};

K7.ensurePlaybackAssets = function () {
    if (K7._playbackAssetsPromise)
        return K7._playbackAssetsPromise.then(function () {
            if (typeof K7.ensureVtt503RetryXhr === 'function')
                K7.ensureVtt503RetryXhr();
        });

    // Host pages sometimes ship a stale js/videoplayer.js (initVideoJs only).
    // Require sidecar helper before treating assets as already loaded.
    if (typeof window.initVideoJs === 'function'
        && typeof window.initAudioPlayer === 'function'
        && typeof window.loadSidecarSubtitleTrack === 'function'
        && window.customElements
        && customElements.get('video-player')) {
        K7._playbackAssetsPromise = Promise.resolve().then(function () {
            if (typeof K7.ensureVtt503RetryXhr === 'function')
                K7.ensureVtt503RetryXhr();
        });
        return K7._playbackAssetsPromise;
    }

    K7._playbackAssetsPromise = K7._loadPlaybackAssets().then(function () {
        if (typeof K7.ensureVtt503RetryXhr === 'function')
            K7.ensureVtt503RetryXhr();
    });
    return K7._playbackAssetsPromise;
};

K7._loadPlaybackAssets = function () {
    var ui = '_content/K7.Clients.Shared.UI/';
    var videoJs = ui + 'dist/video.js/';
    return K7._loadScript(videoJs + 'video-player.js', 'module')
        .then(function () { return K7._loadScript(videoJs + 'ui/container.js', 'module'); })
        .then(function () { return K7._loadScript(videoJs + 'media/hlsjs-video.js', 'module'); })
        .then(function () { return K7._loadScript(ui + 'js/videoplayer.js'); })
        .then(function () { return K7._loadScript(ui + 'js/audioplayer.js'); })
        .then(function () { return K7._loadScript(ui + 'js/peaksVisualizer.js'); })
        .then(function () { return K7._loadScript(ui + 'js/ambientTheme.js'); });
};

K7._loadCss = function (href) {
    return new Promise(function (resolve) {
        if (document.querySelector('link[href="' + href + '"]')) {
            resolve();
            return;
        }
        var link = document.createElement('link');
        link.rel = 'stylesheet';
        link.href = href;
        link.onload = function () { resolve(); };
        link.onerror = function () { resolve(); };
        document.head.appendChild(link);
    });
};

K7._loadScript = function (src, type) {
    return new Promise(function (resolve, reject) {
        if (document.querySelector('script[src="' + src + '"]')) {
            resolve();
            return;
        }
        var script = document.createElement('script');
        script.src = src;
        if (type)
            script.type = type;
        script.async = false;
        script.onload = function () { resolve(); };
        script.onerror = function () { reject(new Error('Failed to load ' + src)); };
        document.head.appendChild(script);
    });
};
