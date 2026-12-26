// The number of stars in the GitHub badge. Asked once a day; without an answer the badge is just a link.
(async () => {
    const badges = document.querySelectorAll('a.stars'), key = 'k7-stars';
    const show = stars => {
        for (const badge of badges) {
            badge.querySelector('b').textContent = stars < 1000 ? stars : (stars / 1000).toFixed(1).replace('.0', '') + 'k';
            badge.querySelector('.count').hidden = false;
            badge.setAttribute('aria-label', document.documentElement.lang === 'fr' ? `GitHub, ${stars} étoiles` : `GitHub, ${stars} stars`);
        }
    };
    try {
        const known = JSON.parse(localStorage.getItem(key));
        if (known && Date.now() - known.at < 864e5) return show(known.stars);
        const answer = await fetch(badges[0].href.replace('https://github.com/', 'https://api.github.com/repos/'));
        const stars = (await answer.json()).stargazers_count;
        if (!Number.isInteger(stars)) return;
        show(stars);
        localStorage.setItem(key, JSON.stringify({ stars, at: Date.now() }));
    } catch { /* Offline or refused: no number. */ }
})();

// The language menu closes like any menu, keeps the section being read, and the choice is kept for the next visit.
(() => {
    const menu = document.querySelector('.languages');
    if (!menu) return;
    addEventListener('click', e => { if (!menu.contains(e.target)) menu.open = false; });
    menu.addEventListener('keydown', e => { if (e.key === 'Escape') { menu.open = false; menu.querySelector('summary').focus(); } });
    menu.querySelector('a:not([aria-current])').addEventListener('click', e => {
        e.currentTarget.hash = location.hash;
        try { localStorage.setItem('k7-language', e.currentTarget.lang); } catch { /* Storage refused: the browser decides next time. */ }
    });
})();
