// Plays a short part of one track at a time, for the pages of albums the server does not
// have. One audio element for the whole app: starting a preview stops the one before.
var _audio = null;

function release() {
    if (!_audio) return;
    _audio.onended = null;
    _audio.onerror = null;
    _audio.pause();
    _audio.removeAttribute('src');
    _audio.load();
    _audio = null;
}

// Resolves to true when the sound started. dotnetRef hears 'OnPreviewEnded' when the part
// played to its end and 'OnPreviewFailed' when it broke while playing.
export async function play(url, volume, dotnetRef) {
    release();
    var audio = new Audio();
    _audio = audio;
    audio.preload = 'auto';
    audio.volume = Math.min(1, Math.max(0, volume));
    audio.onended = function () {
        if (_audio !== audio) return;
        release();
        dotnetRef.invokeMethodAsync('OnPreviewEnded');
    };
    audio.onerror = function () {
        if (_audio !== audio) return;
        release();
        dotnetRef.invokeMethodAsync('OnPreviewFailed');
    };
    audio.src = url;
    try {
        await audio.play();
        return _audio === audio;
    } catch (e) {
        if (_audio === audio) release();
        return false;
    }
}

export function stop() {
    release();
}
