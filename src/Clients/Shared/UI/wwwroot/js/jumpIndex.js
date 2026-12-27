const _instances = new Map();

export function init(rootEl, dotnetRef) {
    if (!(rootEl instanceof Element) || _instances.has(rootEl)) return;

    let dragging = false;
    let lastLabel = null;
    // Where the drag started: the finger, and the scroll of the index at that time.
    let startY = 0;
    let startScroll = 0;

    function maxScroll() {
        return Math.max(0, rootEl.scrollHeight - rootEl.clientHeight);
    }

    function getLabelAtPoint(clientY) {
        const items = rootEl.querySelectorAll('.k7-jump-index-item');
        const bounds = rootEl.getBoundingClientRect();
        // Past an end of the index, the finger stays on its first or last letter.
        const y = Math.min(Math.max(clientY, bounds.top + 6), bounds.bottom - 6);
        for (const item of items) {
            const rect = item.getBoundingClientRect();
            if (y >= rect.top && y <= rect.bottom) {
                return item.textContent.trim();
            }
        }
        return null;
    }

    function pick(clientY) {
        const label = getLabelAtPoint(clientY);
        if (!label || label === lastLabel) return;
        lastLabel = label;
        dotnetRef.invokeMethodAsync('OnDragLabel', label);
    }

    // An index that scrolls slides under the finger: the top end always gives the first letter, the
    // bottom end the last one, and the letter picked first does not move away.
    function scrollWithFinger(clientY) {
        const max = maxScroll();
        if (max === 0) return;
        const bounds = rootEl.getBoundingClientRect();
        const span = clientY < startY ? startY - bounds.top : bounds.bottom - startY;
        const ratio = span <= 0 ? 0 : Math.min(1, Math.abs(clientY - startY) / span);
        rootEl.scrollTop = clientY < startY
            ? startScroll * (1 - ratio)
            : startScroll + (max - startScroll) * ratio;
    }

    function onPointerDown(e) {
        if (e.button !== 0 && e.pointerType === 'mouse') return;
        dragging = true;
        lastLabel = null;
        startY = e.clientY;
        startScroll = rootEl.scrollTop;
        rootEl.setPointerCapture(e.pointerId);
        pick(e.clientY);
        e.preventDefault();
    }

    function onPointerMove(e) {
        if (!dragging) return;
        scrollWithFinger(e.clientY);
        pick(e.clientY);
        e.preventDefault();
    }

    function onPointerUp() {
        if (!dragging) return;
        dragging = false;
        dotnetRef.invokeMethodAsync('OnDragEnd');
    }

    // Says which ends hide letters, for the fade of the style sheet.
    function markEnds() {
        const max = maxScroll();
        rootEl.toggleAttribute('data-more-above', max > 0 && rootEl.scrollTop > 1);
        rootEl.toggleAttribute('data-more-below', max > 0 && rootEl.scrollTop < max - 1);
    }

    rootEl.addEventListener('pointerdown', onPointerDown);
    rootEl.addEventListener('pointermove', onPointerMove);
    rootEl.addEventListener('pointerup', onPointerUp);
    rootEl.addEventListener('pointercancel', onPointerUp);
    rootEl.addEventListener('scroll', markEnds, { passive: true });

    const resizeObserver = new ResizeObserver(markEnds);
    resizeObserver.observe(rootEl);
    markEnds();

    _instances.set(rootEl, { onPointerDown, onPointerMove, onPointerUp, markEnds, resizeObserver });
}

export function dispose(rootEl) {
    const instance = _instances.get(rootEl);
    if (!instance) return;

    instance.resizeObserver.disconnect();
    rootEl.removeEventListener('pointerdown', instance.onPointerDown);
    rootEl.removeEventListener('pointermove', instance.onPointerMove);
    rootEl.removeEventListener('pointerup', instance.onPointerUp);
    rootEl.removeEventListener('pointercancel', instance.onPointerUp);
    rootEl.removeEventListener('scroll', instance.markEnds);
    _instances.delete(rootEl);
}
