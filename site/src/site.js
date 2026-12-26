(() => {
    const root = document.currentScript.dataset.root;
    const $ = id => document.getElementById(id);
    const t = JSON.parse($('text').textContent);
    const still = matchMedia('(prefers-reduced-motion: reduce)');
    const make = (tag, className, text) => {
        const e = document.createElement(tag);
        if (className) e.className = className;
        if (text !== undefined) e.textContent = text;
        return e;
    };

    const clamp = v => Math.min(1, Math.max(0, v));
    const mix = (a, b, v) => a + (b - a) * v;

    /* ---------- Table of contents ---------- */
    const links = [...$('toc').querySelectorAll('a[href^="#"]')];
    const sections = links.map(a => a.hash === '#top' ? document.body : document.querySelector(a.hash));
    let current = -1;
    function spy() {
        const line = innerHeight * .35;
        let i = sections.findLastIndex(s => s.getBoundingClientRect().top <= line);
        if (scrollY > 0 && scrollY + innerHeight >= document.documentElement.scrollHeight - 2) i = sections.length - 1;
        if (i === current) return;
        current = i;
        links.forEach((a, n) => n === i ? a.setAttribute('aria-current', 'true') : a.removeAttribute('aria-current'));
    }
    addEventListener('scroll', spy, { passive: true });
    addEventListener('resize', spy);
    spy();
    // On a narrow screen the list is a menu behind a button.
    const burger = $('burger');
    const fold = open => { burger.setAttribute('aria-expanded', open); $('toc').classList.toggle('open', open); };
    burger.addEventListener('click', () => fold(burger.getAttribute('aria-expanded') !== 'true'));
    addEventListener('click', e => { if (!burger.contains(e.target) && (!$('toc').contains(e.target) || e.target.closest('a'))) fold(false); });
    addEventListener('keydown', e => { if (e.key === 'Escape' && $('toc').classList.contains('open')) { fold(false); burger.focus(); } });
    // Not before: an address with a section must open right on it.
    addEventListener('load', () => setTimeout(() => document.documentElement.classList.add('loaded'), 100));

    /* ---------- Layouts: one screen, three styles ---------- */
    const lookTabs = [...document.querySelectorAll('#looks [data-look]')];
    lookTabs.forEach(b => b.addEventListener('click', () => lookTabs.forEach(x => {
        x.setAttribute('aria-pressed', x === b);
        $('look-' + x.dataset.look).hidden = x !== b;
    })));
    document.querySelectorAll('.look').forEach(look => {
        const pictures = [...look.querySelectorAll('img')], styles = [...look.querySelectorAll('.styles button')];
        styles.forEach((b, n) => b.addEventListener('click', () => {
            styles.forEach(x => x.setAttribute('aria-pressed', x === b));
            pictures.forEach((x, i) => x.classList.toggle('open', i === n));
        }));
    });

    /* ---------- Screenshots ---------- */
    const shotButtons = [...document.querySelectorAll('#shots [data-shot]')];
    shotButtons.forEach(b => b.addEventListener('click', () => {
        shotButtons.forEach(x => x.setAttribute('aria-pressed', x === b));
        document.querySelectorAll('#shots img').forEach(img => { img.src = img.src.replace(/(tv|phone)-[a-z]+-/, `$1-${b.dataset.shot}-`); });
    }));

    /* ---------- Federation ---------- */
    // Two houses, each with a shelf of tapes in its own color. Once linked, each shelf also shows the tapes of the other:
    // the copies leave from the originals, which stay where they are.
    const shelves = $('shelves'), linked = $('linked');
    let seed = 7;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    const sides = ['you', 'friends'], rowCount = 3, perRow = 4;
    const spines = Object.fromEntries(sides.map(side => [side, Array.from({ length: rowCount * perRow }, () => ({
        width: 5 + random(), height: 84 + random() * 7, shade: Math.floor(random() * 4)
    }))]));
    // Half a row for each side: once mixed, the shelf is just full.
    for (const list of Object.values(spines))
        for (let r = 0; r < rowCount; r++) {
            const row = list.slice(r * perRow, (r + 1) * perRow), total = row.reduce((sum, s) => sum + s.width, 0);
            row.forEach(s => { s.width *= 49.5 / total; });
        }
    const spine = (side, s) => {
        const e = make('i', `spine ${side} s${s.shade}`);
        e.style.cssText = `width:${s.width.toFixed(2)}%;height:${s.height.toFixed(1)}%`;
        return e;
    };
    const own = [], lent = [];
    for (const side of sides) {
        const other = sides.find(x => x !== side), rack = shelves.querySelector(`.${side} .rack`);
        for (let r = 0; r < rowCount; r++) {
            const row = make('div', 'row');
            const mine = [], theirs = [];
            for (let i = r * perRow; i < (r + 1) * perRow; i++) {
                mine.push(own[own.push({ e: spine(side, spines[side][i]), side, i }) - 1]);
                theirs.push(lent[lent.push({ e: spine(other, spines[other][i]), side: other, i }) - 1]);
            }
            for (const x of theirs) x.e.classList.add('lent');
            // An uneven mix, always the same.
            while (mine.length || theirs.length)
                row.append((random() * (mine.length + theirs.length) < mine.length ? mine : theirs).shift().e);
            rack.append(row);
        }
    }
    const original = x => own.find(o => o.side === x.side && o.i === x.i).e;
    const glide = 'cubic-bezier(.4,0,.2,1)';
    // The neighbours slide to their new place instead of jumping.
    function rearrange(on) {
        const before = own.map(x => x.e.getBoundingClientRect().left);
        shelves.classList.toggle('mixed', on);
        if (still.matches) return;
        own.forEach((x, n) => {
            const move = before[n] - x.e.getBoundingClientRect().left;
            if (move) x.e.animate([{ transform: `translateX(${move}px)` }, { transform: 'none' }], { duration: 700, easing: glide });
        });
    }
    function travel(on) {
        const flights = lent.map(x => {
            const to = x.e.getBoundingClientRect(), from = original(x).getBoundingClientRect();
            const dx = from.left - to.left, dy = from.top - to.top;
            // A long arc over the town that lies between the two houses.
            const lift = Math.abs(dx) * .3 + 30 + (x.i % perRow) * 16, spin = dx > 0 ? -1 : 1;
            // Where the houses are one above the other, the tapes go down on one side and up on the other.
            const bow = Math.abs(dy) > Math.abs(dx) ? (dy > 0 ? -1 : 1) * (50 + (x.i % perRow) * 16) : 0;
            const arc = Array.from({ length: 13 }, (_, n) => {
                const left = 1 - n / 12, up = 4 * left * (1 - left);
                return { transform: `translate(${dx * left + bow * up}px, ${dy * left - lift * up}px) rotate(${spin * 50 * up * (left - .35)}deg)`, zIndex: 3 };
            });
            return x.e.animate(on ? arc : arc.reverse(),
                { duration: 1700, delay: (x.i % perRow) * 300 + Math.floor(x.i / perRow) * 100, easing: 'cubic-bezier(.45,0,.55,1)', fill: 'both' });
        });
        return Promise.all(flights.map(f => f.finished)).then(() => flights);
    }
    let moving = false, mixed = false;
    async function follow() {
        $('fed-status').textContent = linked.checked ? t.fedOn : t.fedOff;
        if (moving) return;
        moving = true;
        while (mixed !== linked.checked) {
            mixed = linked.checked;
            if (mixed) rearrange(true);
            if (!still.matches) (await travel(mixed)).forEach(f => f.cancel());
            if (!mixed) rearrange(false);
        }
        moving = false;
    }
    linked.checked = false;
    $('fed-status').textContent = t.fedOff;
    // Turns on once by itself when the shelves come into view, then the switch is for the visitor.
    let start;
    const seen = new IntersectionObserver(entries => {
        if (!entries.some(e => e.isIntersecting)) return;
        seen.disconnect();
        start = setTimeout(() => { linked.checked = true; follow(); }, 900);
    }, { rootMargin: '-15% 0px -35% 0px' });
    linked.addEventListener('change', () => { clearTimeout(start); seen.disconnect(); follow(); });
    seen.observe(shelves.querySelector('.rack .row'));

    /* ---------- Requests ---------- */
    // The child misses a tape, asks for it, a parent accepts, and it lands on the shelf. The drawing follows data-step.
    const asking = $('asking'), lengths = [2200, 2400, 1700, 2200];
    let next;
    function tell(step) {
        clearTimeout(next);
        asking.dataset.step = step;
        $('ask-status').textContent = t.asking[step];
        $('ask').classList.toggle('waiting', step < lengths.length);
        $('ask').disabled = step < lengths.length;
        if (step < lengths.length) next = setTimeout(() => tell(step + 1), lengths[step]);
    }
    $('ask').addEventListener('click', () => tell(0));
    if (still.matches) tell(lengths.length);
    else {
        $('ask-status').textContent = t.asking[0];
        const came = new IntersectionObserver(entries => {
            if (!entries.some(e => e.isIntersecting)) return;
            came.disconnect();
            tell(0);
        }, { threshold: .6 });
        came.observe(asking);
    }

    /* ---------- Social ---------- */
    $('reveal').addEventListener('click', e => {
        const review = e.target.closest('.review');
        review.classList.remove('hushed');
        review.querySelector('.spoiler').remove();
    });

    /* ---------- Themes: same derivation as ThemeCssBuilder ---------- */
    const themes = JSON.parse($('themes-data').textContent);
    const light = hex => {
        const c = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255).map(v => v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4);
        return .2126 * c[0] + .7152 * c[1] + .0722 * c[2];
    };
    const contrast = (a, b) => (Math.max(light(a), light(b)) + .05) / (Math.min(light(a), light(b)) + .05);
    const blend = (a, b, v) => '#' + [1, 3, 5].map(i => Math.round(mix(parseInt(a.slice(i, i + 2), 16), parseInt(b.slice(i, i + 2), 16), v)).toString(16).padStart(2, '0')).join('');
    const page = document.documentElement;
    let theme = themes[0];
    function applyTheme(accent) {
        const c = theme.colors;
        let text = accent ?? c.accentText;
        for (let i = 0; accent && i < 20 && contrast(text, c.background) < 4.5; i++)
            text = blend(text, theme.dark ? '#ffffff' : '#000000', .12);
        const values = {
            bg: c.background, drawer: `color-mix(in srgb, ${c.background} 65%, ${c.surface})`, 'surface-hover': `color-mix(in srgb, ${c.text} 6%, transparent)`, surface: c.surface, 'surface-2': c.surfaceAlt, text: c.text, 'text-secondary': c.textSecondary, 'text-muted': c.textMuted,
            accent: accent ?? c.accent, 'accent-hover': `color-mix(in srgb, ${accent ?? c.accent} 82%, #fff)`, 'accent-fg': accent ? (light(accent) > .18 ? '#241a0c' : '#ffffff') : c.onAccent, 'accent-text': text,
            border: `color-mix(in srgb, ${text} 26%, transparent)`, 'border-subtle': `color-mix(in srgb, ${text} 13%, transparent)`
        };
        for (const [name, value] of Object.entries(values)) page.style.setProperty('--color-' + name, value);
        page.dataset.theme = theme.dark ? 'default-dark' : 'default-light';
        $('accent').value = accent ?? c.accent;
        themeButtons.forEach((b, i) => b.setAttribute('aria-pressed', themes[i] === theme));
    }
    const themeButtons = themes.map(x => {
        const b = make('button'), swatch = make('i');
        b.type = 'button';
        swatch.style.cssText = `background:${x.colors.background};--b:${x.colors.surfaceAlt};--c:${x.colors.accent}`;
        b.append(swatch, x.name);
        b.onclick = () => { theme = x; applyTheme(); };
        return b;
    });
    $('theme-list').append(...themeButtons);
    $('accent').addEventListener('input', e => applyTheme(e.target.value));
    applyTheme();
})();
