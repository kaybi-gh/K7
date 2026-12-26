// The banner: one story (a child, a tape, the television, sleep), drawn in scenes/salon.svg.
(() => {
    const $ = id => document.getElementById(id);
    const still = matchMedia('(prefers-reduced-motion: reduce)');
    const clamp = v => Math.min(1, Math.max(0, v));
    const ease = v => v * v * (3 - 2 * v);
    const part = (t, from, to) => clamp((t - from) / (to - from));
    const step = (t, from, to) => ease(part(t, from, to));
    const arc = v => 4 * v * (1 - v);
    // Someone who watches a film: still for a moment, then the head settles a little differently. Between -1 and 1.
    const settle = (t, who, every) => {
        const at = t / every + who * .37, n = Math.floor(at), pick = k => { const v = Math.sin(k * 127.1 + who * 311.7) * 43758.5453; return (v - Math.floor(v)) * 2 - 1; };
        return mix(pick(n - 1), pick(n), step(at - n, 0, .6));
    };
    const mix = (a, b, v) => a + (b - a) * v;
    const blend = (a, b, v) => '#' + [1, 3, 5].map(i => Math.round(mix(parseInt(a.slice(i, i + 2), 16), parseInt(b.slice(i, i + 2), 16), v)).toString(16).padStart(2, '0')).join('');
    const scene = $('scene'), banner = $('banner'), button = $('tape');

    const q = s => scene.querySelector(s);
    // Writes only what changed: an untouched drawing is not painted again.
    const set = (e, name, value) => {
        if (typeof e === 'string') { scene.querySelectorAll(e).forEach(x => set(x, name, value)); return; }
        if (e.getAttribute(name) !== String(value)) e.setAttribute(name, value);
    };
    const move = (s, value) => set(s, 'transform', value);
    const fade = (s, value) => set(s, 'opacity', value);
    const text = (s, value) => { const e = q(s); if (e.textContent !== value) e.textContent = value; };

    // Shows the whole width of a scene when the banner is wide enough. Otherwise follows a point.
    function camera(aspect, { top, height, full, center, focus, from, to }) {
        const width = height * aspect;
        const x = width >= full ? center : Math.min(Math.max(focus, from + width / 2), to - width / 2);
        return [x - width / 2, top, width, height];
    }

    /* ---------- The living room, seen from the side ---------- */
    const salon = {
        view(aspect, t) {
            // Always the same height: a very wide screen shows more wall, a narrow one follows the child to the television.
            const height = 970, focus = mix(800, 2118, step(t, 3, 6.4));
            return camera(aspect, { top: 1000 - height, height, full: 2700, center: 1400, focus, from: 60, to: 2700 });
        },
        // On tiptoe on the stool: a first try is too short, the second one gets the tape.
        reach(t) {
            const first = arc(part(t, .2, 1.3)) * .7, second = step(t, 1.4, 2.1), up = Math.max(first, second), got = step(t, 2.35, 2.9);
            const wobble = Math.sin(t * 7.5) * (.35 + up);
            // The stool rocks from one foot to the other, and the child with it.
            const rock = wobble * .9, foot = rock < 0 ? 716 : 882;
            move('.stool', `rotate(${rock} ${foot} 826)`);
            move('.reach', `rotate(${rock} ${foot} 826) translate(796 ${704 - up * 4}) rotate(${-5.5 * up - wobble * 1.2 + got * 3})`);
            move('.grab', `rotate(${mix(-62, 0, up)} -26 -204)`);
            move('.balance', `rotate(${mix(34, -16, up) + wobble * 9} 26 -204)`);
            move('.lifted', `rotate(${-3 - 17 * up - wobble * 3} 22 -124)`);
            move('.reach-head', `translate(6 0) rotate(${mix(0, 9, up)} 0 -250)`);
            const touch = step(t, 2.05, 2.2) * (1 - got);
            move('.taken', `translate(${696 + got * 4} ${331 - touch * 3 + got * 12}) rotate(${Math.sin(t * 22) * 2 * touch - 13 * got} 0 47)`);
        },
        draw(t) {
            // Plain cuts: the shelf, the walk up to the plant, the recorder, the sofa.
            const pose = t < 3 ? 'reach' : t < 5.2 ? 'walk' : t < 7.1 ? 'kneel' : 'seated';
            for (const name of ['reach', 'walk', 'kneel', 'seated']) fade('.' + name, name === pose ? 1 : 0);
            fade('.taken', pose === 'reach' ? 1 : 0);
            this.reach(Math.min(t, 3));
            if (pose !== 'reach') move('.stool', 'rotate(0 716 826)');

            const x = mix(1010, 1900, part(t, 3, 5.2)), steps = (x - 1010) * .048;
            move('.walk', `translate(${x} 812)`);
            move('.front', `rotate(${Math.sin(steps) * 26} 0 -124)`);
            move('.back', `rotate(${-Math.sin(steps) * 26} 0 -124)`);
            move('.body', `translate(0 ${-Math.abs(Math.cos(steps)) * 7})`);

            const insert = step(t, 5.9, 6.5);
            move('.held', `translate(0 ${-162 - insert * 2}) scale(1 ${1 - insert * .6}) translate(0 162)`);
            fade('.held', t > 6.56 ? 0 : 1);
            fade('.slot', t > 6.5 ? .9 : 0);

            this.evening(t);
            this.parents(t);
        },
        // They look at the child who comes with a tape, then at the child who sleeps. All three move closer during the film, then the remote ends it.
        parents(t) {
            // The mother sees the child first and keeps looking, the father only has a glance, later.
            const looks = step(t, 3.3, 4.3) * (1 - step(t, 6.1, 7.1)), glance = step(t, 4.5, 5) * (1 - step(t, 5.5, 6.1)), sleeps = step(t, 10, 11), hug = step(t, 7.7, 9.7), hold = step(t, 9.2, 10.1);
            const watching = step(t, .2, 1) * (1 - step(t, 10, 10.6));
            move('.mum', `rotate(${-6 * looks + 8 * sleeps + 6 * hug + watching * settle(t, 2, .95) * 2} 1870 790)`);
            const arm = step(t, 10, 10.55) * (1 - step(t, 11.3, 12)), press = arc(part(t, 10.6, 10.95));
            move('.mum-side', `translate(${95 * hug} 0)`);
            move('.dad-side', `translate(${-105 * hug} 0)`);
            // The arm of the father comes out from behind him, around the child.
            move('.hug', `translate(${150 * (1 - hold)} 0)`);
            fade('.hug', t > 9.2 ? 1 : 0);
            fade('.hug-light', step(t, 9.9, 10.3));
            move('.dad', `rotate(${-3.5 * glance - 13 * hug + 7 * arm + watching * settle(t, 36, 1.1) * 1.8} 2352 780)`);
            // The arm comes up from behind the sofa, already bent.
            move('.upper-arm', `translate(2438 ${832 + 270 * (1 - arm)}) rotate(-124)`);
            move('.forearm', `translate(0 78) rotate(${mix(-44, -62, arm) - 8 * press})`);
            fade('.arm-light', step(arm, .7, 1));
            fade('.diode', press);
        },
        // The whole evening in fast forward: a day at sea on the screen, the clock, the window. K7 comes last.
        day: [[0, '#a9dcdc', '#3f9aa0', .85], [.3, '#d6f0ee', '#55b0b2', 1], [.52, '#f0914a', '#a8553f', .7], [.7, '#5a4080', '#2b2a55', .35], [1, '#141a36', '#0f1630', .2]],
        evening(t) {
            const on = step(t, 7.1, 7.4), f = part(t, 7.4, 10.8), sleep = step(t, 9.7, 10.7);
            // The film gives way to an empty screen, then the symbol slowly lights up.
            const tube = step(t, 10.8, 11.2), k7 = step(t, 11.2, 12.9);
            const next = Math.max(1, this.day.findIndex(d => d[0] >= f)), [from, to] = [this.day[next - 1], this.day[next]], v = part(f, from[0], to[0]);
            const sky = blend(from[1], to[1], v), bright = mix(from[3], to[3], v);

            fade('.halo', 1 - on);
            // The room gets darker with the hour. Nothing darkens once K7 is there: it only brings light.
            const late = step(f, .05, .92);
            fade('.night', on * mix(mix(.5, .8, late) - .06 * bright, .74, k7));
            fade('.light', on * mix(mix(.35, 1, bright), 1, k7));
            set('#glow stop', 'stop-color', blend(sky, '#ffc56b', k7));
            // The symbol only lights the heads and what is next to the television.
            fade('.halo-tv', mix(1, .6, k7));
            fade('.corner', on * mix(.2, 1, late));
            fade('.screen', on);
            fade('.films', 1 - tube);
            fade('.k7', tube);
            fade('.symbol', k7);

            set('.sky', 'fill', sky);
            set('.sea', 'fill', blend(from[2], to[2], v));
            fade('.films .stars', step(f, .65, .85));
            move('.sun', `translate(${mix(20, 226, f / .6)} ${150 - Math.sin(Math.min(1.06, f / .6) * Math.PI) * 112})`);
            move('.moon', `translate(${mix(30, 190, part(f, .62, 1))} ${150 - Math.sin(part(f, .62, 1) * Math.PI * .6) * 104})`);
            scene.querySelectorAll('.cloud').forEach((cloud, i) => move(cloud, `translate(${(f * (900 + i * 340) + i * 190) % 400 - 110} ${58 + i * 30})`));
            // It starts in the middle and crosses again: the film ends when it has left the screen.
            move('.boat', `translate(${mix(-50, 314, (f * 1.5 + .5) % 1)} ${142 + Math.sin(f * 46) * 5}) rotate(${Math.sin(f * 38) * 5})`);
            move('.waves', `translate(${-(f * 1300) % 88} ${Math.sin(f * 60) * 3})`);
            move('.tracking', `translate(0 ${(f * 700) % 260 - 20})`);
            fade('.late', step(f, .1, .75));

            // From 20:30 to 23:00.
            const minutes = 1230 + f * 150, shown = Math.floor(minutes / 5) * 5;
            move('.minutes', `rotate(${minutes % 60 * 6})`);
            move('.hours', `rotate(${minutes % 720 / 2})`);
            text('.clock', `${Math.floor(shown / 60)}:${String(shown % 60).padStart(2, '0')}`);

            const restless = step(t, 7.3, 7.8) * (1 - step(t, 9.4, 10)) * settle(t, 1, .75) * 2.2;
            move('.nod', `rotate(${restless - 24 * sleep} 2105 830) translate(${-10 * sleep} ${6 * sleep})`);
        },
    };

    /* ---------- Playback ---------- */
    const asked = new URLSearchParams(location.search);
    const duration = 13;
    let time = 0, direction = 1, running = false, last = 0;

    // Seen to its end in the last 30 days: the page opens on the last picture. Replay stays there.
    const key = 'k7-scene';
    const seen = () => {
        try { return Date.now() - Number(localStorage.getItem(key)) < 30 * 864e5; }
        catch { return false; }
    };
    const remember = () => {
        try { localStorage.setItem(key, Date.now()); }
        catch { /* Storage refused: it plays again next time. */ }
    };

    function frame() {
        const label = running ? button.dataset.pause : time >= duration ? button.dataset.replay : button.dataset.play;
        if (button.lastChild.textContent !== label) button.lastChild.textContent = label;
        // The button only shows up when there is something to do with it. The keyboard always finds it.
        banner.dataset.state = running ? 'playing' : time >= duration ? 'ended' : time > 0 ? 'paused' : 'ready';
        $('progress').style.transform = `scaleX(${time / duration})`;
        set(scene, 'viewBox', salon.view(scene.clientWidth / scene.clientHeight, time).map(v => v.toFixed(2)).join(' '));
        salon.draw(time);
    }

    function tick(now) {
        if (!running) return;
        // A hidden tab stops the frames: do not jump ahead when it comes back.
        // The first frame may carry a time from before the click: never count backwards.
        time += Math.min(.25, Math.max(0, now - last) / 1000) * (direction > 0 ? 1 : -6);
        last = now;
        if (time <= 0) { time = 0; direction = 1; }
        if (time >= duration && direction > 0) {
            time = duration;
            running = false;
            remember();
        }
        frame();
        if (visible) requestAnimationFrame(tick);
    }

    function start() {
        running = true;
        last = performance.now();
        requestAnimationFrame(tick);
    }

    let visible = true;
    const toggle = () => {
        if (running) { running = false; return frame(); }
        if (time >= duration) direction = -1;
        start();
        frame();
    };
    button.addEventListener('click', toggle);
    // A click on the drawing stops it, and starts it again.
    scene.addEventListener('click', () => { if (time < duration) toggle(); });
    addEventListener('resize', frame);

    // Nothing moves while the banner is out of sight.
    new IntersectionObserver(([entry]) => {
        const back = entry.isIntersecting && !visible;
        visible = entry.isIntersecting;
        if (back && running) start();
    }).observe(banner);

    // ?at=4.5 stops on one moment, to check a drawing.
    if (asked.has('at')) time = Number(asked.get('at'));
    else if (still.matches || seen()) time = duration;
    frame();
    if (!still.matches && !asked.has('at')) setTimeout(() => { if (!running && time === 0) start(); }, 900);
})();
