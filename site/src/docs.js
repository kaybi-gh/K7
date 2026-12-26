(() => {
    const french = document.documentElement.lang === 'fr';

    // On a narrow screen the spaces and their pages are a menu behind a button.
    const burger = document.getElementById('burger'), drawer = document.getElementById('drawer');
    const fold = open => { burger.setAttribute('aria-expanded', open); drawer.classList.toggle('open', open); };
    burger.addEventListener('click', () => fold(burger.getAttribute('aria-expanded') !== 'true'));
    addEventListener('click', e => { if (!burger.contains(e.target) && !drawer.contains(e.target)) fold(false); });
    addEventListener('keydown', e => { if (e.key === 'Escape' && drawer.classList.contains('open')) { fold(false); burger.focus(); } });

    // Copy button above each code block.
    for (const pre of document.querySelectorAll('article pre:not(.console)')) {
        const wrapper = document.createElement('div');
        const button = document.createElement('button');
        wrapper.className = 'code';
        button.className = 'copy';
        button.type = 'button';
        button.textContent = french ? 'Copier' : 'Copy';
        button.onclick = async () => {
            await navigator.clipboard.writeText(pre.textContent.trimEnd());
            button.textContent = french ? 'Copié' : 'Copied';
            setTimeout(() => button.textContent = french ? 'Copier' : 'Copy', 1500);
        };
        pre.replaceWith(wrapper);
        wrapper.append(pre, button);
    }

    // Tabs: one button per case. The choice is kept from one page to the next.
    for (const box of document.querySelectorAll('article .tabs')) {
        const tabs = [...box.querySelectorAll(':scope > .tab')], bar = document.createElement('div');
        const show = title => tabs.forEach((tab, i) => {
            tab.hidden = tab.dataset.title !== title;
            bar.children[i].setAttribute('aria-pressed', !tab.hidden);
        });
        bar.className = 'choices';
        bar.append(...tabs.map(tab => {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = tab.dataset.title;
            button.onclick = () => { show(tab.dataset.title); localStorage.setItem('k7-docs-tab', tab.dataset.title); };
            return button;
        }));
        box.prepend(bar);
        const last = localStorage.getItem('k7-docs-tab');
        show(tabs.some(t => t.dataset.title === last) ? last : tabs[0].dataset.title);
    }

    // A picture opens full size above the page.
    const viewer = document.createElement('dialog');
    viewer.className = 'viewer';
    viewer.onclick = () => viewer.close();
    document.body.append(viewer);
    for (const link of document.querySelectorAll('figure > a'))
        link.addEventListener('click', e => {
            if (e.ctrlKey || e.metaKey || e.shiftKey) return;
            e.preventDefault();
            const picture = link.firstElementChild.cloneNode();
            picture.loading = 'eager';
            viewer.replaceChildren(picture);
            viewer.showModal();
        });

    // The brand page: a color is copied, a drawing is saved as a large picture.
    for (const button of document.querySelectorAll('[data-color]'))
        button.onclick = async () => {
            const code = button.querySelector('code');
            await navigator.clipboard.writeText(button.dataset.color);
            code.textContent = french ? 'Copié' : 'Copied';
            setTimeout(() => code.textContent = button.dataset.color, 1500);
        };
    for (const button of document.querySelectorAll('[data-png]'))
        button.onclick = async () => {
            const drawing = new Image(), canvas = document.createElement('canvas'), link = document.createElement('a');
            drawing.src = button.dataset.png;
            await drawing.decode();
            canvas.width = 2048;
            canvas.height = Math.round(2048 * drawing.naturalHeight / drawing.naturalWidth);
            canvas.getContext('2d').drawImage(drawing, 0, 0, canvas.width, canvas.height);
            link.href = canvas.toDataURL('image/png');
            link.download = button.dataset.png.split('/').pop().replace('.svg', '.png');
            link.click();
        };

    // The section being read, in the table of contents.
    const links = [...document.querySelectorAll('.toc a')];
    const headings = links.map(a => document.getElementById(decodeURIComponent(a.hash.slice(1))));
    const follow = () => {
        let current = -1;
        headings.forEach((h, i) => { if (h && h.getBoundingClientRect().top < 160) current = i; });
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
            p.textContent = french ? 'Aucun résultat. Essayez un autre mot.' : 'Nothing found. Try another word.';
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
    // A link to a folded question opens it.
    const unfold = () => { const fold = document.getElementById(decodeURIComponent(location.hash.slice(1))); if (fold?.tagName === 'DETAILS') { fold.open = true; fold.scrollIntoView(); } };
    addEventListener('hashchange', unfold);
    unfold();
    document.addEventListener('click', e => { if (!e.target.closest('.search') || e.target.closest('#results a')) close(); });
})();
