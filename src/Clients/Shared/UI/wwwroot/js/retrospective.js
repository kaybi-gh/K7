// Starts the extract of a retrospective slide at the volume of its slider. Called again with
// the same element, it only moves the volume.
export function play(audio, volume) {
    if (!audio) {
        return;
    }

    audio.volume = Math.min(1, Math.max(0, volume));
    if (audio.paused) {
        var started = audio.play();
        if (started && typeof started.catch === 'function') {
            // A browser that refuses to start sound leaves the slide silent.
            started.catch(function () { });
        }
    }
}
