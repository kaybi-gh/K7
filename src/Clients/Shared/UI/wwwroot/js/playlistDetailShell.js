const _instances = new Map();
const CompactOn = 40;
const CompactOff = 8;
const CompactClass = 'is-header-compact';
const CompactHeaderPx = 72;
const SettleMs = 180;
const ShortLandscapeQuery = '(orientation: landscape) and (max-height: 600px)';
const ScrollerSelector = [
    '.k7-virtual-grid',
    '.k7-virtual-list',
    '.k7-data-table-scroll',
    '.browse-view-table',
    '.browse-view-list',
    '.browse-view-simple-grid',
    '.browse-view-grid'
].join(', ');

function isShortLandscape() {
    return window.matchMedia(ShortLandscapeQuery).matches;
}

function headerEl(pageEl) {
    return pageEl.querySelector('.list-page-header');
}

// The page scrolls as a whole (album, playlist): its header leaves with the content. Null when
// the list has a scroller of its own (collection).
function scrollingPage(pageEl) {
    return pageEl.querySelector('.list-page:not(.list-page--own-scroller)');
}

function canScroll(el) {
    if (!(el instanceof Element))
        return false;
    var overflowY = window.getComputedStyle(el).overflowY;
    if (overflowY !== 'auto' && overflowY !== 'scroll' && overflowY !== 'overlay')
        return false;
    return el.scrollHeight > el.clientHeight;
}

function findScroller(pageEl, eventTarget) {
    if (pageEl.classList.contains('page-scrollable'))
        return pageEl;

    if (eventTarget instanceof Element
        && eventTarget !== pageEl
        && pageEl.contains(eventTarget)
        && canScroll(eventTarget))
        return eventTarget;

    var page = scrollingPage(pageEl);
    if (page)
        return page;

    // Every view of a collection stays in the page: only the one on screen counts.
    var nodes = Array.prototype.filter.call(pageEl.querySelectorAll(ScrollerSelector), function (node) {
        return window.getComputedStyle(node).visibility !== 'hidden';
    });
    for (var i = 0; i < nodes.length; i++) {
        if (canScroll(nodes[i]))
            return nodes[i];
    }
    return nodes.length > 0 ? nodes[0] : null;
}

function readScrollTop(pageEl, eventTarget) {
    var scroller = findScroller(pageEl, eventTarget);
    return scroller ? scroller.scrollTop : 0;
}

function measureOverflow(scroller) {
    if (!scroller)
        return 0;
    return scroller.scrollHeight - scroller.clientHeight;
}

function isLocked(inst) {
    return inst.lock || performance.now() < inst.lockUntil;
}

function lock(inst) {
    inst.lock = true;
    inst.lockUntil = performance.now() + SettleMs;
    requestAnimationFrame(function () {
        inst.lock = false;
    });
}

function setCompact(inst, scroller, enable) {
    var oldTop = scroller ? scroller.scrollTop : 0;
    lock(inst);

    inst.held = false;
    if (enable)
        inst.pageEl.classList.add(CompactClass);
    else
        inst.pageEl.classList.remove(CompactClass);

    if (!scroller)
        return;

    if (enable) {
        if (scroller.scrollTop < CompactOff)
            scroller.scrollTop = Math.max(oldTop, CompactOn);
        // Everything fits without the header: there is no scroll left to bring it back, so it
        // stays reduced until the user asks for what is above.
        inst.held = measureOverflow(scroller) <= CompactOn || scroller.scrollTop < CompactOff;
        return;
    }

    // A header that sits inside the scroller grows above the content, and the browser keeps
    // the content in place by scrolling down by as much: the page would be far from the top
    // again, compact again, and so on while the user scrolls up. It stays where it was.
    // The browser may only move the page at its next layout: it is checked again then.
    var pin = function () {
        if (!inst.pageEl.classList.contains(CompactClass) && scroller.scrollTop !== oldTop)
            scroller.scrollTop = oldTop;
    };
    pin();
    requestAnimationFrame(pin);
}

function update(inst, top, eventTarget) {
    if (isLocked(inst))
        return;

    var force = isShortLandscape();
    if (force) {
        inst.pageEl.classList.add(CompactClass);
        return;
    }

    // The bar is laid over a page that scrolls as a whole: showing it moves nothing, so it only
    // has to follow the header out of sight.
    var page = scrollingPage(inst.pageEl);
    if (page) {
        var header = headerEl(inst.pageEl);
        var gone = !!header && header.offsetHeight > 0
            && page.scrollTop > header.offsetTop + header.offsetHeight - CompactHeaderPx;
        inst.pageEl.classList.toggle(CompactClass, gone);
        return;
    }

    var compact = inst.pageEl.classList.contains(CompactClass);
    var scroller = findScroller(inst.pageEl, eventTarget);

    if (!compact) {
        if (top > CompactOn)
            setCompact(inst, scroller, true);
        return;
    }

    if (top > CompactOn)
        inst.held = false;
    else if (top < CompactOff && !inst.held)
        setCompact(inst, scroller, false);
}

// A gesture outside of the list, on the header or the toolbar, moves the list. Null where the
// browser does it itself: the page scrolls as a whole, or the pointer is over something that
// scrolls.
function listUnder(inst, target) {
    if (!(target instanceof Element) || !inst.pageEl.contains(target)
        || !inst.pageEl.querySelector('.list-page--own-scroller')
        || target.closest(ScrollerSelector + ', [role="menu"], [role="listbox"], .k7-jump-index'))
        return null;
    return findScroller(inst.pageEl, null);
}

// Asking for more at the top of the list brings the header back.
function expandAtTop(inst) {
    if (isLocked(inst) || isShortLandscape() || scrollingPage(inst.pageEl)
        || !inst.pageEl.classList.contains(CompactClass))
        return;
    var scroller = findScroller(inst.pageEl, null);
    if (!scroller || scroller.scrollTop < CompactOff)
        setCompact(inst, scroller, false);
}

function wheelPixels(e) {
    if (e.deltaMode === 1)
        return e.deltaY * 40;
    return e.deltaMode === 2 ? e.deltaY * window.innerHeight : e.deltaY;
}

function onWheel(inst, e) {
    if (e.ctrlKey || e.deltaY === 0 || Math.abs(e.deltaX) > Math.abs(e.deltaY))
        return;
    if (e.deltaY < 0)
        expandAtTop(inst);

    var scroller = listUnder(inst, e.target);
    if (!scroller)
        return;

    var delta = wheelPixels(e);
    if (Math.abs(delta) < 50) {
        scroller.scrollTop += delta;
        return;
    }

    // The notch of a wheel glides, as it does over the list. Notches in a row add up.
    var now = performance.now();
    var from = now - inst.wheelAt < 200 ? inst.wheelTo : scroller.scrollTop;
    inst.wheelAt = now;
    inst.wheelTo = Math.max(0, Math.min(from + delta, measureOverflow(scroller)));
    scroller.scrollTo({ top: inst.wheelTo, behavior: 'smooth' });
}

function onTouchStart(inst, e) {
    cancelAnimationFrame(inst.glide);
    inst.touch = null;
    if (e.touches.length !== 1)
        return;
    var y = e.touches[0].clientY;
    inst.touch = { start: y, y: y, at: e.timeStamp, speed: 0, list: listUnder(inst, e.target) };
}

function onTouchMove(inst, e) {
    var touch = inst.touch;
    if (!touch || e.touches.length !== 1)
        return;

    var y = e.touches[0].clientY;
    var moved = touch.y - y;
    var elapsed = Math.max(1, e.timeStamp - touch.at);
    touch.speed = 0.7 * (moved / elapsed) + 0.3 * touch.speed;
    touch.y = y;
    touch.at = e.timeStamp;
    if (y - touch.start > 24)
        expandAtTop(inst);
    if (touch.list)
        touch.list.scrollTop += moved;
}

// The list keeps the speed of the finger for a moment, as it does under it.
function onTouchEnd(inst, e) {
    var touch = inst.touch;
    inst.touch = null;
    if (!touch || !touch.list || e.timeStamp - touch.at > 80 || Math.abs(touch.speed) < 0.2)
        return;

    var speed = touch.speed;
    var last = performance.now();
    var step = function (now) {
        var elapsed = Math.min(64, now - last);
        last = now;
        touch.list.scrollTop += speed * elapsed;
        speed *= Math.exp(-elapsed / 325);
        if (Math.abs(speed) > 0.05)
            inst.glide = requestAnimationFrame(step);
    };
    inst.glide = requestAnimationFrame(step);
}

export function attach(id, pageEl) {
    dispose(id);
    if (!(pageEl instanceof Element))
        return;

    var mql = window.matchMedia(ShortLandscapeQuery);
    var inst = {
        pageEl: pageEl,
        mql: mql,
        lock: false,
        lockUntil: 0,
        raf: 0,
        glide: 0,
        held: false,
        byKey: false,
        touch: null,
        wheelAt: 0,
        wheelTo: 0,
        pendingTarget: pageEl,
        onWheel: function (e) { onWheel(inst, e); },
        onTouchStart: function (e) { onTouchStart(inst, e); },
        onTouchMove: function (e) { onTouchMove(inst, e); },
        onTouchEnd: function (e) { onTouchEnd(inst, e); },
        onKeyDown: function () { inst.byKey = true; },
        onPointerDown: function () { inst.byKey = false; },
        // The keys left the list by its top.
        onFocusIn: function (e) {
            if (inst.held && inst.byKey && e.target instanceof Element
                && e.target.closest('.browse-view-toolbar, .list-page-bar'))
                expandAtTop(inst);
        },
        onScroll: function (e) {
            var target = e.target;
            if (!(target instanceof Element))
                return;
            if (target !== pageEl && !pageEl.contains(target))
                return;
            inst.pendingTarget = target;
            if (inst.raf)
                return;
            inst.raf = requestAnimationFrame(function () {
                inst.raf = 0;
                if (isLocked(inst))
                    return;
                var targetEl = inst.pendingTarget;
                update(inst, readScrollTop(pageEl, targetEl), targetEl);
            });
        },
        onViewport: function () {
            if (isLocked(inst))
                return;
            update(inst, readScrollTop(pageEl, pageEl), pageEl);
        }
    };

    window.addEventListener('scroll', inst.onScroll, true);
    window.addEventListener('resize', inst.onViewport);
    pageEl.addEventListener('wheel', inst.onWheel, { passive: true });
    pageEl.addEventListener('touchstart', inst.onTouchStart, { passive: true });
    pageEl.addEventListener('touchmove', inst.onTouchMove, { passive: true });
    pageEl.addEventListener('touchend', inst.onTouchEnd, { passive: true });
    pageEl.addEventListener('keydown', inst.onKeyDown, true);
    pageEl.addEventListener('pointerdown', inst.onPointerDown, true);
    pageEl.addEventListener('focusin', inst.onFocusIn);
    if (typeof mql.addEventListener === 'function')
        mql.addEventListener('change', inst.onViewport);
    else if (typeof mql.addListener === 'function')
        mql.addListener(inst.onViewport);

    _instances.set(id, inst);
    update(inst, readScrollTop(pageEl, pageEl), pageEl);
}

export function dispose(id) {
    var inst = _instances.get(id);
    if (!inst)
        return;

    if (inst.raf)
        cancelAnimationFrame(inst.raf);
    cancelAnimationFrame(inst.glide);

    window.removeEventListener('scroll', inst.onScroll, true);
    window.removeEventListener('resize', inst.onViewport);
    inst.pageEl.removeEventListener('wheel', inst.onWheel);
    inst.pageEl.removeEventListener('touchstart', inst.onTouchStart);
    inst.pageEl.removeEventListener('touchmove', inst.onTouchMove);
    inst.pageEl.removeEventListener('touchend', inst.onTouchEnd);
    inst.pageEl.removeEventListener('keydown', inst.onKeyDown, true);
    inst.pageEl.removeEventListener('pointerdown', inst.onPointerDown, true);
    inst.pageEl.removeEventListener('focusin', inst.onFocusIn);
    if (inst.mql) {
        if (typeof inst.mql.removeEventListener === 'function')
            inst.mql.removeEventListener('change', inst.onViewport);
        else if (typeof inst.mql.removeListener === 'function')
            inst.mql.removeListener(inst.onViewport);
    }

    inst.pageEl.classList.remove(CompactClass);
    _instances.delete(id);
}
