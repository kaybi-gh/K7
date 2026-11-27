// Windows MAUI only: hls.js XMLHttpRequest bridge via C# HttpClient.
// Loaded from MAUI wwwroot; no-ops until K7.initWindowsStreamFetchBridge is called.
(function () {
    'use strict';

    window.K7 = window.K7 || {};

    function isK7StreamResource(url) {
        if (!url)
            return false;

        return url.indexOf('/hls-stream/') !== -1
            || url.indexOf('/direct-stream') !== -1
            || url.indexOf('/remote-stream-sessions/') !== -1
            || (url.indexOf('/subtitles/') !== -1 && url.indexOf('.vtt') !== -1);
    }


    function wantsTextXhrBody(responseType, contentType, uri) {
        if (responseType === 'arraybuffer' || responseType === 'blob')
            return false;

        if (contentType) {
            const lower = contentType.toLowerCase();
            if (lower.indexOf('mpegurl') !== -1 || lower.indexOf('text/') === 0)
                return true;
        }

        if (uri && uri.indexOf('.m3u8') !== -1)
            return true;

        return !responseType || responseType === 'text' || responseType === 'document' || responseType === 'json';
    }

    function bridgeRawBodyToBytes(rawBody) {
        if (!rawBody)
            return new Uint8Array(0);

        if (rawBody instanceof Uint8Array)
            return rawBody;

        if (rawBody instanceof ArrayBuffer)
            return new Uint8Array(rawBody);

        if (Array.isArray(rawBody))
            return new Uint8Array(rawBody);

        if (typeof rawBody !== 'string')
            return new Uint8Array(0);

        if (rawBody.indexOf('#EXTM3U') === 0)
            return null;

        try {
            const binary = atob(rawBody);
            const bytes = new Uint8Array(binary.length);
            for (let i = 0; i < binary.length; i++)
                bytes[i] = binary.charCodeAt(i);

            return bytes;
        } catch {
            return null;
        }
    }

    function resolveBridgeXhrBody(rawBody, responseType, contentType, uri) {
        if (typeof rawBody === 'string' && rawBody.indexOf('#EXTM3U') === 0)
            return rawBody;

        const bytes = bridgeRawBodyToBytes(rawBody);
        if (bytes === null)
            return rawBody;

        if (bytes.length === 0)
            return typeof rawBody === 'string' ? rawBody : '';

        if (wantsTextXhrBody(responseType, contentType, uri))
            return new TextDecoder('utf-8').decode(bytes);

        return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);
    }


    function completeNativeXhr(xhr, status, contentType, payload, failed) {
        const responseText = typeof payload === 'string' ? payload : '';
        try {
            Object.defineProperty(xhr, 'readyState', { configurable: true, get: function () { return 4; } });
            Object.defineProperty(xhr, 'status', { configurable: true, get: function () { return status; } });
            Object.defineProperty(xhr, 'statusText', { configurable: true, get: function () { return failed ? 'Error' : 'OK'; } });
            Object.defineProperty(xhr, 'responseURL', { configurable: true, get: function () { return xhr.__k7Url || ''; } });
            Object.defineProperty(xhr, 'response', { configurable: true, get: function () { return payload; } });
            Object.defineProperty(xhr, 'responseText', { configurable: true, get: function () { return responseText; } });
        } catch (e) {
            console.warn('K7 stream bridge could not override XHR result', e);
        }

        xhr.getResponseHeader = function (name) {
            if (name && String(name).toLowerCase() === 'content-type')
                return contentType || null;
            return null;
        };
        xhr.getAllResponseHeaders = function () {
            return 'content-type: ' + (contentType || 'application/octet-stream') + '\r\n';
        };

        if (typeof xhr.onreadystatechange === 'function')
            xhr.onreadystatechange();
    }

    function bridgeNativeXhr(dotNetRef, xhr) {
        const uri = xhr.__k7Url;
        const responseType = xhr.responseType || '';
        let rangeHeader = null;
        const headers = xhr.__k7Headers || [];
        for (let i = 0; i < headers.length; i++) {
            if (String(headers[i][0]).toLowerCase() === 'range')
                rangeHeader = headers[i][1];
        }

        let aborted = false;
        const previousAbort = xhr.abort;
        xhr.abort = function () {
            aborted = true;
            if (typeof previousAbort === 'function')
                previousAbort.call(xhr);
        };

        dotNetRef.invokeMethodAsync('FetchStreamAsync', uri, rangeHeader)
            .then(function (result) {
                if (aborted)
                    return;

                if (!result) {
                    completeNativeXhr(xhr, 0, '', '', true);
                    return;
                }

                const contentType = result.contentType || '';
                const payload = resolveBridgeXhrBody(result.body, responseType, contentType, uri);
                const status = result.statusCode || 0;
                completeNativeXhr(xhr, status, contentType, payload, status < 200 || status >= 300);
            })
            .catch(function () {
                if (!aborted)
                    completeNativeXhr(xhr, 0, '', '', true);
            });
    }

    function installWindowsStreamXhr(dotNetRef) {
        if (!dotNetRef || !window.K7 || typeof K7._xhrSend !== 'function')
            return false;

        if (K7._xhrSend.__k7WindowsStreamBridge)
            return true;

        const originalSend = K7._xhrSend;
        const wrapped = function (xhr, body) {
            const uri = xhr && xhr.__k7Url;
            if (!isK7StreamResource(uri))
                return originalSend(xhr, body);

            bridgeNativeXhr(dotNetRef, xhr);
        };
        wrapped.__k7WindowsStreamBridge = true;
        K7._xhrSend = wrapped;

        if (typeof K7.ensureVtt503RetryXhr === 'function')
            K7.ensureVtt503RetryXhr();

        window.__k7WindowsStreamXhrInstalled = true;
        return true;
    }

    function ensureWindowsStreamBridge() {
        if (K7._windowsStreamFetchRef)
            installWindowsStreamXhr(K7._windowsStreamFetchRef);
    }

    function scheduleWindowsStreamBridgeInstall(dotNetRef) {
        if (installWindowsStreamXhr(dotNetRef))
            return;

        if (K7._windowsStreamFetchRetry)
            return;

        var attempts = 0;
        K7._windowsStreamFetchRetry = setInterval(function () {
            attempts += 1;
            if (installWindowsStreamXhr(dotNetRef) || attempts >= 100) {
                clearInterval(K7._windowsStreamFetchRetry);
                K7._windowsStreamFetchRetry = null;
            }
        }, 100);
    }

    K7.initWindowsStreamFetchBridge = function (dotNetRef) {
        K7._windowsStreamFetchRef = dotNetRef;
        scheduleWindowsStreamBridgeInstall(dotNetRef);
    };

    // MainLayout may have called the index.html stub before this file loaded.
    if (K7._windowsStreamFetchRef)
        scheduleWindowsStreamBridgeInstall(K7._windowsStreamFetchRef);

    K7.ensureWindowsStreamBridge = ensureWindowsStreamBridge;

    K7.onVideoJsPlayerCreated = function () {
        ensureWindowsStreamBridge();
    };

    function isHlsAudioUrl(url, mimeType) {
        if (mimeType && mimeType.toLowerCase().indexOf('mpegurl') !== -1)
            return true;
        if (!url)
            return false;
        return url.indexOf('.m3u8') !== -1 || url.indexOf('/hls-stream/') !== -1;
    }

    function decodePlaylistBody(rawBody) {
        if (typeof rawBody === 'string')
            return rawBody;

        const bytes = bridgeRawBodyToBytes(rawBody);
        if (bytes === null && typeof rawBody === 'string')
            return rawBody;

        if (!bytes || bytes.length === 0)
            return '';

        return new TextDecoder('utf-8').decode(bytes);
    }

    function resolvePlaylistUri(baseUrl, maybeRelative) {
        try {
            return new URL(maybeRelative, baseUrl).href;
        } catch {
            return maybeRelative;
        }
    }

    function selectMediaPlaylistUrl(masterText, masterUrl) {
        // Prefer an AUDIO media group URI when present.
        var mediaMatch = masterText.match(/#EXT-X-MEDIA:[^\n]*TYPE=AUDIO[^\n]*URI="([^"]+)"/i);
        if (mediaMatch && mediaMatch[1])
            return resolvePlaylistUri(masterUrl, mediaMatch[1]);

        // Otherwise first variant playlist line after STREAM-INF.
        var lines = masterText.split(/\r?\n/);
        for (var i = 0; i < lines.length; i++) {
            if (lines[i].indexOf('#EXT-X-STREAM-INF') === 0) {
                for (var j = i + 1; j < lines.length; j++) {
                    var line = lines[j].trim();
                    if (!line || line.charAt(0) === '#')
                        continue;
                    return resolvePlaylistUri(masterUrl, line);
                }
            }
        }

        return null;
    }

    function parseMediaPlaylist(text, playlistUrl) {
        var initUrl = null;
        var mapMatch = text.match(/#EXT-X-MAP:[^\n]*URI="([^"]+)"/i);
        if (mapMatch && mapMatch[1])
            initUrl = resolvePlaylistUri(playlistUrl, mapMatch[1]);

        var segments = [];
        var lines = text.split(/\r?\n/);
        for (var i = 0; i < lines.length; i++) {
            var line = lines[i].trim();
            if (!line || line.charAt(0) === '#')
                continue;
            segments.push(resolvePlaylistUri(playlistUrl, line));
        }

        return { initUrl: initUrl, segments: segments };
    }

    async function fetchStreamResult(url) {
        const result = await K7._windowsStreamFetchRef.invokeMethodAsync('FetchStreamAsync', url, null);
        if (!result || result.statusCode < 200 || result.statusCode >= 300)
            throw new Error('Audio stream fetch failed: ' + (result ? result.statusCode : 'null') + ' for ' + url);
        return result;
    }

    async function fetchStreamBytes(url) {
        const result = await fetchStreamResult(url);
        const bytes = bridgeRawBodyToBytes(result.body);
        if (!bytes || bytes.length === 0)
            throw new Error('Audio stream segment empty: ' + url);
        return bytes;
    }

    async function materializeHlsAudioBlob(playlistUrl, firstResult) {
        var text = decodePlaylistBody(firstResult ? firstResult.body : null);
        if (!text && playlistUrl) {
            const refreshed = await fetchStreamResult(playlistUrl);
            text = decodePlaylistBody(refreshed.body);
        }

        if (!text || text.indexOf('#EXTM3U') !== 0)
            throw new Error('Invalid HLS audio playlist');

        var mediaPlaylistUrl = playlistUrl;
        if (text.indexOf('#EXT-X-STREAM-INF') !== -1 || text.indexOf('#EXT-X-MEDIA:') !== -1) {
            mediaPlaylistUrl = selectMediaPlaylistUrl(text, playlistUrl);
            if (!mediaPlaylistUrl)
                throw new Error('HLS master playlist has no audio variant');
            const mediaResult = await fetchStreamResult(mediaPlaylistUrl);
            text = decodePlaylistBody(mediaResult.body);
        }

        var parsed = parseMediaPlaylist(text, mediaPlaylistUrl);
        if ((!parsed.segments || parsed.segments.length === 0) && !parsed.initUrl)
            throw new Error('HLS audio playlist has no segments');

        var parts = [];
        if (parsed.initUrl)
            parts.push(await fetchStreamBytes(parsed.initUrl));

        for (var s = 0; s < parsed.segments.length; s++)
            parts.push(await fetchStreamBytes(parsed.segments[s]));

        return URL.createObjectURL(new Blob(parts, { type: 'audio/mp4' }));
    }

    // HTML5 audio + Web Audio need a same-origin (blob) URL: WebView2 origin is not
    // in server CORS, and crossOrigin=anonymous otherwise blocks canplay forever.
    // HLS music (m3u8) is materialized to a single fMP4 blob via authenticated HttpClient.
    K7.resolveAudioPlayableUrl = async function (url, mimeType) {
        if (!url || !isK7StreamResource(url))
            return url;

        for (var i = 0; i < 50 && !K7._windowsStreamFetchRef; i++)
            await new Promise(function (resolve) { setTimeout(resolve, 100); });

        if (!K7._windowsStreamFetchRef)
            throw new Error('Windows stream fetch bridge not ready');

        // GTK (WebKitGTK / GStreamer): blob: audio fails to parse; stream from the loopback
        // auth proxy instead (Range-capable), HLS audio keeps the blob path.
        if (window.K7_LINUX_GTK && !isHlsAudioUrl(url, mimeType)) {
            try {
                const local = await K7._windowsStreamFetchRef.invokeMethodAsync('GetLocalStreamUrlAsync', url);
                if (local)
                    return local;
            } catch (e) {
                console.warn('local stream proxy unavailable, falling back to blob', e);
            }
        }

        const result = await fetchStreamResult(url);
        const contentType = (result.contentType || '').toLowerCase();
        const bodyText = typeof result.body === 'string' ? result.body : '';
        const treatAsHls = isHlsAudioUrl(url, mimeType)
            || contentType.indexOf('mpegurl') !== -1
            || bodyText.indexOf('#EXTM3U') === 0;

        if (treatAsHls)
            return await materializeHlsAudioBlob(url, result);

        const bytes = bridgeRawBodyToBytes(result.body);
        if (!bytes || bytes.length === 0)
            throw new Error('Audio stream fetch returned empty body');

        const type = mimeType || result.contentType || 'audio/mpeg';
        const blob = new Blob([bytes], { type: type });
        return URL.createObjectURL(blob);
    };
})();
