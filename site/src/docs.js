(() => {
    if (innerWidth <= 800)
        document.querySelector('.menu').open = false;

    // Copy button above each code block.
    for (const pre of document.querySelectorAll('article pre')) {
        const wrapper = document.createElement('div');
        const button = document.createElement('button');
        wrapper.className = 'code';
        button.className = 'copy';
        button.type = 'button';
        button.textContent = 'Copy';
        button.onclick = async () => {
            await navigator.clipboard.writeText(pre.textContent.trimEnd());
            button.textContent = 'Copied';
            setTimeout(() => button.textContent = 'Copy', 1500);
        };
        pre.replaceWith(wrapper);
        wrapper.append(pre, button);
    }

    // The section being read, in the table of contents.
    const links = [...document.querySelectorAll('.toc a')];
    const headings = links.map(a => document.getElementById(decodeURIComponent(a.hash.slice(1))));
    const follow = () => {
        let current = -1;
        headings.forEach((h, i) => { if (h && h.getBoundingClientRect().top < 120) current = i; });
        links.forEach((a, i) => a.classList.toggle('on', i === current));
    };
    addEventListener('scroll', follow, { passive: true });
    follow();

    // Search: every section of every guide, loaded on first use.
    const input = document.getElementById('search');
    const results = document.getElementById('results');
    const plain = text => text.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');
    let index;
    const load = () => index ??= fetch('search.json').then(r => r.json()).then(list => list.map(s => ({ ...s, ph: plain(s.p + ' ' + s.h), pt: plain(s.t) })));
    const close = () => results.hidden = true;

    input.addEventListener('focus', load);
    input.addEventListener('input', async () => {
        const words = plain(input.value).split(/\s+/).filter(Boolean);
        if (!words.length)
            return close();
        const sections = await load();
        const found = sections
            .map(s => ({ s, score: words.every(w => s.ph.includes(w) || s.pt.includes(w)) ? words.reduce((n, w) => n + (s.ph.includes(w) ? 10 : 1), 0) : 0 }))
            .filter(r => r.score).sort((a, b) => b.score - a.score).slice(0, 12);
        results.replaceChildren(...found.map(({ s }) => {
            const a = document.createElement('a');
            const page = document.createElement('small');
            const title = document.createElement('b');
            const extract = document.createElement('span');
            const at = Math.max(0, s.pt.indexOf(words[0]));
            const start = Math.max(0, at - 50);
            a.href = s.u;
            page.textContent = s.p;
            title.textContent = s.h;
            extract.textContent = (start ? '... ' : '') + s.t.slice(start, start + 150);
            a.append(page, title, extract);
            return a;
        }));
        if (!found.length) {
            const p = document.createElement('p');
            p.textContent = 'Nothing found. Try another word.';
            results.append(p);
        }
        results.hidden = false;
    });
    document.addEventListener('keydown', e => {
        if (e.key === '/' && !/INPUT|TEXTAREA/.test(document.activeElement.tagName)) { e.preventDefault(); input.focus(); }
        if (e.key === 'Escape') { close(); input.blur(); }
        if (e.key === 'Enter' && document.activeElement === input) results.querySelector('a')?.click();
        const items = [input, ...results.querySelectorAll('a')];
        const i = items.indexOf(document.activeElement);
        if (!results.hidden && i >= 0 && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
            e.preventDefault();
            items[Math.min(items.length - 1, Math.max(0, i + (e.key === 'ArrowDown' ? 1 : -1)))].focus();
        }
    });
    document.addEventListener('click', e => { if (!e.target.closest('.search') || e.target.closest('#results a')) close(); });
})();
