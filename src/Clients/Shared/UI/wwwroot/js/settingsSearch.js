const REVEAL_TIMEOUT_MS = 8000;
const HIGHLIGHT_MS = 2600;

let shortcut = null;
let clearFirst = null;
let cancelReveal = null;

export function listen(dotnet) {
    unlisten();
    shortcut = e => {
        // The arrows move over the results, not the caret in the field.
        if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && e.target.closest?.('.settings-search input'))
            e.preventDefault();

        if (!(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey || e.key.toLowerCase() !== 'k')
            return;

        e.preventDefault();
        dotnet.invokeMethodAsync('OnShortcut');
    };
    document.addEventListener('keydown', shortcut);

    // Escape empties the search first, then closes it. On the window: before the dialogs see it.
    clearFirst = e => {
        const input = e.key === 'Escape' && e.target.closest?.('.settings-search') && document.querySelector('.settings-search input');
        if (!input || !input.value || input.hasAttribute('data-sn-editing'))
            return;

        e.preventDefault();
        e.stopImmediatePropagation();
        input.value = '';
        input.dispatchEvent(new Event('input', { bubbles: true }));
        input.focus();
    };
    window.addEventListener('keydown', clearFirst, true);
    return shortcutLabel();
}

// The keys to show next to the search, where there is a keyboard: null on a phone or a TV.
function shortcutLabel() {
    if (document.documentElement.classList.contains('platform-tv')
        || !window.matchMedia('(hover: hover) and (pointer: fine)').matches)
        return null;
    return /Mac/.test(navigator.platform) ? '\u2318K' : 'Ctrl+K';
}

export function unlisten() {
    if (shortcut)
        document.removeEventListener('keydown', shortcut);

    if (clearFirst)
        window.removeEventListener('keydown', clearFirst, true);

    shortcut = null;
    clearFirst = null;
    cancelReveal?.();
}

export function showResult(id) {
    document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
}

// The page loads its settings before it draws their rows: wait for the row, then show it.
export function reveal(id) {
    cancelReveal?.();
    if (show(id))
        return;

    const observer = new MutationObserver(() => {
        if (show(id))
            cancelReveal?.();
    });
    const timer = setTimeout(() => cancelReveal?.(), REVEAL_TIMEOUT_MS);
    cancelReveal = () => {
        observer.disconnect();
        clearTimeout(timer);
        cancelReveal = null;
    };
    observer.observe(document.body, { childList: true, subtree: true });
}

function show(id) {
    const row = document.getElementById(id);
    if (!row)
        return false;

    row.scrollIntoView({ block: 'center' });
    row.classList.remove('setting-target');
    void row.offsetWidth;
    row.classList.add('setting-target');
    setTimeout(() => row.classList.remove('setting-target'), HIGHLIGHT_MS);
    row.querySelector('input, select, button, [tabindex="0"]')?.focus({ preventScroll: true });
    return true;
}
