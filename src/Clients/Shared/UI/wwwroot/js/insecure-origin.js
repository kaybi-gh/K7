// Browsers hide crypto.subtle on plain HTTP, except on localhost. The .NET 11 WebAssembly
// loader refuses to start without it, although the runtime only hashes with it for an optional
// cache that needs a secure origin anyway. Load this before blazor.web.js.
(function () {
    if (!window.crypto || window.crypto.subtle) return;

    Object.defineProperty(window.crypto, 'subtle', {
        configurable: true,
        value: {
            digest: function () {
                return Promise.reject(new Error('crypto.subtle needs HTTPS or localhost.'));
            }
        }
    });
})();
