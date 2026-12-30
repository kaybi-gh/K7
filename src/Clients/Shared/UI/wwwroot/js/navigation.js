/**
 * Spatial Navigation engine for keyboard / remote control (TV D-pad).
 *
 * Architecture:
 *  - js-spatial-navigation handles all geometric nearest-neighbour calculation.
 *  - Named sections (registered via addSection / removeSection) carry
 *    "enterTo: last-focused" so returning to a region remembers position.
 *  - Focus traps (popovers, dialogs) are implemented with a global
 *    navigableFilter that restricts movement to the topmost layer element.
 *    This is resilient to Blazor re-renders because it consults the live DOM
 *    reference instead of maintaining static selectors.
 *  - A MutationObserver debounces SpatialNavigation.makeFocusable() after
 *    every DOM change, so StateHasChanged() automatically syncs SN state.
 */
var SpatialNav = (function () {

    // State

    var _initialized = false;
    var _layers = [];
    var _homeEscapeCallback = null;
    var _homeEscapeTimer = null;
    var _homePattern = /^\/$/;
    var _selectionModeCallback = null;
    var _videoPlayerBackCallback = null;
    var _videoPlayerRemoteRef = null;
    var _refreshTimer = null;
    var _sectionLastFocused = {};
    var _currentSectionId = null;
    var _pageFocusSettled = false;
    var _userChoseAppNav = false;
    var _focusFirstGen = 0;
    var _lastPageContentFocus = null;
    var _lastPageContentFocusId = null;
    var _tvTextEditStartedAt = 0;
    var _tvEditDismissViaBack = false;
    var _sortableListPausedSn = false;
    var TV_TEXT_EDIT_BLUR_GRACE_MS = 400;

    var FOCUSABLE = [
        '.focusable'
    ].join(', ');

    // Layer Stack

    function layerElementsMatch(a, b) {
        if (!a || !b) return false;
        if (a === b) return true;
        if (a.isSameNode && a.isSameNode(b)) return true;
        var uidA = a.getAttribute && a.getAttribute('data-sn-layer-uid');
        var uidB = b.getAttribute && b.getAttribute('data-sn-layer-uid');
        return !!(uidA && uidB && uidA === uidB);
    }

    function removeLayerAt(i) {
        var layer = _layers.splice(i, 1)[0];
        layer.onClose = null;
        if (layer.restoreFocus && layer.restoreFocus.isConnected) {
            layer.restoreFocus.focus({ preventScroll: true });
        }
    }

    function isLayerActive(layer) {
        if (!layer || !layer.el || !layer.el.isConnected) return false;
        if (layer.type === 'page') return true;
        if (layer.el.hasAttribute && layer.el.hasAttribute('data-sn-layer')) return true;
        if (layer.type === 'popover') return false;
        return isElementVisible(layer.el);
    }

    function pruneDisconnectedLayers() {
        for (var i = _layers.length - 1; i >= 0; i--) {
            if (_layers[i].el && !_layers[i].el.isConnected) {
                _layers[i].onClose = null;
                _layers.splice(i, 1);
            }
        }
    }

    function pushLayer(el, type, opts) {
        if (!el) return;
        pruneDisconnectedLayers();
        opts = opts || {};
        for (var i = 0; i < _layers.length; i++) {
            var existing = _layers[i].el;
            if (layerElementsMatch(existing, el)) {
                // Merge options into existing layer (e.g. onClose callback arriving after auto-detection)
                if (opts.onClose && !_layers[i].onClose) _layers[i].onClose = opts.onClose;
                if (opts.focusSelector && !_layers[i].focusSelector) _layers[i].focusSelector = opts.focusSelector;
                _layers[i].el = el;
                return;
            }
        }
        _layers.push({
            el: el,
            type: type || 'popover',
            onClose: opts.onClose || null,
            restoreFocus: opts.restoreFocus || document.activeElement,
            focusSelector: opts.focusSelector || null
        });
        autoFocusLayer(_layers[_layers.length - 1]);
    }

    function attachLayerCallback(el, onClose) {
        if (!el) return;
        // Try matching by UID attribute (most reliable in MAUI WebView)
        var uid = el.getAttribute && el.getAttribute('data-sn-layer-uid');
        if (uid) {
            for (var i = 0; i < _layers.length; i++) {
                if (_layers[i].el.getAttribute && _layers[i].el.getAttribute('data-sn-layer-uid') === uid) {
                    if (onClose) _layers[i].onClose = onClose;
                    return;
                }
            }
        }
        for (var i = 0; i < _layers.length; i++) {
            var existing = _layers[i].el;
            if (layerElementsMatch(existing, el)) {
                if (onClose) _layers[i].onClose = onClose;
                _layers[i].el = el;
                return;
            }
        }
        // Last resort: find most recent layer of same type without a callback
        var tag = el.getAttribute && el.getAttribute('data-sn-layer');
        if (tag) {
            for (var i = _layers.length - 1; i >= 0; i--) {
                if (_layers[i].type === tag && !_layers[i].onClose) {
                    _layers[i].onClose = onClose;
                    return;
                }
            }
        }
    }

    function popLayer(el) {
        if (!el) return;
        var uid = el.getAttribute && el.getAttribute('data-sn-layer-uid');
        for (var i = _layers.length - 1; i >= 0; i--) {
            if (layerElementsMatch(_layers[i].el, el)) {
                removeLayerAt(i);
                return;
            }
        }
        if (uid) {
            for (var i = _layers.length - 1; i >= 0; i--) {
                var existing = _layers[i].el;
                if (existing && existing.getAttribute && existing.getAttribute('data-sn-layer-uid') === uid) {
                    removeLayerAt(i);
                    return;
                }
            }
        }
    }

    function peekLayer() {
        pruneDisconnectedLayers();
        while (_layers.length > 0) {
            var top = _layers[_layers.length - 1];
            if (isLayerActive(top)) return top;
            var stale = _layers.pop();
            stale.onClose = null;
        }
        return null;
    }

    // Where a dialog starts: its first control, or its buttons when that control is further down
    // than what shows. A touch screen stays on the cross: a focused field opens the keyboard.
    function dialogStartOf(dialog) {
        if (!document.documentElement.classList.contains('platform-tv')
            && window.matchMedia('(pointer: coarse)').matches) return null;
        var content = dialog.querySelector('.k7-dialog-content');
        var first = content && getFocusables(content)[0];
        if (first && first.getBoundingClientRect().top < content.getBoundingClientRect().bottom) return first;
        var actions = dialog.querySelector('.k7-dialog-actions');
        return (actions && getFocusables(actions)[0]) || null;
    }

    // Where a layer starts: what it asks for with data-initial-focus, else its first control.
    function initialFocusOf(container) {
        var initial = container.querySelector('[data-initial-focus]');
        if (initial) {
            var selector = initial.getAttribute('data-initial-focus');
            return isInitialFocusSelector(selector)
                ? (container.querySelector(selector) || initial)
                : initial;
        }
        return (container.classList.contains('k7-dialog-backdrop') && dialogStartOf(container))
            || getFocusables(container)[0] || null;
    }

    function autoFocusLayer(layer) {
        var attempts = 5;
        function tryFocus() {
            var container = layer.el;
            if (!container || !container.isConnected) return;
            if (window.K7 && window.K7._suppressEnterUntilKeyUp) return;
            // Keep current focus when the user is already navigating this layer, or another
            // open menu (Blazor re-renders can re-push layers and would otherwise jump to item 1).
            var active = document.activeElement;
            if (active && active !== document.body && active !== document.documentElement) {
                if (container.contains(active))
                    return;
                if (active.closest && active.closest('.k7-menu-dropdown--open'))
                    return;
            }
            // When video controls are hidden, keep focus on the overlay root.
            // Focusing a control bar button on TV/Android WebView triggers stale
            // mouseenter events that immediately re-show the overlay.
            if (container.classList && container.classList.contains('video-controls-overlay')
                && container.classList.contains('controls-hidden')) {
                container.focus({ preventScroll: true });
                return;
            }
            var target = null;
            if (layer.focusSelector) {
                target = container.querySelector(layer.focusSelector);
            }
            if (!target) target = initialFocusOf(container);
            if (target) {
                target.focus({ preventScroll: true });
            } else if (--attempts > 0) {
                setTimeout(tryFocus, 80);
            }
        }
        setTimeout(tryFocus, 150);
    }

    // Section Management

    function addSection(id, opts) {
        if (!window.SpatialNavigation) return;
        opts = opts || {};
        var config = {
            selector: opts.selector || ('[data-sn-section="' + id + '"] ' + FOCUSABLE),
            restrict: opts.restrict || 'self-first',
            enterTo: opts.enterTo || 'last-focused',
            leaveFor: opts.leaveFor || null
        };
        try {
            SpatialNavigation.add(id, config);
        } catch (e) {
            try { SpatialNavigation.set(id, config); } catch (e2) { }
        }
        try { SpatialNavigation.makeFocusable(id); } catch (e) { }
    }

    function removeSection(id) {
        if (!window.SpatialNavigation) return;
        try { SpatialNavigation.remove(id); } catch (e) { }
    }

    // DOM Refresh

    function scheduleRefresh() {
        if (_refreshTimer) clearTimeout(_refreshTimer);
        _refreshTimer = setTimeout(function () {
            _refreshTimer = null;
            syncAllDetailsContentInert();
            if (window.SpatialNavigation) SpatialNavigation.makeFocusable();
            lockActivatableInputs();
            ensurePageFocus();
            focusActivatableInOpenMenus();
        }, 32);
    }

    function refresh() {
        syncAllDetailsContentInert();
        if (window.SpatialNavigation) SpatialNavigation.makeFocusable();
        lockActivatableInputs();
        focusActivatableInOpenMenus();
    }

    // When a menu opens (or its submenu content swaps), focus the first activatable
    // text field once so TV OK hits toggleActivatableEdit. Do not enter edit mode.
    function focusActivatableInOpenMenus() {
        var closedMarked = document.querySelectorAll('.k7-menu-dropdown:not(.k7-menu-dropdown--open) [data-sn-menu-focused]');
        for (var c = 0; c < closedMarked.length; c++) {
            closedMarked[c].removeAttribute('data-sn-menu-focused');
        }

        var menus = document.querySelectorAll('.k7-menu-dropdown--open');
        for (var m = 0; m < menus.length; m++) {
            var menu = menus[m];
            var active = document.activeElement;
            if (active && menu.contains(active) && isTextInput(active) && isActivatable(active)) {
                continue;
            }
            var candidates = menu.querySelectorAll('input[data-sn-activatable], textarea[data-sn-activatable]');
            for (var i = 0; i < candidates.length; i++) {
                var input = candidates[i];
                if (!isTextInput(input) || !isElementVisible(input)) continue;
                if (input.getAttribute('data-sn-menu-focused') === '1') continue;
                input.setAttribute('data-sn-menu-focused', '1');
                input.focus({ preventScroll: true });
                break;
            }
        }
    }

    // Focusable Discovery

    function isInsideInactiveFeedHub(el) {
        if (!el || !el.closest) return false;
        if (el.closest('[inert]')) return true;
        var page = el.closest('.feed-hub-page');
        return !!(page && !page.classList.contains('feed-hub-page--active'));
    }

    function isVisibleInCarouselViewport(el) {
        var viewport = el.closest('[data-carousel-viewport]');
        if (!viewport) return true;
        var vpRect = viewport.getBoundingClientRect();
        var elRect = el.getBoundingClientRect();
        var cx = elRect.left + elRect.width / 2;
        return cx >= vpRect.left - 5 && cx <= vpRect.right + 5;
    }

    function isElementVisible(el) {
        if (isInsideInactiveFeedHub(el)) return false;
        // Loop-back slide stays in the DOM with height:0 until .visible; never treat as focusable.
        if (el.closest && el.closest('[data-carousel-loop-back]:not(.visible)')) return false;
        var style = window.getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden') return false;
        if (el.offsetParent !== null) return true;
        var rect = el.getBoundingClientRect();
        return rect.width !== 0 || rect.height !== 0;
    }

    function getFocusables(container) {
        return Array.from(container.querySelectorAll(FOCUSABLE)).filter(function (el) {
            if (isInClosedDetailsContent(el)) return false;
            if (isInsideInactiveFeedHub(el)) return false;
            if (el.closest('[data-carousel-item]')) {
                return isElementVisible(el) && isVisibleInCarouselViewport(el);
            }
            return isElementVisible(el);
        });
    }

    // Hidden content inside a closed <details> must not receive spatial-nav / tab focus.
    // Applies to sidebar nav groups and K7ExpansionPanel (and any other details).
    function isInClosedDetailsContent(el) {
        if (!el || !el.closest) return false;
        var details = el.closest('details:not([open])');
        if (!details) return false;
        var summary = details.querySelector(':scope > summary');
        if (summary && (el === summary || summary.contains(el))) return false;
        return true;
    }

    function clearStaleSectionLastFocused(details) {
        var section = details && details.closest ? details.closest('[data-sn-section]') : null;
        if (!section) return;
        var sectionId = section.getAttribute('data-sn-section');
        if (!sectionId || !_sectionLastFocused[sectionId]) return;
        var last = _sectionLastFocused[sectionId];
        if (!last || !last.isConnected || !section.contains(last)) {
            delete _sectionLastFocused[sectionId];
            return;
        }
        if (!isElementVisible(last)) {
            delete _sectionLastFocused[sectionId];
            return;
        }
        if (!details.open && details.contains(last)) {
            delete _sectionLastFocused[sectionId];
        }
    }

    function relocateFocusFromCollapsedDetails(details) {
        if (!details || details.open) return;
        var active = document.activeElement;
        if (!active || !details.contains(active)) return;
        var summary = details.querySelector(':scope > summary');
        if (summary && (active === summary || summary.contains(active))) return;
        if (summary && isElementVisible(summary)) {
            summary.focus({ preventScroll: true });
        }
    }

    function syncDetailsContentInert(details) {
        if (!details || !details.children) return;
        var kids = details.children;
        for (var i = 0; i < kids.length; i++) {
            var child = kids[i];
            if (child.tagName === 'SUMMARY') continue;
            if (details.open) child.removeAttribute('inert');
            else child.setAttribute('inert', '');
        }
    }

    function syncAllDetailsContentInert() {
        var list = document.querySelectorAll('details.k7-expansion, details.nav-group');
        for (var i = 0; i < list.length; i++) syncDetailsContentInert(list[i]);
    }

    function ensureSidebarFocusVisible() {
        var active = document.activeElement;
        if (!active || !isInClosedDetailsContent(active)) return false;
        var details = active.closest('details');
        if (!details) return false;
        relocateFocusFromCollapsedDetails(details);
        return true;
    }

    var _groupOpenedByKey = null;

    function handleNavGroupToggle(e) {
        var details = e.target;
        if (!details || !details.matches || !details.matches('details')) return;
        syncDetailsContentInert(details);
        if (details.matches('details.nav-group')) {
            clearStaleSectionLastFocused(details);
        }
        if (!details.open) {
            relocateFocusFromCollapsedDetails(details);
        } else if (details === _groupOpenedByKey) {
            // Going down the menu: the pages of the group are what comes next.
            var first = details.querySelector('.nav-group-items a[href]');
            if (first && details.contains(document.activeElement)) focusInZone(details.closest('.page-sidebar'), first);
        }
        _groupOpenedByKey = null;
        scheduleRefresh();
    }

    // Scroll

    var _pendingCarouselScroll = new WeakMap();

    function scrollCarouselToElement(el) {
        if (!el || !el.closest) return;
        var carouselRoot = el.closest('[data-carousel]');
        if (!carouselRoot) return;
        var item = el.closest('[data-carousel-item]');
        if (!item) return;

        if (!carouselRoot.__embla) {
            scheduleScrollCarouselWhenReady(el);
            return;
        }

        var container = carouselRoot.querySelector('.carousel-container');
        var allItems = container ? Array.from(container.querySelectorAll('[data-carousel-item]')) : [];
        var idx = allItems.indexOf(item);
        if (idx < 0) return;

        // One scrollNext/Prev is not enough when focus lands far off-screen (e.g. loop-back).
        // Jump so initial TV focus (Keep Watching -> mid-season episode) is visible immediately.
        try {
            carouselRoot.__embla.scrollTo(idx, true);
        } catch (e) {
            if (idx === 0) carouselRoot.__embla.scrollTo(0, true);
        }
    }

    // Up or down while a carousel still slides: the next element is looked for where things are
    // on screen, and the focused card is not at its place yet. Focus landed a few cards further
    // in the other row, which then slid to bring that card to its start. Every sliding track is
    // put where it is going for the time of the key event; Embla writes its real position again
    // on its next frame, before anything is painted.
    function placeSlidingCarouselsAtTarget() {
        document.querySelectorAll('[data-carousel]').forEach(function (root) {
            if (!root.__embla) return;
            try {
                var engine = root.__embla.internalEngine();
                var target = engine.target.get();
                if (Math.abs(target - engine.offsetLocation.get()) > 1)
                    engine.translate.to(target);
            } catch (e) { /* the search uses the current position */ }
        });
    }

    // Focus came from outside this carousel: it stays still when the card shows entirely, and
    // moves only by what it takes when the card is cut on the right.
    function scrollCarouselForArrival(el) {
        var root = el.closest('[data-carousel]');
        var item = el.closest('[data-carousel-item]');
        var viewport = root && root.querySelector('[data-carousel-viewport]');
        var container = root && root.querySelector('.carousel-container');
        if (!root || !root.__embla || !item || !viewport || !container) {
            scrollCarouselToElement(el);
            return;
        }

        try {
            var engine = root.__embla.internalEngine();
            var target = engine.target.get();
            var itemRect = item.getBoundingClientRect();
            // From the start of the track, whatever its position on this frame.
            var left = itemRect.left - container.getBoundingClientRect().left + target;
            var over = left + itemRect.width - viewport.getBoundingClientRect().width;
            if (left < -1) {
                scrollCarouselToElement(el);
                return;
            }
            if (over <= 1) return;

            var snaps = engine.scrollSnaps;
            for (var i = 0; i < snaps.length; i++) {
                if (target - snaps[i] >= over) {
                    root.__embla.scrollTo(i);
                    return;
                }
            }
            root.__embla.scrollTo(snaps.length - 1);
        } catch (e) {
            scrollCarouselToElement(el);
        }
    }

    // In a carousel that did not move on arrival, the focused card can be away from the start.
    // Going left there, the card before is already on screen: scrolling to it would slide the
    // row the other way.
    function isScrollNeeded(embla, targetIdx, direction) {
        return direction !== 'ArrowLeft' || embla.selectedScrollSnap() > targetIdx;
    }

    function scheduleScrollCarouselWhenReady(el) {
        if (_pendingCarouselScroll.has(el)) return;
        var attempts = 0;
        _pendingCarouselScroll.set(el, true);

        function retry() {
            _pendingCarouselScroll.delete(el);
            if (!el.isConnected) return;

            var item = el.closest('[data-carousel-item]');
            var active = document.activeElement;
            var stillFocused = !active
                || active === el
                || el.contains(active)
                || (item && item.contains(active));
            if (!stillFocused) return;

            var carouselRoot = el.closest('[data-carousel]');
            if (carouselRoot && carouselRoot.__embla) {
                scrollCarouselToElement(el);
                return;
            }
            if (++attempts < 40) {
                _pendingCarouselScroll.set(el, true);
                requestAnimationFrame(retry);
            }
        }

        requestAnimationFrame(retry);
    }

    function isNearPageTop(el) {
        return el.getBoundingClientRect().top < window.innerHeight * 0.4;
    }

    // Scroll the TV detail-page root just enough to fully reveal a focused card,
    // including its footer metadata below the poster. The focused element itself
    // (e.g. .media-card-link) only spans the poster - measuring its own rect would
    // miss the title/subtitle text below it, which is why cards used to stay
    // clipped at the bottom of the viewport. Measuring the whole card/item instead
    // accounts for that extra height.
    function getFocusScrollRoot(el) {
        if (!el || !el.closest) return null;
        var tvScroll = el.closest('[data-tv-scroll]');
        if (tvScroll && window.K7 && window.K7.TvDetailScroll && window.K7.TvDetailScroll.hasInstance(tvScroll)) {
            return tvScroll;
        }
        var pageScroll = el.closest('.page-scrollable');
        if (pageScroll) return pageScroll;
        return document.querySelector('.app-main');
    }

    // Dialog / panel overflow: when the last (or first) focusable inside a
    // scrollable region is focused but more content remains, arrow keys should
    // scroll before Spatial Navigation leaves to a sibling outside (e.g. Close).
    function findOverflowScrollParent(el) {
        var node = el;
        while (node && node !== document.body && node.nodeType === 1) {
            var style = window.getComputedStyle(node);
            var oy = style.overflowY;
            if ((oy === 'auto' || oy === 'scroll' || oy === 'overlay')
                && node.scrollHeight > node.clientHeight + 1) {
                return node;
            }
            node = node.parentElement;
        }
        return null;
    }

    function shouldIgnoreOverflowScroll(container) {
        if (!container || !container.classList) return true;
        if (container.classList.contains('page-scrollable')) return true;
        if (container.classList.contains('app-main')) return true;
        if (container.hasAttribute('data-tv-scroll')) return true;
        if (container.classList.contains('k7-virtual-grid')) return true;
        if (container.classList.contains('k7-virtual-list')) return true;
        if (container.closest && container.closest('[data-carousel]')) return true;
        if (container.closest && container.closest('.k7-menu-dropdown')) return true;
        return false;
    }

    function isEdgeFocusableInOverflow(el, container, direction) {
        var items = getFocusables(container);
        if (items.length === 0) return el === container;
        var idx = items.indexOf(el);
        if (idx < 0) return false;
        if (direction === 'down') return idx === items.length - 1;
        return idx === 0;
    }

    function tryScrollOverflowOnArrow(el, arrowKey) {
        if (!el || !el.closest) return false;
        if (arrowKey !== 'ArrowDown' && arrowKey !== 'ArrowUp') return false;

        var container = null;
        var selfStyle = window.getComputedStyle(el);
        var selfOy = selfStyle.overflowY;
        if ((selfOy === 'auto' || selfOy === 'scroll' || selfOy === 'overlay')
            && el.scrollHeight > el.clientHeight + 1) {
            container = el;
        } else {
            container = findOverflowScrollParent(el);
        }
        if (!container || shouldIgnoreOverflowScroll(container)) return false;

        var maxScroll = container.scrollHeight - container.clientHeight;
        if (maxScroll <= 1) return false;

        var step = Math.max(56, Math.round(container.clientHeight * 0.45));
        var atTop = container.scrollTop <= 1;
        var atBottom = container.scrollTop >= maxScroll - 1;

        if (arrowKey === 'ArrowDown') {
            if (atBottom) return false;
            if (container !== el && !isEdgeFocusableInOverflow(el, container, 'down')) return false;
            container.scrollBy({ top: step, behavior: 'smooth' });
            return true;
        }

        if (atTop) return false;
        if (container !== el && !isEdgeFocusableInOverflow(el, container, 'up')) return false;
        container.scrollBy({ top: -step, behavior: 'smooth' });
        return true;
    }

    // K7EntityVirtualList: the next line may not be read or drawn yet. The key waits on the
    // current line, or the focus would leave for whatever stands beside the list.
    function isWaitingForListLine(el, arrowKey) {
        var item = el && el.closest && el.closest('.k7-entity-virtual-list__item');
        if (!item) return false;
        var next = arrowKey === 'ArrowDown' ? item.nextElementSibling : item.previousElementSibling;
        if (!next) return false;
        return next.classList.contains('k7-entity-virtual-list__item')
            ? !!next.querySelector('.k7-entity-virtual-list__placeholder')
            : next.offsetHeight > 0;
    }

    function scrollCardIntoTvView(root, el) {
        if (!root || !el) return;
        var card = el.closest('.media-card') || el.closest('[data-carousel-item]');
        if (!card) return;

        // On vertical page feeds, keep the whole carousel row (title + cards) in view
        // so scrolling up does not clip the section header.
        var measureEl = card;
        if (root.classList && root.classList.contains('page-scrollable')) {
            measureEl = el.closest('.carousel-wrapper') || card;
        }

        var margin = 24;
        var rootRect = root.getBoundingClientRect();
        var cardRect = measureEl.getBoundingClientRect();

        // A hero <-> below scroll may still be animating: measure the card where it will be
        // once that scroll lands, and aim from there. Measuring mid-flight would replace the
        // running animation with a jump to a wrong position.
        var pendingTop = window.K7.TvDetailScroll.pendingTop(root);
        var baseTop = pendingTop === null ? root.scrollTop : pendingTop;
        var shift = baseTop - root.scrollTop;

        var overflowBottom = cardRect.bottom - shift - rootRect.bottom;
        var overflowTop = rootRect.top - (cardRect.top - shift);

        // While focused in the below zone, never scroll back into the hero.
        var minScroll = 0;
        if (el.closest('[data-tv-scroll-zone="below"]')) {
            var mainZone = root.querySelector('[data-tv-scroll-zone="main"]');
            if (mainZone) minScroll = window.K7.TvDetailScroll.belowOffset(root, mainZone);
        }

        if (overflowBottom > -margin) {
            root.scrollTo({ top: baseTop + overflowBottom + margin, behavior: 'smooth' });
        } else if (overflowTop > -margin) {
            var delta = -(overflowTop + margin);
            var nextTop = baseTop + delta;
            if (nextTop < minScroll) delta = minScroll - baseTop;
            if (delta !== 0) {
                root.scrollTo({ top: baseTop + delta, behavior: 'smooth' });
            }
        }
    }

    // Carousel Navigation

    var _carouselNavHandled = false;
    // One held-key step per painted frame: key repeats that queue up behind a busy frame
    // (slow TV box) are dropped instead of replayed back to back after release.
    var _carouselStepFramePending = false;
    // Embla scroll duration while a key is held (its default, for a press, is 25).
    var CAROUSEL_HOLD_DURATION = 12;

    function handleCarouselNav(active, direction, isRepeat) {
        var carousel = active.closest('[data-carousel]');
        if (!carousel) return false;
        if (direction === 'ArrowUp' || direction === 'ArrowDown') return false;

        var currentItem = active.closest('[data-carousel-item]');
        if (!currentItem) return false;

        if (isRepeat && _carouselStepFramePending) return true;

        // Block ArrowRight from the loop-back item (action is click/Enter only)
        if (currentItem.hasAttribute('data-carousel-loop-back') && direction === 'ArrowRight') {
            return true;
        }

        var allItems = Array.from(carousel.querySelectorAll('[data-carousel-item]')).filter(function (item) {
            if (item.hasAttribute('data-carousel-loop-back') && !item.classList.contains('visible'))
                return false;
            // A grid limited to its first lines hides the cards after them.
            if (item.hasAttribute('data-grid-hidden'))
                return false;
            return true;
        });
        var currentIdx = allItems.indexOf(currentItem);
        if (currentIdx === -1) return false;

        // Edit actions sit in one slide (move, hide, remove). Left and right
        // must visit each button before the carousel jumps to the next card.
        var actionRow = active.closest('.select-profile-edit-actions');
        if (actionRow && currentItem.contains(actionRow)) {
            var buttons = editActionButtons(actionRow);
            var buttonIdx = buttons.indexOf(active);
            if (buttonIdx >= 0) {
                var step = direction === 'ArrowRight' ? buttonIdx + 1 : buttonIdx - 1;
                if (step >= 0 && step < buttons.length) {
                    buttons[step].focus({ preventScroll: true });
                    return true;
                }
            }
        }

        var targetIdx = direction === 'ArrowRight' ? currentIdx + 1 : currentIdx - 1;
        // At horizontal edges, stay on the current tile (do not let spatial nav escape
        // to hero controls like the back button).
        if (targetIdx < 0 || targetIdx >= allItems.length) return true;

        var targetItem = allItems[targetIdx];
        var target = targetItem.matches(FOCUSABLE) ? targetItem : targetItem.querySelector(FOCUSABLE);
        if (actionRow) {
            var targetRow = targetItem.querySelector('.select-profile-edit-actions');
            var targetButtons = targetRow ? editActionButtons(targetRow) : [];
            if (targetButtons.length) {
                target = direction === 'ArrowRight'
                    ? targetButtons[0]
                    : targetButtons[targetButtons.length - 1];
            }
        }
        // A card that is still to be filled: wait for it instead of leaving the row.
        if (!target && targetItem.classList.contains('carousel-item--ahead')) return true;
        if (!target) return false;

        if (isRepeat) {
            // Held key: focus moves at once and the track follows it. Embla's scroll keeps
            // its velocity when the target changes, so retargeting it on each repeat is one
            // continuous movement, and it joins the scroll the first press started. Placing
            // the track at once on each repeat cut that scroll short (a jump when the hold
            // started) and moved the row a card at a time. A shorter duration than a press
            // keeps the focused card on screen at the repeat rate.
            _carouselNavHandled = true;
            _carouselStepFramePending = true;
            requestAnimationFrame(function () { _carouselStepFramePending = false; });
            target.focus({ preventScroll: true });
            if (carousel.__embla && isScrollNeeded(carousel.__embla, targetIdx, direction)) {
                try {
                    var engine = carousel.__embla.internalEngine();
                    engine.scrollBody.useBaseFriction().useDuration(CAROUSEL_HOLD_DURATION);
                    engine.scrollTo.index(targetIdx, 0);
                } catch (e) {
                    try { carousel.__embla.scrollTo(targetIdx); } catch (e2) { /* ignore */ }
                }
            }
            setTimeout(function () { _carouselNavHandled = false; }, 60);
            return true;
        }

        if (carousel.__embla && isScrollNeeded(carousel.__embla, targetIdx, direction)) {
            try {
                carousel.__embla.scrollTo(targetIdx);
            } catch (e) {
                if (targetIdx === 0) carousel.__embla.scrollTo(0);
                else if (targetIdx > currentIdx) carousel.__embla.scrollNext();
                else carousel.__embla.scrollPrev();
            }
        }
        _carouselNavHandled = true;
        setTimeout(function () {
            // Input runs before timers on a busy TV box: held-key repeats may already have
            // moved focus further. Focusing this card then pulled it back several cards.
            if (document.activeElement === active)
                target.focus({ preventScroll: true });
            setTimeout(function () { _carouselNavHandled = false; }, 50);
        }, 10);
        return true;
    }

    // A line of a list (MediaListRow) takes focus as a whole and holds its stars and its menu.
    // They are inside its box, where spatial navigation does not look for a next element.
    function listRowControls(row) {
        return Array.from(row.querySelectorAll('.media-list-row__rating .focusable, .media-list-row__actions .focusable'))
            .filter(function (el) { return !el.disabled && el.offsetWidth > 0; });
    }

    // The closest line on this side, among those of the same list.
    function neighborListRow(row, direction) {
        var from = row.getBoundingClientRect();
        var sideways = direction === 'ArrowLeft' || direction === 'ArrowRight';
        var best = null;
        var bestGap = Infinity;
        Array.from(row.parentElement.querySelectorAll('.media-list-row')).forEach(function (other) {
            if (other === row) return;
            var to = other.getBoundingClientRect();
            var aligned = sideways
                ? to.top < from.bottom - 1 && to.bottom > from.top + 1
                : to.left < from.right - 1 && to.right > from.left + 1;
            var gap = direction === 'ArrowLeft' ? from.left - to.right
                : direction === 'ArrowRight' ? to.left - from.right
                    : direction === 'ArrowUp' ? from.top - to.bottom
                        : to.top - from.bottom;
            if (aligned && gap > -2 && gap < bestGap) {
                best = other;
                bestGap = gap;
            }
        });
        return best;
    }

    function handleListRowNav(active, direction) {
        var row = active.closest('.media-list-row');
        if (!row || isEditing(active)) return false;

        var controls = listRowControls(row);
        var index = controls.indexOf(active);
        var target = null;
        if (direction === 'ArrowRight') {
            target = controls[index + 1] || neighborListRow(row, direction);
            // Nothing further: stay, rather than jump to a button elsewhere on the page.
            if (!target) return index >= 0;
        } else if (direction === 'ArrowLeft') {
            target = index > 0 ? controls[index - 1] : index === 0 ? row : neighborListRow(row, direction);
            // A ranking fills the width: what lies further left is not next to it.
            if (!target && row.closest('.top-tracks')) return true;
        } else if (index < 0) {
            // A ranking in a feed is one shelf: its lines come before the next shelf.
            target = row.closest('.top-tracks') ? neighborListRow(row, direction) : null;
        } else {
            // Down a column of menus or of stars, to act on several lines in a row.
            var next = neighborListRow(row, direction);
            var place = active.closest('.media-list-row__rating') ? '.media-list-row__rating' : '.media-list-row__actions';
            target = next && (listRowControls(next).filter(function (el) { return el.closest(place); }).pop() || next);
            // Out of the list: leave from the line, or the search would find that same line first.
            if (!target) row.focus({ preventScroll: true });
        }
        if (!target) return false;
        target.focus({ preventScroll: true });
        return true;
    }

    // What is on the left of a table in the page: the open entry of a menu, or the closest one.
    function besideTable(row) {
        var page = row.closest('.page-content');
        if (!page) return null;
        var line = row.getBoundingClientRect();
        var center = line.top + line.height / 2;
        var best = null, bestDistance = Infinity;
        page.querySelectorAll('.focusable').forEach(function (el) {
            if (el.disabled || el.offsetWidth === 0) return;
            var box = el.getBoundingClientRect();
            if (box.right > line.left + 1) return;
            var distance = el.getAttribute('aria-current') === 'true' ? -1 : Math.abs(box.top + box.height / 2 - center);
            if (distance < bestDistance) {
                best = el;
                bestDistance = distance;
            }
        });
        return best;
    }

    // A submenu beside its menu: Right opens it, Up and Down stay in it, and the arrow that points to
    // the menu goes back to its line. On a phone it takes the place of the menu, nothing to do.
    function handleMenuPanelNav(active, direction) {
        var menu = active.closest('.k7-menu-dropdown--open');
        if (!menu || isEditing(active) || K7.isNarrowViewport()) return false;

        var panel = active.closest('.k7-menu-panel');
        if (!panel) {
            if (direction !== 'ArrowRight' || !active.classList.contains('k7-menu-item--sub')) return false;
            if (active.getAttribute('aria-expanded') === 'true') K7.enterMenuPanel(active.nextElementSibling, true);
            else active.click();
            return true;
        }

        var from = active.getBoundingClientRect();
        var sideways = direction === 'ArrowLeft' || direction === 'ArrowRight';
        var forward = direction === 'ArrowRight' || direction === 'ArrowDown';
        var target = null, best = Infinity;
        panel.querySelectorAll('.focusable').forEach(function (el) {
            if (el === active || el.disabled || el.offsetWidth === 0) return;
            var to = el.getBoundingClientRect();
            var sameLine = to.top < from.bottom - 1 && to.bottom > from.top + 1;
            if (sameLine !== sideways) return;
            var gap = sideways
                ? (forward ? to.left - from.right : from.left - to.right)
                : (forward ? to.top - from.bottom : from.top - to.bottom);
            var distance = gap + (sideways ? 0 : Math.abs(to.left - from.left) / 1000);
            if (gap > -2 && distance < best) {
                target = el;
                best = distance;
            }
        });
        if (target) target.focus();
        else if (direction === (panel.dataset.side === 'left' ? 'ArrowRight' : 'ArrowLeft')) leaveOpenMenuPanel();
        return true;
    }

    // The links and the menu of a line of a table are reached sideways, and left comes back to the
    // line: spatial navigation does not find an element around the one that has focus.
    function handleTableRowNav(active, direction) {
        var row = active.closest('tr.k7-data-table-row');
        if (!row || isEditing(active)) return false;

        var controls = Array.from(row.querySelectorAll('.focusable'))
            .filter(function (el) { return !el.disabled && el.offsetWidth > 0; });
        var index = controls.indexOf(active);
        // Past the last one lies the jump index, and before the line what is beside the table.
        var target = direction === 'ArrowRight' ? controls[index + 1]
            : index > 0 ? controls[index - 1]
                : index === 0 ? row : besideTable(row);
        // Nothing beside: stay, spatial navigation would step into the line.
        if (!target) return direction === 'ArrowLeft' && controls.length > 0;

        target.focus({ preventScroll: true });
        target.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        return true;
    }

    function editActionButtons(row) {
        return Array.from(row.querySelectorAll(FOCUSABLE)).filter(function (el) {
            return !el.disabled;
        });
    }

    // Editing Mode

    function isEditing(el) { return el && el.hasAttribute('data-sn-editing'); }
    function requestSoftKeyboard(el) {
        if (!window.K7 || !window.K7.showSoftKeyboard) return;
        if (el && !isEditing(el)) return;
        window.K7.showSoftKeyboard();
    }

    function startEditing(el) {
        el.setAttribute('data-sn-editing', 'true');
        if (isRangeInput(el)) el._snValueBeforeEdit = el.value;
        if (isTextInput(el)) {
            el.removeAttribute('readonly');
            el.focus({ preventScroll: true });
            // Android TV WebView (MAUI) routes OK via onTvRemoteSelect, not keydown Enter.
            // focus()/click() alone do not raise IME; native InputMethodManager is required.
            if (isTvLongPressMode()) {
                _tvTextEditStartedAt = Date.now();
                _tvEditDismissViaBack = false;
                try { el.click(); } catch (err) { /* ignore */ }
                setTimeout(function () {
                    requestSoftKeyboard(el);
                    // Recover if IME/WebView focus handling briefly blurs the input.
                    setTimeout(function () {
                        if (isEditing(el) && document.activeElement !== el) {
                            el.focus({ preventScroll: true });
                        }
                    }, 50);
                    // Retry once: JS->.NET interop is async and TV IME often misses the first show.
                    setTimeout(function () {
                        requestSoftKeyboard(el);
                    }, 100);
                }, 0);
            }
        }
    }
    function stopEditing(el) {
        el.removeAttribute('data-sn-editing');
        if (isTextInput(el)) {
            if (!typesDirectly()) el.setAttribute('readonly', '');
            if (isTvLongPressMode() && window.K7 && window.K7.hideSoftKeyboard) {
                window.K7.hideSoftKeyboard();
            }
        }
    }
    // Escape / Back on a slider: its value goes back to what it was when the edit started. The pages
    // hear about it like any other move, since they already took the values in between.
    function restoreRangeValue(el) {
        if (!isRangeInput(el) || el._snValueBeforeEdit === undefined) return;
        var before = el._snValueBeforeEdit;
        el._snValueBeforeEdit = undefined;
        if (el.value === before) return;
        el.value = before;
        el.dispatchEvent(new Event('input', { bubbles: true }));
        el.dispatchEvent(new Event('change', { bubbles: true }));
    }
    function isRangeInput(el) { return !!el && el.tagName === 'INPUT' && el.type === 'range'; }
    function isActivatable(el) { return el && el.hasAttribute('data-sn-activatable'); }

    function isOpenSearchSelectRoot(el) {
        return !!(el && el.closest && el.closest('.k7-search-select--open'));
    }

    function resumeSpatialNavUnlessSearchSelectOpen(el) {
        if (isOpenSearchSelectRoot(el)) {
            if (window.SpatialNavigation) SpatialNavigation.pause();
            return;
        }
        if (window.SpatialNavigation) SpatialNavigation.resume();
    }

    // After IME dismiss: OK on the input should pick the highlighted hint, not re-enter edit.
    function tryActivateOpenSearchSelectHint(el) {
        if (!el || !isTextInput(el) || !isOpenSearchSelectRoot(el) || isEditing(el)) return false;
        var root = el.closest('.k7-search-select--open');
        var activeOpt = root && root.querySelector('.k7-search-select-option--active');
        if (!activeOpt) return false;
        activeOpt.click();
        return true;
    }

    // Shared OK/Enter activation for data-sn-activatable controls (text fields, seekbar, sliders).
    // Used by handleEnter and handleTvRemoteSelect so both paths stay in sync on TV.
    function toggleActivatableEdit(el) {
        if (!el || !isActivatable(el)) return false;
        // Block re-entering seekbar edit from key-repeat right after a commit.
        if (el.classList && el.classList.contains('seekbar-container')
            && window.K7 && K7.SeekBar && K7.SeekBar._commitLock) {
            resumeAfterSeekBarCommit();
            return false;
        }
        if (tryActivateOpenSearchSelectHint(el)) return true;
        // Bar alone on its line: the arrows already move the cursor, OK is free for play / pause.
        if (!isEditing(el) && K7.SeekBar.arrowsMoveCursor(el)) {
            var playPause = document.querySelector('.video-controls-overlay .play-pause-btn');
            if (playPause) playPause.click();
            return true;
        }
        if (isEditing(el)) {
            stopEditing(el);
            el.dispatchEvent(new CustomEvent('sn:editcommit', { bubbles: false }));
            resumeSpatialNavUnlessSearchSelectOpen(el);
        } else {
            startEditing(el);
            if (window.SpatialNavigation) SpatialNavigation.pause();
            el.dispatchEvent(new CustomEvent('sn:editstart', { bubbles: false }));
        }
        return true;
    }

    function isTextInput(el) {
        var tag = (el.tagName || '').toLowerCase();
        if (tag === 'textarea') return true;
        if (tag !== 'input') return false;
        var type = (el.getAttribute('type') || 'text').toLowerCase();
        return ['text', 'password', 'search', 'email', 'number', 'tel', 'url'].indexOf(type) !== -1;
    }

    // With a real keyboard a focused field takes the text at once. A TV and a touch screen keep it
    // locked until OK or a tap: the focus alone would open the on-screen keyboard.
    function typesDirectly() {
        return !isTvLongPressMode() && window.matchMedia('(any-pointer: fine)').matches;
    }

    // The arrows go through a focused field until the first character: from then on they are its own.
    function editOnTyping(e) {
        if (isTvLongPressMode()) return;
        var el = document.activeElement;
        if (!el || !isTextInput(el) || !isActivatable(el) || isEditing(el)) return;
        var key = e.key || '';
        var withModifier = (e.ctrlKey || e.altKey || e.metaKey)
            && !(e.getModifierState && e.getModifierState('AltGraph'));
        if (withModifier) return;
        if (key.length === 1 || key === 'Backspace' || key === 'Delete' || key === 'Dead' || key === 'Process')
            startEditingElement(el);
    }

    // OK on a button whose only purpose is to search: the field it leads to opens the keyboard at
    // once, without a second OK. Any other key before the field is there drops it.
    var SEARCH_OPENERS = '.app-nav-item--search, .settings-search-button';
    var SEARCH_INTENT_MS = 10000;
    var _searchIntentAt = 0;

    function noteSearchIntent(e) {
        if (!isTvLongPressMode() || !e.target.closest || !e.target.closest(SEARCH_OPENERS)) return;
        _searchIntentAt = Date.now();
        // Already on the search page: nothing loads, the field is there.
        var field = e.target.closest('.app-nav-item--search') && document.querySelector('.search-page__input input');
        if (field) setTimeout(function () { startEditingElement(field); }, 0);
    }

    function takeSearchIntent() {
        var asked = Date.now() - _searchIntentAt < SEARCH_INTENT_MS;
        _searchIntentAt = 0;
        return asked;
    }

    // Ensure activatable text inputs are readonly when not being edited
    function lockActivatableInputs() {
        if (typesDirectly()) return;
        var els = document.querySelectorAll('[data-sn-activatable]');
        for (var i = 0; i < els.length; i++) {
            var el = els[i];
            if (isTextInput(el) && !isEditing(el)) {
                el.setAttribute('readonly', '');
            }
        }
    }

    // Long-press helpers for spatial navigation on media cards.
    // Android KEYCODE_ENTER is 66; desktop KeyB is also 66. Prefer key/code when present
    // so typing "b" in activatable inputs is not treated as OK/Enter (which exits edit mode).
    function isEnterKey(key, code, keyCode) {
        key = key || '';
        code = code || '';
        if (key === 'b' || key === 'B' || code === 'KeyB') return false;
        if (keyCode === 13 || keyCode === 23 || keyCode === 66) return true;
        if (key === 'Enter' || key === 'NumpadEnter' || key === 'Select' || key === 'DpadCenter') return true;
        // `code` is a physical-key hint and can be wrong: WebKitGTK under WSLg/RDP reports
        // ArrowDown as code=NumpadEnter. Only trust it when `key` did not identify the key.
        if (key !== '' && key !== 'Unidentified') return false;
        if (code === 'Enter' || code === 'NumpadEnter' || code === 'Select' || code === 'DpadCenter') return true;
        return false;
    }

    function getVideoControlsOverlay(el) {
        if (el && el.closest) {
            var fromEl = el.closest('.video-controls-overlay');
            if (fromEl) return fromEl;
        }
        // Only a visible player may claim OK when the focus is outside its chrome: a leftover
        // overlay must not route every OK of the app to a hidden player.
        return isVideoPlayerActive() ? document.querySelector('.video-controls-overlay') : null;
    }

    // When overlay chrome is forced visible by scrub JS but Blazor already hid it,
    // treat as hidden so OK/arrows reopen scrub instead of no-oping.
    function isVideoControlsHidden(overlay) {
        if (!overlay) return false;
        // Stuck seekbar-scrubbing after a failed commit still means chrome is "busy",
        // but if controls-hidden is also set, prefer the hidden path so OK can reopen.
        if (overlay.classList.contains('seekbar-scrubbing')
            && !overlay.classList.contains('controls-hidden'))
            return false;
        return overlay.classList.contains('controls-hidden');
    }

    function getSeekBarScrubbing() {
        var active = document.activeElement;

        // Focus on pause/stop/menu: abandon leftover scrub, never steal Enter.
        if (active && isNonSeekBarControl(active)) {
            if (window.K7 && K7.SeekBar && K7.SeekBar._scrub)
                K7.SeekBar.clearLocalScrub(null);
            clearStaleSeekBarEditing();
            return null;
        }

        if (window.K7 && K7.SeekBar && K7.SeekBar._scrub && K7.SeekBar._scrub.el
            && K7.SeekBar._scrub.el.isConnected)
            return K7.SeekBar._scrub.el;

        var editingRoot = active && active.closest
            ? active.closest('.seekbar-container[data-sn-editing]')
            : null;
        if (editingRoot)
            return editingRoot;

        // Remote: focus may sit on panel chrome while seekbar still has data-sn-editing.
        var remotePanel = document.querySelector('.remote-control-panel');
        if (remotePanel && active && remotePanel.contains(active)) {
            var remoteEdit = remotePanel.querySelector('.seekbar-container[data-sn-editing]');
            if (remoteEdit)
                return remoteEdit;
        }

        return null;
    }

    function isNonSeekBarControl(el) {
        if (!el || !el.closest) return false;
        if (el.closest('.seekbar-container')) return false;
        if (el.closest('button, a, [role="button"], [role="switch"], [role="menuitem"], .k7-icon-btn, .k7-btn, .focusable'))
            return true;
        return false;
    }

    // Drop stale seekbar edit attrs anywhere so a leftover cannot block Enter.
    function clearStaleSeekBarEditing() {
        var cleared = false;
        if (window.K7 && K7.SeekBar && K7.SeekBar._scrub) {
            K7.SeekBar.clearLocalScrub(null);
            cleared = true;
        }
        var nodes = document.querySelectorAll(
            '.seekbar-container[data-sn-editing], .seekbar-container.scrubbing, .seekbar-container[data-scrub-time]');
        for (var i = 0; i < nodes.length; i++) {
            var el = nodes[i];
            el.removeAttribute('data-sn-editing');
            el.removeAttribute('data-scrub-time');
            el.classList.remove('scrubbing');
            if (window.K7 && K7.SeekBar) K7.SeekBar.removeScrubPreviewChildren(el);
            cleared = true;
        }
        if (cleared && window.SpatialNavigation) SpatialNavigation.resume();
        return cleared;
    }

    function resumeAfterSeekBarCommit() {
        if (window.K7) {
            K7._suppressEnterUntilKeyUp = false;
            K7._swallowNextEnterClick = false;
        }
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);
        if (window.SpatialNavigation) {
            try { SpatialNavigation.resume(); } catch (ex) { }
            try { SpatialNavigation.makeFocusable(); } catch (ex2) { }
        }
    }

    function invokeSeekBarCommit(seekbar, scrubTime) {
        if (!seekbar) return false;
        var inst = window.K7 && K7.SeekBar && K7.SeekBar._instances.get(seekbar);
        var dotNetRef = (inst && inst.dotNetRef) || seekbar._k7SeekBarDotNet;
        if (!dotNetRef)
            return false;
        try {
            if (dotNetRef.invokeMethodAsync)
                dotNetRef.invokeMethodAsync('OnEditCommitAt', scrubTime);
            else if (dotNetRef.invokeMethod)
                dotNetRef.invokeMethod('OnEditCommitAt', scrubTime);
            return true;
        } catch (ex) {
            return false;
        }
    }

    // Prefer focused / editing seekbar, then remote panel, then video overlay.
    function resolveSeekBarForScrub() {
        var active = document.activeElement;
        if (active && active.classList && active.classList.contains('seekbar-container'))
            return active;
        if (active && active.closest) {
            var parentBar = active.closest('.seekbar-container');
            if (parentBar) return parentBar;
        }
        var scrubbing = getSeekBarScrubbing();
        if (scrubbing) return scrubbing;
        var remote = document.querySelector('.remote-control-panel .seekbar-container');
        if (remote) return remote;
        var overlay = document.querySelector('.video-controls-overlay');
        return overlay ? overlay.querySelector('.seekbar-container') : null;
    }

    function isRemoteControlSeekBar(seekbar) {
        return !!(seekbar && seekbar.closest && seekbar.closest('.remote-control-panel'));
    }

    function setVideoOverlayScrubbingClass(active) {
        var overlay = document.querySelector('.video-controls-overlay');
        if (!overlay) return;
        if (active) {
            overlay.classList.add('seekbar-scrubbing');
            overlay.classList.remove('controls-hidden');
            overlay.classList.add('controls-visible');
        } else {
            overlay.classList.remove('seekbar-scrubbing');
        }
    }

    // Commit/cancel even when focus drifted off the seekbar (common on Android TV WebView).
    function commitVideoSeekBarScrubIfAny() {
        var seekbar = getSeekBarScrubbing();
        if (!seekbar) {
            clearStaleSeekBarEditing();
            return false;
        }

        var scrubTime = (window.K7 && K7.SeekBar) ? K7.SeekBar.getScrubTime(seekbar) : 0;

        try { seekbar.focus({ preventScroll: true }); } catch (ex) { }
        stopEditing(seekbar);
        setVideoOverlayScrubbingClass(false);
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);
        if (window.K7 && K7.SeekBar) K7.SeekBar.clearLocalScrub(seekbar);

        // Debounce double DotNet invoke only - never skip resume.
        var skipDotNet = !!(window.K7 && K7.SeekBar && K7.SeekBar._commitLock);
        if (window.K7 && K7.SeekBar) {
            K7.SeekBar._commitLock = true;
            setTimeout(function () { K7.SeekBar._commitLock = false; }, 400);
        }

        if (isRemoteControlSeekBar(seekbar)) {
            if (!skipDotNet)
                invokeSeekBarCommit(seekbar, scrubTime);
            clearStaleSeekBarEditing();
            resumeAfterSeekBarCommit();
            try { seekbar.focus({ preventScroll: true }); } catch (exFocus) { }
            return true;
        }

        if (!skipDotNet) {
            var nativeOk = false;
            try {
                if (window.K7TvVideo && typeof K7TvVideo.seek === 'function') {
                    K7TvVideo.seek(scrubTime);
                    nativeOk = true;
                } else if (window.K7 && typeof K7.tvNativeSeek === 'function') {
                    K7.tvNativeSeek(scrubTime);
                    nativeOk = true;
                }
            } catch (exSeek) {
            }

            if (nativeOk) {
                var inst = window.K7 && K7.SeekBar && K7.SeekBar._instances.get(seekbar);
                try {
                    if (inst && inst.dotNetRef) {
                        K7.SeekBar.notify(inst.dotNetRef, 'OnEditCancelSoft');
                    }
                } catch (exSoft) { }
                if (window.K7 && K7.hideVideoControlsOverlay) K7.hideVideoControlsOverlay();
                invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteOverlayHidden');
                clearStaleSeekBarEditing();
                resumeAfterSeekBarCommit();
                return true;
            }

            invokeSeekBarCommit(seekbar, scrubTime);
        }

        clearStaleSeekBarEditing();
        resumeAfterSeekBarCommit();
        return true;
    }

    // Returns "" | "soft" | "hard". soft = exit edit, keep overlay. hard = cancel scrub (hide chrome).
    function cancelVideoSeekBarScrubIfAny() {
        var overlay = document.querySelector('.video-controls-overlay');
        var seekbar = getSeekBarScrubbing();
        // Allow Escape to clear leftover edit attrs even when focus left the seekbar.
        if (!seekbar && overlay)
            seekbar = overlay.querySelector('.seekbar-container[data-sn-editing]');
        if (!seekbar) {
            var remoteEditing = document.querySelector('.remote-control-panel .seekbar-container[data-sn-editing]');
            if (remoteEditing) seekbar = remoteEditing;
        }
        if (!seekbar) {
            clearStaleSeekBarEditing();
            return '';
        }

        // stepLocal sets _scrub; OK-only edit must not initLocalScrub (see SeekBar.init).
        var hadLocalScrub = !!(window.K7 && K7.SeekBar && K7.SeekBar._scrub && K7.SeekBar._scrub.el === seekbar);
        var remote = isRemoteControlSeekBar(seekbar);

        stopEditing(seekbar);
        if (window.K7 && K7.SeekBar) K7.SeekBar.clearLocalScrub(seekbar);
        setVideoOverlayScrubbingClass(false);
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop();
        clearStaleSeekBarEditing();

        if (remote) {
            var instRemote = window.K7 && K7.SeekBar && K7.SeekBar._instances.get(seekbar);
            try {
                if (instRemote && instRemote.dotNetRef) {
                    K7.SeekBar.notify(instRemote.dotNetRef, 'OnEditCancelSoft');
                }
            } catch (exR) { }
            try { seekbar.focus({ preventScroll: true }); } catch (ex2) { }
            if (window.SpatialNavigation) SpatialNavigation.resume();
            return hadLocalScrub ? 'hard' : 'soft';
        }

        if (hadLocalScrub) {
            // Hide in pure JS - do not wait for DotNet OnEditCancel / afterScrubCommit.
            if (window.K7 && K7.hideVideoControlsOverlay) K7.hideVideoControlsOverlay();
            var instHard = window.K7 && K7.SeekBar && K7.SeekBar._instances.get(seekbar);
            try {
                if (instHard && instHard.dotNetRef) {
                    K7.SeekBar.notify(instHard.dotNetRef, 'OnEditCancelSoft');
                }
            } catch (exH) { }
            invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteOverlayHidden');
        } else {
            var inst = window.K7 && K7.SeekBar && K7.SeekBar._instances.get(seekbar);
            try {
                if (inst && inst.dotNetRef) {
                    K7.SeekBar.notify(inst.dotNetRef, 'OnEditCancelSoft');
                }
            } catch (ex) { }
            try { seekbar.focus({ preventScroll: true }); } catch (ex2) { }
            if (window.SpatialNavigation) SpatialNavigation.resume();
            invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSeekEditCancelled');
        }

        return hadLocalScrub ? 'hard' : 'soft';
    }

    function swallowNextEnterClick() {
        window.K7 = window.K7 || {};
        window.K7._swallowNextEnterClick = true;
        setTimeout(function () {
            if (window.K7) window.K7._swallowNextEnterClick = false;
        }, 50);
    }

    function isTvLongPressMode() {
        return document.documentElement.classList.contains('platform-tv')
            || window.__k7TvNativeRemote === true;
    }

    function makeFakeKeyEvent(keyCode, target) {
        return {
            key: '',
            code: '',
            keyCode: keyCode,
            which: keyCode,
            repeat: false,
            target: target || document.activeElement,
            preventDefault: function () { },
            stopImmediatePropagation: function () { }
        };
    }

    function isMediaCardMenuOpen(card) {
        if (!card) return false;
        if (card.classList.contains('media-card--menu-open')
            || card.classList.contains('k7-category-card--menu-open')) return true;
        if (card.querySelector('.k7-menu-dropdown--open')) return true;
        return false;
    }

    // Snapshot on Select down so key-up still activates the control the user focused,
    // even if Android window focus churn moved document.activeElement mid-press.
    var _tvSelectSnapshotEl = null;

    function resolveSelectActivationTarget(el) {
        if (!el || el === document.body || el === document.documentElement)
            return null;
        if (el.closest) {
            var hit = el.closest('button, a.focusable, a.media-card-link, .focusable, [data-sn-activatable]');
            if (hit) return hit;
        }
        return el;
    }

    function snapshotTvSelectTarget() {
        var active = document.activeElement;
        _tvSelectSnapshotEl = resolveSelectActivationTarget(active) || active;
    }

    function takeTvSelectSnapshot() {
        var el = _tvSelectSnapshotEl;
        _tvSelectSnapshotEl = null;
        if (el && el.isConnected)
            return el;
        return resolveSelectActivationTarget(document.activeElement) || document.activeElement;
    }


    function perfNote(text) {
        if (window.K7 && K7.PerfTrace && K7.PerfTrace.report) K7.PerfTrace.report(text);
    }

    function perfDescribe(el) {
        return window.K7 && K7.PerfTrace && K7.PerfTrace.describe ? K7.PerfTrace.describe(el) : '';
    }

    function handleTvRemoteSelect(phase, keyCode, heldMs) {
        window.__k7TvNativeRemote = true;
        if (phase === 'up' || phase === 'long-up')
            perfNote('select ' + phase + ' held=' + heldMs + ' active=' + perfDescribe(document.activeElement)
                + ' snapshot=' + perfDescribe(_tvSelectSnapshotEl));

        var authRoot = getStandaloneAuthRoot();
        var authLayer = peekLayer();
        var inAuthLayer = !!(authLayer && authLayer.el && _tvSelectSnapshotEl
            && authLayer.el.contains(_tvSelectSnapshotEl));
        if (authRoot && !inAuthLayer && _tvSelectSnapshotEl && _tvSelectSnapshotEl.isConnected
            && !authRoot.contains(_tvSelectSnapshotEl)) {
            _tvSelectSnapshotEl = null;
        }

        if (phase === 'down') {
            // After TV standby, document.activeElement is often body. Focus a card
            // before the snapshot so the matching key-up can activate it.
            if (!isVideoPlayerActive() && !resolveSelectActivationTarget(document.activeElement))
                ensurePageFocus();
            snapshotTvSelectTarget();
        }

        var active = (phase === 'up' || phase === 'long-up')
            ? (_tvSelectSnapshotEl && _tvSelectSnapshotEl.isConnected
                ? _tvSelectSnapshotEl
                : document.activeElement)
            : document.activeElement;

        var activeInLayer = !!(authLayer && authLayer.el && active && authLayer.el.contains(active));
        if (authRoot && !activeInLayer && active && !authRoot.contains(active)) {
            ensurePageFocus();
            active = document.activeElement;
            activeInLayer = !!(authLayer && authLayer.el && active && authLayer.el.contains(active));
            if (!activeInLayer && (!active || !authRoot.contains(active))) {
                _tvSelectSnapshotEl = null;
                return;
            }
        }


        var openMenuEl = active && active.closest ? active.closest('.k7-menu-dropdown--open') : null;

        if (openMenuEl) {
            if (phase === 'up') perfNote('select inside open menu');
            if (phase === 'up' && heldMs < 600) {
                var menuTarget = takeTvSelectSnapshot();
                if (menuTarget && menuTarget !== document.body) {
                    if (toggleActivatableEdit(menuTarget)) {
                        return;
                    }
                    if (menuTarget.classList.contains('k7-menu-close')
                        || menuTarget.classList.contains('k7-menu-item')
                        || menuTarget.tagName === 'BUTTON') {
                        menuTarget.click();
                    }
                }
            }
            if (phase === 'long-up' || phase === 'up') {
                cancelMediaCardLongPress();
                _mediaCardPressStart = null;
                _tvSelectSnapshotEl = null;
            }
            return;
        }

        var videoOverlay = getVideoControlsOverlay(active);

        if (videoOverlay && isVideoControlsHidden(videoOverlay)) {
            if (phase === 'up' && heldMs < 600) {
                perfNote('select routed to hidden video player');
                _tvSelectSnapshotEl = null;
                handleHiddenVideoPlayerSelect(makeFakeKeyEvent(keyCode, active));
            }
            return;
        }

        if (phase === 'up' && heldMs < 600 && commitVideoSeekBarScrubIfAny()) {
            _tvSelectSnapshotEl = null;
            return;
        }

        var fakeEvent = makeFakeKeyEvent(keyCode, active);

        if (phase === 'down') {
            var downCtx = resolveMediaCardLongPress(fakeEvent);
            if (!downCtx) return;
            cancelMediaCardLongPress();
            _mediaCardPressStart = {
                card: downCtx.card,
                link: downCtx.link,
                startTime: Date.now()
            };
            _mediaCardLongPress = {
                card: downCtx.card,
                link: downCtx.link,
                triggered: false
            };
            return;
        }

        if (phase === 'long') {
            var longCtx = resolveMediaCardLongPress(fakeEvent);
            if (!longCtx) return;

            cancelMediaCardLongPress();
            if (!isMediaCardMenuOpen(longCtx.card)) {
                openMediaCardMenu(longCtx.card);
            }
            swallowNextEnterClick();
            window.K7 = window.K7 || {};
            window.K7._suppressEnterUntilKeyUp = true;
            _mediaCardLongPress = { card: longCtx.card, link: longCtx.link, triggered: true };
            _tvSelectSnapshotEl = null;
            return;
        }

        if (phase === 'long-up') {
            cancelMediaCardLongPress();
            _mediaCardPressStart = null;
            _tvSelectSnapshotEl = null;
            swallowNextEnterClick();
            window.K7 = window.K7 || {};
            window.K7._suppressEnterUntilKeyUp = false;
            return;
        }

        if (phase === 'up') {
            var upCtx = resolveMediaCardLongPress(fakeEvent);
            var pressStart = _mediaCardPressStart;
            var state = _mediaCardLongPress;
            var card = (upCtx && upCtx.card) || (state && state.card) || (pressStart && pressStart.card);
            var link = (state && state.link) || (pressStart && pressStart.link) || (upCtx && upCtx.link);

            cancelMediaCardLongPress();
            _mediaCardPressStart = null;

            if (state && state.triggered) {
                _tvSelectSnapshotEl = null;
                swallowNextEnterClick();
                return;
            }

            if (card && link) {
                _tvSelectSnapshotEl = null;
                perfNote('select media card link');
                navigateMediaCardLink(link);
                return;
            }

            var target = takeTvSelectSnapshot();
            // Stale Select-up after process sleep / unpaired down (adb heldMs=404696018).
            if (heldMs > 10000) {
                perfNote('select ignored: stale key-up');
                return;
            }
            if (target && target !== document.body && heldMs < 600) {
                // MAUI Android TV consumes Select keys before keydown reaches handleEnter.
                // Activatable controls (search fields, seekbar, sliders) must enter edit mode here.
                if (toggleActivatableEdit(target)) {
                    return;
                }
                var tag = (target.tagName || '').toLowerCase();
                if (tag === 'button' || tag === 'a' || target.classList.contains('focusable')) {
                    perfNote('select click ' + perfDescribe(target));
                    target.click();
                }
            }
        }
    }

    function getLongPressContainer(el) {
        if (!el || !el.closest) return null;
        var container = el.closest('[data-longpress]');
        if (!container) return null;
        var value = container.getAttribute('data-longpress');
        if (value === 'false') return null;
        return container;
    }

    function resolveMediaCardLongPress(e) {
        var activeEl = document.activeElement;
        var container = getLongPressContainer(activeEl);
        if (!container && e && e.target) {
            container = getLongPressContainer(e.target);
            if (container) activeEl = e.target;
        }
        if (!container) return null;
        var card = container.closest('.media-card') || container.closest('.k7-category-card');
        if (!card) return null;
        return {
            container: container,
            card: card,
            activeEl: activeEl,
            link: card.querySelector('a.media-card-link[href]')
                || card.querySelector('button.k7-category-card__hit')
        };
    }

    var _mediaCardLongPress = null;
    var _mediaCardPressStart = null;

    function cancelMediaCardLongPress() {
        if (_mediaCardLongPress && _mediaCardLongPress.timer) {
            clearTimeout(_mediaCardLongPress.timer);
        }
        _mediaCardLongPress = null;
    }

    function openMediaCardMenu(card) {
        if (isMediaCardMenuOpen(card)) {
            return true;
        }

        var container = card.querySelector('[data-longpress]');
        if (container && container._k7MediaCardDotNet) {
            invokeCallback(container._k7MediaCardDotNet, 'OpenContextMenuFromLongPressAsync');
            return true;
        }
        var activator = card.querySelector('[data-longpress-target] .media-card-menu-trigger')
            || card.querySelector('[data-longpress-target] .k7-menu-activator-inner');
        if (activator) activator.click();
        return !!activator;
    }

    function navigateMediaCardLink(link) {
        if (!link) return;
        window.K7 = window.K7 || {};
        window.K7._allowMediaCardLinkClick = link;
        link.click();
    }

    function handleMediaCardLongPressKeyDown(e) {
        if (!isTvLongPressMode()) return false;
        if (window.__k7TvNativeRemote) return false;
        var ctx = resolveMediaCardLongPress(e);
        if (!ctx) return false;

        e.preventDefault();
        e.stopImmediatePropagation();

        if (!e.repeat) {
            _mediaCardPressStart = {
                card: ctx.card,
                link: ctx.link,
                startTime: Date.now()
            };
        } else if (_mediaCardPressStart && _mediaCardPressStart.card === ctx.card) {
            var heldMs = Date.now() - _mediaCardPressStart.startTime;
            if (heldMs >= 600 && (!_mediaCardLongPress || !_mediaCardLongPress.triggered)) {
                cancelMediaCardLongPress();
                openMediaCardMenu(ctx.card);
                swallowNextEnterClick();
                window.K7 = window.K7 || {};
                window.K7._suppressEnterUntilKeyUp = true;
                _mediaCardLongPress = { card: ctx.card, link: ctx.link, triggered: true };
                return true;
            }
        }

        cancelMediaCardLongPress();
        _mediaCardLongPress = {
            card: ctx.card,
            link: ctx.link,
            triggered: false,
            timer: setTimeout(function () {
                if (!_mediaCardLongPress) return;
                if (isMediaCardMenuOpen(ctx.card)) {
                    _mediaCardLongPress.triggered = true;
                    return;
                }
                _mediaCardLongPress.triggered = true;
                openMediaCardMenu(ctx.card);
                swallowNextEnterClick();
                window.K7 = window.K7 || {};
                window.K7._suppressEnterUntilKeyUp = true;
            }, 600)
        };
        return true;
    }

    function handleMediaCardLongPressKeyUp(e) {
        if (!isTvLongPressMode()) return false;
        if (window.__k7TvNativeRemote) return false;
        if (!isEnterKey(e.key, e.code, e.keyCode)) return false;

        var ctx = resolveMediaCardLongPress(e);
        var pressStart = _mediaCardPressStart;
        var state = _mediaCardLongPress;
        var card = (ctx && ctx.card) || (state && state.card) || (pressStart && pressStart.card);

        if (!card) {
            cancelMediaCardLongPress();
            _mediaCardPressStart = null;
            return false;
        }

        if (ctx && ctx.activeEl && !card.contains(ctx.activeEl)) {
            cancelMediaCardLongPress();
            _mediaCardPressStart = null;
            return false;
        }

        e.preventDefault();
        e.stopImmediatePropagation();

        var triggered = state && state.triggered;
        var link = (state && state.link) || (pressStart && pressStart.link) || (ctx && ctx.link);
        var heldMs = pressStart ? (Date.now() - pressStart.startTime) : 0;

        cancelMediaCardLongPress();
        _mediaCardPressStart = null;

        if (triggered || heldMs >= 600) {
            if (!triggered && !isMediaCardMenuOpen(card)) openMediaCardMenu(card);
            swallowNextEnterClick();
            window.K7 = window.K7 || {};
            window.K7._suppressEnterUntilKeyUp = true;
            return true;
        }

        navigateMediaCardLink(link);
        return true;
    }

    function invokeCallbackSync(callback, methodName, arg) {
        if (!callback) return false;
        try {
            if (callback.invokeMethod) {
                if (typeof arg === 'undefined')
                    callback.invokeMethod(methodName || 'Invoke');
                else
                    callback.invokeMethod(methodName || 'Invoke', arg);
                return true;
            }
        } catch (ex) { }
        // Fallback when sync interop is unavailable (some hosts only expose async).
        if (typeof arg === 'undefined')
            invokeCallback(callback, methodName);
        else if (callback.invokeMethodAsync) {
            try { callback.invokeMethodAsync(methodName || 'Invoke', arg); } catch (ex2) { }
        }
        return false;
    }

    function nativeTvHoldOwnsHiddenArrows() {
        // Android TV Activity already called tvDpadHoldStart via EvaluateJavascript.
        // Swallow the duplicate keydown so we do not reset the 400ms long-press timer.
        return !!(window.K7TvVideo || window.__k7TvNativeRemote);
    }

    function handleHiddenVideoPlayerArrow(key, code, e) {
        if (!_videoPlayerRemoteRef) return false;

        e.preventDefault();
        e.stopImmediatePropagation();

        var keyCode = e.keyCode || 0;
        // L/R while chrome is hidden: short-skip vs long-scrub via tvDpadHold*.
        // Web keyboard never gets the native EvaluateJavascript call - start the hold here.
        if (key === 'ArrowLeft' || code === 'ArrowLeft' || keyCode === 37 || keyCode === 21) {
            if (nativeTvHoldOwnsHiddenArrows())
                return true;
            if (window.K7 && K7.tvDpadHoldStart)
                K7.tvDpadHoldStart('ArrowLeft', keyCode);
            else
                invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSkipDirection', -1);
            return true;
        }
        if (key === 'ArrowRight' || code === 'ArrowRight' || keyCode === 39 || keyCode === 22) {
            if (nativeTvHoldOwnsHiddenArrows())
                return true;
            if (window.K7 && K7.tvDpadHoldStart)
                K7.tvDpadHoldStart('ArrowRight', keyCode);
            else
                invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSkipDirection', 1);
            return true;
        }
        if (window.SpatialNavigation) SpatialNavigation.pause();
        if (key === 'ArrowUp' || code === 'ArrowUp' || keyCode === 38 || keyCode === 19) {
            invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteVolumeUp');
        } else if (key === 'ArrowDown' || code === 'ArrowDown' || keyCode === 40 || keyCode === 20) {
            invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteVolumeDown');
        } else {
            return false;
        }
        return true;
    }

    // Arrows on the focused seek bar, outside edit mode. Same rules as SeekBarKeyPolicy (C#).
    function handleFocusedSeekBarArrow(el, overlay, arrowKey, e) {
        if (!el || !el.classList || !el.classList.contains('seekbar-container') || isEditing(el)) return false;

        if (arrowKey === 'ArrowLeft' || arrowKey === 'ArrowRight') {
            if (!K7.SeekBar._shownBySkip && !K7.SeekBar.arrowsMoveCursor(el)) return false;
            e.preventDefault();
            e.stopImmediatePropagation();
            if (nativeTvHoldOwnsHiddenArrows()) return true;
            if (K7.SeekBar._shownBySkip) K7.tvDpadHoldStart(arrowKey, e.keyCode || 0);
            else K7.beginSeekBarScrub(arrowKey === 'ArrowLeft' ? -1 : 1);
            return true;
        }

        K7.SeekBar._shownBySkip = false;
        // The bar is as wide as the screen: go up to play, not to whatever sits above its center.
        if (arrowKey === 'ArrowUp' && K7.SeekBar.arrowsMoveCursor(el) && !overlay.querySelector('.skip-overlay, .credits-card')) {
            var play = overlay.querySelector('.play-pause-btn');
            if (play) {
                play.focus();
                e.preventDefault();
                e.stopImmediatePropagation();
                return true;
            }
        }
        return false;
    }

    // Soft-notify Blazor that chrome should be considered visible - async only, never per-step.
    var _videoOverlayShownNotifyAt = 0;
    function notifyVideoRemoteOverlayShown() {
        var now = Date.now();
        if (now - _videoOverlayShownNotifyAt < 500) return;
        _videoOverlayShownNotifyAt = now;
        invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteOverlayShown');
    }

    // Left / Right with the controls hidden: choose a button of the next-episode card, do not seek.
    window.K7 = window.K7 || {};
    window.K7.selectCreditsCardButton = function (right) {
        if (!_videoPlayerRemoteRef || !document.querySelector('.video-controls-overlay .credits-card')) return false;
        invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteCreditsArrow', right);
        return true;
    };

    function handleHiddenVideoPlayerSelect(e) {
        e.preventDefault();
        e.stopImmediatePropagation();
        // Skip intro/outro and the next-episode card take the key: the controls stay hidden.
        var offered = document.querySelector('.video-controls-overlay .credits-card-selected')
            || document.querySelector('.video-controls-overlay .credits-card .k7-btn, .video-controls-overlay .skip-overlay .k7-btn');
        if (offered) {
            offered.click();
            return;
        }
        swallowNextEnterClick();
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);

        K7.SeekBar._shownBySkip = false;
        // Show chrome in the DOM immediately even if the Blazor circuit is wedged.
        var overlay = document.querySelector('.video-controls-overlay');
        if (overlay) {
            overlay.classList.remove('controls-hidden', 'seekbar-scrubbing');
            overlay.classList.add('controls-visible');
            var seekbar = overlay.querySelector('.seekbar-container');
            if (seekbar) {
                // Never leave the seekbar in edit/scrub mode when merely opening chrome -
                // that traps DPAD on the bar.
                seekbar.removeAttribute('data-sn-editing');
                if (window.K7 && K7.SeekBar) K7.SeekBar.clearLocalScrub(seekbar);
            }
            if (window.SpatialNavigation) {
                try { SpatialNavigation.resume(); } catch (exSn) { }
                try { SpatialNavigation.makeFocusable(); } catch (exMf) { }
            }
            try {
                if (seekbar) seekbar.focus({ preventScroll: true });
                else overlay.focus({ preventScroll: true });
            } catch (ex) { }
        }
        if (window.SpatialNavigation) SpatialNavigation.resume();
        // Sync Blazor _showOverlay via sync invokeMethod when possible (async stalls leave
        // progress re-renders re-applying controls-hidden).
        if (_videoPlayerRemoteRef) {
            try {
                if (_videoPlayerRemoteRef.invokeMethod)
                    _videoPlayerRemoteRef.invokeMethod('OnRemoteSelect');
                else
                    invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSelect');
            } catch (exSelect) {
                invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSelect');
            }
        }
    }

    function invokeCallbackAsync(callback, methodName, arg) {
        if (!callback) return;
        try {
            if (typeof arg === 'undefined') {
                if (callback.invokeMethodAsync) callback.invokeMethodAsync(methodName || 'Invoke');
            } else if (callback.invokeMethodAsync) {
                callback.invokeMethodAsync(methodName || 'Invoke', arg);
            }
        } catch (ex) { }
    }

    // Enter Handling

    function handleEnter(e) {
        var active = document.activeElement;
        if (!active || active === document.body) return;

        if (window.K7 && window.K7._suppressEnterUntilKeyUp) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        // Text inputs: let Enter pass through so form/Blazor handlers can fire
        if (active && isTextInput(active) && !isActivatable(active)) return;

        // Textareas need Enter for line breaks (only when in edit mode)
        if (active.tagName && active.tagName.toLowerCase() === 'textarea' && isEditing(active)) return;

        // If inside a hidden overlay, route OK/Enter to the player instead of focused controls.
        var videoOverlay = getVideoControlsOverlay(active);
        if (videoOverlay && isVideoControlsHidden(videoOverlay)) {
            handleHiddenVideoPlayerSelect(e);
            return;
        }

        // Seekbar scrub commit even when focus left the seekbar (Android TV blur).
        if (commitVideoSeekBarScrubIfAny()) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        // Remote panel outside seekbar edit must never stay SN-paused.
        var remotePanel = document.querySelector('.remote-control-panel');
        if (remotePanel && !remotePanel.querySelector('.seekbar-container[data-sn-editing]'))
            resumeAfterSeekBarCommit();

        // Long-press on [data-longpress]: block native Enter navigation on the <a> itself.
        // On TV, handleMediaCardLongPressKeyDown already owns timing and returns before this
        // runs. On desktop/mobile, MediaCard's own OnKeyDown/OnKeyUp own the short vs long
        // press timing, so the keydown must keep bubbling to Blazor - do not stop propagation
        // here or the component's @onkeydown handler never fires and Enter stops navigating.
        var longPressContainer = active.closest('[data-longpress]');
        if (longPressContainer) {
            e.preventDefault();
            var card = longPressContainer.closest('.media-card');
            var openMenu = card && card.querySelector('.k7-menu-dropdown--open');
            if (openMenu) {
                var menuItem = openMenu.querySelector('.k7-menu-item');
                if (menuItem) menuItem.focus({ preventScroll: true });
            }
            return;
        }

        if (toggleActivatableEdit(active.closest('[data-sn-activatable]') || active)) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (active && active.closest && active.closest('.k7-sortable-list__handle')
            && active.closest('.k7-sortable-list--keyboard-grab')) {
            active.dispatchEvent(new CustomEvent('sn:editcommit', { bubbles: false }));
            if (window.SpatialNavigation) SpatialNavigation.resume();
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        // Focus often sits on SVG/span inside K7IconButton - activate the real control.
        var control = (active.closest && active.closest('button, a, [role="button"], [role="switch"]')) || active;
        var tag = (control.tagName || '').toLowerCase();
        var role = control.getAttribute('role') || '';
        if (tag === 'button' || tag === 'a') {
            if (document.documentElement.classList.contains('platform-tv') && getLongPressContainer(control)) {
                e.preventDefault();
                return;
            }
            if (control !== active) {
                control.click();
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            // Native button/a elements receive click from Enter/DpadCenter natively.
            return;
        }
        if (role === 'button' || role === 'switch') {
            control.click();
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }
        // Fallback: any focusable element (e.g. table rows) gets click on Enter
        var focusable = (active.closest && active.closest('.focusable')) || active;
        if (focusable.classList && focusable.classList.contains('focusable')) {
            focusable.click();
            e.preventDefault();
            e.stopImmediatePropagation();
        }
    }

    function handleKeyUp(e) {
        var key = e.key;
        var code = e.code || '';

        if (_sortableListPausedSn && (key === 'ArrowUp' || key === 'ArrowDown')) {
            _sortableListPausedSn = false;
            if (window.SpatialNavigation) SpatialNavigation.resume();
        }

        if (key === 'ArrowLeft' || key === 'ArrowRight' || code === 'ArrowLeft' || code === 'ArrowRight'
            || e.keyCode === 37 || e.keyCode === 39 || e.keyCode === 21 || e.keyCode === 22) {
            // Web keyboard starts the hold from handleHiddenVideoPlayerArrow; always stop it
            // on keyup even if long-press already revealed chrome (interval would keep scrubbing).
            if (window.K7 && K7.tvDpadHoldStop && window.K7._tvDpadHold)
                K7.tvDpadHoldStop(true);
            var overlay = getVideoControlsOverlay(document.activeElement);
            if (overlay && isVideoControlsHidden(overlay)) {
                // Phone/Tablet keyboard accumulate-seek commits on keyup. TV/Desktop already
                // opened seekbar edit on keydown (overlay no longer hidden).
                e.preventDefault();
                if (_videoPlayerRemoteRef) invokeCallbackSync(_videoPlayerRemoteRef, 'OnRemoteSeekCommit');
                if (window.SpatialNavigation) SpatialNavigation.resume();
                return;
            }
        }

        if (!isEnterKey(key, code, e.keyCode)) return;

        if (handleMediaCardLongPressKeyUp(e)) return;

        if (window.K7 && window.K7._suppressEnterUntilKeyUp) {
            window.K7._suppressEnterUntilKeyUp = false;
            e.preventDefault();
            e.stopImmediatePropagation();
            window.K7._swallowNextEnterClick = true;
            setTimeout(function () {
                if (window.K7) window.K7._swallowNextEnterClick = false;
            }, 50);
            var callbacks = window.K7._enterSuppressCallbacks
                ? window.K7._enterSuppressCallbacks.splice(0)
                : [];
            setTimeout(function () {
                for (var i = 0; i < callbacks.length; i++) {
                    try { callbacks[i](); } catch (err) { /* ignore */ }
                }
            }, 0);
            var openMenu = document.querySelector('.k7-menu-dropdown--open');
            if (openMenu) {
                var menuItem = openMenu.querySelector('.k7-menu-item');
                if (menuItem) menuItem.focus({ preventScroll: true });
            }
            return;
        }
    }

    // Escape / Back Handling

    function findMediaCardForMenu(openMenu) {
        if (!openMenu) return null;
        if (window.K7 && K7._menuPositionAnchor && K7._menuPositionAnchor.closest) {
            var fromAnchor = K7._menuPositionAnchor.closest('.media-card');
            if (fromAnchor) return fromAnchor;
        }
        var card = openMenu.closest('.media-card');
        if (card) return card;
        if (openMenu._k7MenuAnchor && openMenu._k7MenuAnchor.closest) {
            return openMenu._k7MenuAnchor.closest('.media-card');
        }
        return null;
    }

    // Back closes the submenu first and returns to the line it came from.
    function leaveOpenMenuPanel() {
        var back = document.querySelector('.k7-menu-dropdown--open .k7-menu-panel > .k7-menu-back');
        if (!back) return false;
        back.click();
        return true;
    }

    function closeOpenK7MenuDropdowns() {
        var menus = document.querySelectorAll('.k7-menu-dropdown.k7-menu-dropdown--open');
        if (!menus.length) return false;

        var closedAny = false;
        var seenCards = [];

        for (var m = menus.length - 1; m >= 0; m--) {
            var openMenu = menus[m];
            var card = findMediaCardForMenu(openMenu);
            if (card && seenCards.indexOf(card) === -1) {
                seenCards.push(card);
                var container = card.querySelector('[data-longpress]');
                if (container && container._k7MediaCardDotNet) {
                    invokeCallback(container._k7MediaCardDotNet, 'CloseContextMenuFromBackAsync');
                    closedAny = true;
                }
            }
            popLayer(openMenu);
        }

        if (closedAny) return true;

        var openMenu = menus[menus.length - 1];
        var menuUid = openMenu.getAttribute && openMenu.getAttribute('data-sn-layer-uid');

        for (var i = _layers.length - 1; i >= 0; i--) {
            var layer = _layers[i];
            if (!layer.onClose) continue;
            var layerUid = layer.el && layer.el.getAttribute && layer.el.getAttribute('data-sn-layer-uid');
            if (layerElementsMatch(layer.el, openMenu) || (menuUid && layerUid && menuUid === layerUid)) {
                var staleCallback = layer.onClose;
                layer.onClose = null;
                popLayer(layer.el);
                invokeCallback(staleCallback, 'OnLayerClosed');
                return true;
            }
        }

        var backdrops = document.body.querySelectorAll('.k7-backdrop');
        for (var b = backdrops.length - 1; b >= 0; b--) {
            backdrops[b].click();
        }

        return backdrops.length > 0;
    }

    function handleEscape(e) {
        var active = document.activeElement;

        // Seekbar scrub may keep data-sn-editing while focus has drifted to the overlay root.
        if (cancelVideoSeekBarScrubIfAny()) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (active && isEditing(active)) {
            if (isTextInput(active) && isTvLongPressMode()) {
                _tvEditDismissViaBack = true;
            }
            stopEditing(active);
            restoreRangeValue(active);
            active.dispatchEvent(new CustomEvent('sn:editcancel', { bubbles: false }));
            // Keep focus on the input so open search-select hints stay keyboard-navigable.
            if (isTextInput(active) && isOpenSearchSelectRoot(active)) {
                active.focus({ preventScroll: true });
            }
            resumeSpatialNavUnlessSearchSelectOpen(active);
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (isOpenSearchSelectInput(active)) return;

        var sortableGrab = active && active.closest && active.closest('.k7-sortable-list--keyboard-grab');
        if (sortableGrab) {
            var grabHandle = (active.closest && active.closest('.k7-sortable-list__handle'))
                || sortableGrab.querySelector('.k7-sortable-list__handle--grabbing');
            if (grabHandle) {
                stopEditing(grabHandle);
                grabHandle.dispatchEvent(new CustomEvent('sn:editcancel', { bubbles: false }));
            }
            if (window.SpatialNavigation) SpatialNavigation.resume();
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (tryClosePlaybackSettingsLevel()) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (leaveOpenMenuPanel() || closeOpenK7MenuDropdowns()) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        var layer = peekLayer();
        if (layer && layer.type !== 'page') {
            e.preventDefault();
            e.stopImmediatePropagation();

            var isSubmenuLayer = layer.el && (
                layer.el.getAttribute('data-sn-submenu') === 'true' ||
                (layer.el.closest && !!layer.el.closest('.k7-menu--submenu'))
            );

            if (layer.onClose) {
                var isOverlay = layer.type === 'overlay';
                var staleCallback = layer.onClose;
                if (!isOverlay) layer.onClose = null;
                if (!isOverlay) popLayer(layer.el);
                invokeCallback(staleCallback, 'OnLayerClosed', function (ok) {
                    if (!ok) closeLayerDom(layer);
                });
                return;
            }

            if (isSubmenuLayer) {
                popLayer(layer.el);
                var submenuRoot = layer.el.closest('.k7-menu--submenu');
                if (submenuRoot) {
                    var activator = submenuRoot.querySelector('.k7-menu-activator');
                    if (activator) activator.click();
                }
                return;
            }

            if (layer.type === 'overlay' && isVideoPlayerActive() && handleVideoPlayerBack()) {
                return;
            }

            popLayer(layer.el);
            var closeTarget = null;
            var closeSelector = layer.el.getAttribute('data-sn-layer-close');
            if (closeSelector === 'self') {
                closeTarget = layer.el;
            } else if (closeSelector) {
                closeTarget = document.querySelector(closeSelector);
            }
            if (!closeTarget) {
                var parent = layer.el.parentElement;
                while (parent && parent !== document.body) {
                    closeTarget = parent.querySelector(':scope > .k7-backdrop');
                    if (closeTarget) break;
                    parent = parent.parentElement;
                }
            }
            if (closeTarget) {
                closeTarget.click();
            }
            return;
        }

        if (_selectionModeCallback) {
            e.preventDefault();
            e.stopImmediatePropagation();
            invokeCallback(_selectionModeCallback, 'OnSelectionEscape');
            return;
        }

        e.preventDefault();
        e.stopImmediatePropagation();
        if (leaveZone()) return;
        handleBackNav();
    }

    // Zones of the pages with a sidebar (settings, administration): the sidebar, the index of a
    // page and the content. A page without a sidebar that shows an index has the last two.
    // Arrows stay in the zone of the focus. OK on an entry goes into what it
    // opens, Escape comes back to the entry.

    var _zoneContext = null;
    // Asked several times per key press, on every page: a live collection, which the browser reads
    // again only after the page changed.
    var _sidebarPages = document.getElementsByClassName('page-with-sidebar');
    var _splitPages = document.getElementsByClassName('k7-settings-split');
    var _zoneEntryGen = 0;
    var ZONE_ENTRY_POLL_MS = 100;
    var ZONE_ENTRY_ATTEMPTS = 40;
    // How long to wait for the content before the links of the page header will do.
    var ZONE_HEADER_ATTEMPTS = 28;
    var ZONE_SETTLE_ATTEMPTS = 10;
    // How long to wait for the page of the entry to take the place of the one before.
    var ZONE_ARRIVAL_ATTEMPTS = 20;
    var _zoneSideways = false;
    var _zoneUp = false;
    var _zoneKeyPressed = false;
    var _zoneTouched = false;

    function visibleZone(root, selector) {
        var el = root && root.querySelector(selector);
        return el && isElementVisible(el) ? el : null;
    }

    // What holds the index and the detail: the content beside the sidebar, else the split itself.
    function zoneBody() {
        if (_sidebarPages.length > 0) return visibleZone(_sidebarPages[0], '.page-sidebar-body');
        var split = _splitPages[0];
        return split && isElementVisible(split) ? split : null;
    }

    // Read once per key press: the filter below runs for every candidate.
    function getZoneContext() {
        var active = document.activeElement;
        if (_zoneContext && _zoneContext.active === active) return _zoneContext;

        var root = _sidebarPages[0];
        var sidebar = visibleZone(root, '.page-sidebar');
        var body = zoneBody();
        var index = visibleZone(body, '.k7-settings-split__index');
        var detail = visibleZone(body, '.k7-settings-split__detail');
        _zoneContext = {
            active: active,
            sidebar: body ? sidebar : null,
            body: sidebar || !root ? body : null,
            index: detail ? index : null,
            detail: index ? detail : null
        };
        return _zoneContext;
    }

    // The bar that saves or resets a sub-page sits outside of it on screen, and belongs to it.
    var ZONE_DETAIL_BAR = '.k7-settings-action-bar';

    function inDetail(zones, el) {
        if (!zones.detail || !el) return false;
        return zones.detail.contains(el)
            || !!(zones.body && zones.body.contains(el) && el.closest && el.closest(ZONE_DETAIL_BAR))
            || (_headerOfDetail && inHeader(zones, el));
    }

    // The header of the page is above the index and the detail: it goes with the one the focus
    // came from, so that the way down returns there.
    var _headerOfDetail = false;
    var _lastFocused = null;
    document.addEventListener('focusin', function (e) {
        _zoneContext = null;
        var zones = getZoneContext();
        if (!inHeader(zones, e.target)) _headerOfDetail = false;
        else if (!inHeader(zones, _lastFocused)) _headerOfDetail = inDetail(zones, _lastFocused);
        _lastFocused = e.target;
    }, true);

    function inHeader(zones, el) {
        return !!(zones.detail && el && el.closest && zones.body && zones.body.contains(el)
            && el.closest('.k7-settings-split__intro'));
    }

    // Read once per key press, as the zones.
    function isTopOfDetail(zones) {
        if (zones.top === undefined) {
            var line = zones.active.getBoundingClientRect().top;
            zones.top = !getFocusables(zones.detail).some(function (el) {
                return el !== zones.active && el.getBoundingClientRect().bottom <= line + 1;
            });
        }
        return zones.top;
    }

    function isZoneCrossing(el) {
        var zones = getZoneContext();
        var active = zones.active;
        if (!active || active === document.body) return false;
        if (zones.sidebar) {
            // The top menu is above the page: left and right do not lead there. Up does, but only
            // from the sidebar: inside the page, Escape comes first.
            var zone = zones.sidebar.contains(active) ? zones.sidebar : zones.body.contains(active) ? zones.body : null;
            if (_zoneSideways && zone && !zone.contains(el)) return true;

            var inBody = zones.body.contains(active);
            if (_zoneUp && inBody && !zones.body.contains(el)) return true;
            if (!inBody && zones.body.contains(el)) return true;
            if (inBody && zones.sidebar.contains(el)) return true;
        }

        if (!zones.index) return false;
        // Left and right would lead to the links of the page header: only up goes there.
        if (_zoneSideways && zones.index.contains(active)) return !zones.index.contains(el);
        var toDetail = inDetail(zones, el);
        var toHeader = inHeader(zones, el);
        if (inHeader(zones, active)) {
            if (_zoneSideways) return !toHeader;
            return _headerOfDetail ? zones.index.contains(el) : toDetail;
        }
        // Up leads to the header once nothing is left above in the detail.
        if (inDetail(zones, active)) {
            if (toHeader) return !_zoneUp || !isTopOfDetail(zones);
            return !toDetail && (_zoneSideways || !zones.body || zones.body.contains(el));
        }
        return zones.index.contains(active) && toDetail;
    }

    // The top menu stays on screen while the page scrolls under it: it would always be the closest
    // target above. Up goes there only once nothing of the page is left above, seen or not.
    function isMenuBeforePage(el) {
        if (!_zoneUp || !el.closest('.app-nav')) return false;
        var zones = getZoneContext();
        var active = zones.active;
        if (!active || active === document.body || !active.closest || active.closest('.app-nav')) return false;
        if (zones.pageAbove === undefined) zones.pageAbove = hasPageAbove(active);
        return zones.pageAbove;
    }

    // Read once per key press. The first controls of a page are its highest ones: the search
    // stops at once unless the focus is already at the top.
    function hasPageAbove(active) {
        var line = active.getBoundingClientRect().top;
        return Array.prototype.some.call(document.querySelectorAll(FOCUSABLE), function (el) {
            if (el === active || el.disabled || el.offsetWidth === 0 || el.contains(active)) return false;
            if (el.closest('.app-nav, .app-nav-popover, .k7-mini-player, .k7-back-to-top')) return false;
            return el.getBoundingClientRect().bottom <= line + 1 && isReachable(el, null);
        });
    }

    function focusInZone(zone, target) {
        if (!target) return false;
        var section = zone.closest('[data-sn-section]');
        if (section) {
            // The section would otherwise send the focus back to where it was last.
            _currentSectionId = section.getAttribute('data-sn-section');
            _sectionLastFocused[_currentSectionId] = target;
        }
        applyDomFocus(target);
        return document.activeElement === target;
    }

    // Links to another page of the menu, whose sidebar may be another one.
    var ZONE_LINK = '.settings-mirror-link, [data-zone-link], [data-zone-back]';

    // Not what gives a choice up (.setting-override): one OK too many would undo it.
    function firstInZone(zone, contentOnly) {
        var items = getFocusables(zone);
        for (var i = 0; i < items.length; i++) {
            if (!items[i].closest('.k7-settings-split__back, header:has([data-zone-back]), .admin-page-header, .setting-override, ' + ZONE_LINK)) return items[i];
        }
        return contentOnly ? null : items[0] || null;
    }

    function currentInZone(zone, selector) {
        var items = Array.from(zone.querySelectorAll(selector)).filter(isElementVisible);
        return items[0] || null;
    }

    // The entry of an index the focus was last on. The arrows may be ahead of the page: its
    // aria-current entry would send them back.
    var _lastIndexHref = null;
    document.addEventListener('focusin', function (e) {
        var link = e.target.closest && e.target.closest('.k7-settings-split__index a[href]');
        if (link) _lastIndexHref = link.href;
    }, true);

    function lastIndexEntry(index) {
        return Array.from(index.querySelectorAll('a[href]')).filter(function (a) {
            return a.href === _lastIndexHref && isElementVisible(a);
        })[0] || indexEntry(index);
    }

    function indexEntry(index) {
        return currentInZone(index, '[aria-current="page"]') || firstInZone(index);
    }

    function isPageOf(address, path) {
        return address === path || address.indexOf(path + '/') === 0;
    }

    function pageRoot() {
        var body = zoneBody();
        return body && (body.querySelector('.k7-settings-split') || body.querySelector('.page-content > *'));
    }

    // Whether the page of an address is the one on screen, and not still the one before.
    function isPageShown(path, before, fromIndex) {
        var current = fromIndex && document.querySelector('.k7-settings-split__index [aria-current="page"][href]');
        if (current) return new URL(current.href, window.location.href).pathname === path;
        return !before || !before.isConnected;
    }

    // The page an entry opens loads on its own time: wait for something to focus in it, and
    // give up as soon as the user went elsewhere.
    function enterZoneOf(link) {
        var gen = ++_zoneEntryGen;
        // From the detail of a page, its counterpart opens on the detail too.
        var fromIndex = !!link.closest('.k7-settings-split__index')
            || (_headerOfDetail && !!link.closest('.k7-settings-split__intro'));
        var path = new URL(link.href, window.location.href).pathname;
        // The address changes before the page does: what the page before shows must not get the
        // focus, which would be lost with it.
        var before = isPageOf(window.location.pathname, path) ? null : pageRoot();
        var attempts = ZONE_ENTRY_ATTEMPTS;
        var entered = null;
        var settle = ZONE_SETTLE_ATTEMPTS;

        function attempt() {
            if (gen !== _zoneEntryGen) return;
            var active = document.activeElement;
            // The arrows already moved on in the index: only what a new drawing of it loses is
            // given back.
            if (entered && !fromIndex && active !== entered && _lastIndexHref !== entered.href
                && entered.closest('.k7-settings-split__index')) {
                keepPreviewFocus(window.location.pathname);
                return;
            }
            var moved = active && active !== document.body && active !== link && active !== entered
                && !(active.closest && active.closest('.page-sidebar, .k7-settings-split__index'));
            if (moved) return;

            // The page may replace what just got the focus while it loads.
            if (entered && active === entered) {
                if (--settle > 0) setTimeout(attempt, ZONE_ENTRY_POLL_MS);
                return;
            }

            var arrived = isPageOf(window.location.pathname, path)
                && (attempts <= ZONE_ARRIVAL_ATTEMPTS || isPageShown(path, before, fromIndex));
            if (arrived && !peekLayer()) {
                _zoneContext = null;
                var body = zoneBody();
                var index = visibleZone(body, '.k7-settings-split__index');
                var detail = visibleZone(body, '.k7-settings-split__detail');
                var zone = fromIndex ? detail : index || body;
                var target = zone && (zone === index
                    ? indexEntry(index)
                    : currentInZone(zone, '[data-zone-start]') || firstInZone(zone, attempts > ZONE_HEADER_ATTEMPTS));
                // A sub-page with nothing but its bar.
                if (!target && fromIndex && attempts <= ZONE_HEADER_ATTEMPTS) {
                    var bar = visibleZone(body, ZONE_DETAIL_BAR);
                    target = bar && firstInZone(bar);
                }
                if (target && focusInZone(zone, target)) {
                    entered = target;
                } else if (attempts === 1 && body) {
                    // Nothing to focus (an empty page): in the page all the same, Escape leaves it.
                    body.setAttribute('tabindex', '-1');
                    body.focus({ preventScroll: true });
                }
            }

            if (--attempts > 0) setTimeout(attempt, ZONE_ENTRY_POLL_MS);
        }

        setTimeout(attempt, ZONE_ENTRY_POLL_MS);
    }

    // A click without a pointer: Enter, or OK on a remote. Browsers do not agree on the click count
    // of a key (0 or 1), so the last input decides. Listens first, on the window: the router
    // handles the same click, before or after depending on which script loaded first.
    window.addEventListener('keydown', function (e) {
        _zoneKeyPressed = true;
        // The back gesture of a phone comes as a key too.
        if (e.key !== 'GoBack' && e.key !== 'XF86Back') _zoneTouched = false;
    }, true);
    window.addEventListener('pointerdown', function (e) {
        _zoneKeyPressed = false;
        _zoneTouched = e.pointerType === 'touch';
    }, true);
    window.addEventListener('click', function (e) {
        if ((e.detail !== 0 && !_zoneKeyPressed) || !e.target.closest) return;
        if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        var link = e.target.closest('.page-sidebar a[href], .k7-settings-split__index a[href]')
            || e.target.closest(ZONE_LINK);
        if (link && link.href) enterZoneOf(link);
        // Already open (a preview): going into it is not one more step in the history.
        if (link && link.href === window.location.href && link.closest('.k7-settings-split__index')) e.preventDefault();
        var toggle = e.target.closest('.page-sidebar details.nav-group > summary');
        _groupOpenedByKey = toggle && !toggle.parentElement.open ? toggle.parentElement : null;
    }, true);

    // The arrows preview the entries of an index once they stop on one: the detail follows, the
    // focus stays. Only where both are on screen, never with the mouse (it would change the page on
    // its way to the detail) nor over changes that are not saved. The preview takes the place of
    // the one before in the history.
    var ZONE_PREVIEW_MS = 200;
    // Further along a list, until the arrows stop: a page drawn on the way would hold them up.
    var ZONE_PREVIEW_RUN_MS = 350;
    var ZONE_ARROW_RUN_MS = 700;
    var _zoneArrowAt = 0;
    var _zoneArrowRun = false;
    var _zonePreviewTimer = null;
    var _zoneArrowPressed = false;

    window.addEventListener('keydown', function (e) {
        clearTimeout(_zonePreviewTimer);
        // The remote of a TV often sends the key code alone.
        _zoneArrowPressed = /^Arrow/.test(e.key) || [19, 20, 21, 22, 37, 38, 39, 40].indexOf(e.keyCode) !== -1;
        if (_zoneArrowPressed) {
            _zoneArrowRun = Date.now() - _zoneArrowAt < ZONE_ARROW_RUN_MS;
            _zoneArrowAt = Date.now();
        }
    }, true);
    window.addEventListener('pointerdown', function () {
        clearTimeout(_zonePreviewTimer);
        _zoneArrowPressed = false;
    }, true);

    function previewLink(el) {
        var zones = getZoneContext();
        var link = zones.index && zones.index.contains(el) && el.closest('a[href]');
        if (!link || link.getAttribute('aria-current') === 'page') return null;
        // An entry may lead to another page of the menu: OK only.
        var back = link.closest('.k7-settings-split').querySelector('.k7-settings-split__back');
        var base = back && back.href && new URL(back.href, window.location.href).pathname + '/';
        return base && new URL(link.href, window.location.href).pathname.indexOf(base) === 0 ? link : null;
    }

    document.addEventListener('focusin', function (e) {
        clearTimeout(_zonePreviewTimer);
        if (!_zoneArrowPressed || !window.Blazor || !previewLink(e.target)) return;
        _zonePreviewTimer = setTimeout(function () {
            if (document.activeElement !== e.target || peekLayer()) return;
            _zoneContext = null;
            var link = previewLink(e.target);
            if (!link || document.querySelector('.page-sidebar-body [data-unsaved], .k7-settings-split [data-unsaved]')) return;
            keepPreviewFocus(new URL(link.href, window.location.href).pathname);
            window.Blazor.navigateTo(link.href, { replaceHistoryEntry: true });
        }, _zoneArrowRun ? ZONE_PREVIEW_RUN_MS : ZONE_PREVIEW_MS);
    });

    // A sub-page is often a page of its own, which draws the index again, maybe twice while it
    // loads: the focus goes back to the entry each time, as soon as the page changed and before it
    // is painted, so that the ring does not blink.
    var ZONE_PREVIEW_POLL_MS = 30;
    var ZONE_PREVIEW_KEEP_MS = 4000;
    var _zonePreviewKeeper = null;
    var _zonePreviewObserver = null;

    function stopPreviewKeeper() {
        clearInterval(_zonePreviewKeeper);
        _zonePreviewKeeper = null;
        if (_zonePreviewObserver) _zonePreviewObserver.disconnect();
        _zonePreviewObserver = null;
    }

    function keepPreviewFocus(path) {
        stopPreviewKeeper();
        var until = Date.now() + ZONE_PREVIEW_KEEP_MS;

        function keep() {
            var active = document.activeElement;
            var lost = !active || active === document.body;
            if (Date.now() > until || peekLayer() || (!lost && !active.closest('.k7-settings-split__index'))) {
                stopPreviewKeeper();
                return;
            }
            if (!lost || window.location.pathname !== path) return;
            var index = visibleZone(document, '.k7-settings-split__index');
            if (index) focusInZone(index, lastIndexEntry(index));
        }

        _zonePreviewKeeper = setInterval(keep, ZONE_PREVIEW_POLL_MS);
        _zonePreviewObserver = new MutationObserver(keep);
        _zonePreviewObserver.observe(document.body, { childList: true, subtree: true });
    }

    // What had the focus is gone (a button that shows only while there is something to undo): stay
    // in the zone, the browser would start again from the top of the page.
    function restoreZone() {
        var active = document.activeElement;
        if (!_shownZone || (active && active !== document.body) || peekLayer()) return false;
        var zones = getZoneContext();
        // The index of a preview is on its way back.
        if (_zonePreviewKeeper && !zones.index) return true;
        var zone = zones[_shownZone] || zones.body;
        return !!zone && focusInZone(zone, zone === zones.index ? lastIndexEntry(zone) : firstInZone(zone));
    }

    // Which zone has the keyboard, for layout.css: the others are dimmed and the keys that work
    // are shown, for a moment on a zone change (always on TV). The pointer hides both.
    var ZONE_HINT_MS = 4000;
    var _shownZone = null;
    var _zoneHintTimer = null;

    function currentZoneName(active) {
        var zones = getZoneContext();
        if (zones.sidebar && zones.sidebar.contains(active)) return 'sidebar';
        if (zones.index && zones.index.contains(active)) return 'index';
        if (inDetail(zones, active)) return 'detail';
        if (!zones.body || !zones.body.contains(active)) return null;
        // Narrow windows show the sub-page without its index: Escape leads to it all the same.
        return !zones.index && visibleZone(zones.body, '.k7-settings-split--detail-open') ? 'detail' : 'body';
    }

    function showZone() {
        var html = document.documentElement;
        if (_sidebarPages.length === 0) {
            if (_shownZone) setShownZone(null);
            return;
        }
        if (!html.classList.contains('platform-tv') && !(_zoneKeyPressed && K7.isKeyboardNavMode())) return;

        var active = document.activeElement;
        // A menu or a dialog is still part of the zone it was opened from.
        if (!active || active === document.body || peekLayer()) return;
        var name = currentZoneName(active);
        if (!name && !active.closest('.app-nav')) return;
        if (name !== _shownZone) setShownZone(name);
    }

    function setShownZone(name) {
        var html = document.documentElement;
        _shownZone = name;
        clearTimeout(_zoneHintTimer);
        if (!name) {
            html.removeAttribute('data-nav-zone');
            html.removeAttribute('data-nav-hint');
            return;
        }
        html.setAttribute('data-nav-zone', name);
        html.setAttribute('data-nav-hint', '');
        _zoneHintTimer = setTimeout(function () { html.removeAttribute('data-nav-hint'); }, ZONE_HINT_MS);
    }

    document.addEventListener('focusin', showZone);
    document.addEventListener('keyup', function () {
        // The page may have changed since the focus moved.
        _zoneContext = null;
        showZone();
    });
    // Back to the keyboard after the mouse: tell the keys again.
    window.addEventListener('pointerdown', function () {
        if (_shownZone && !document.documentElement.classList.contains('platform-tv')) setShownZone(null);
    }, true);

    // The place in the history (Blazor numbers its entries) of a sub-page opened from its index.
    var _openedFromIndex = null;
    window.addEventListener('click', function (e) {
        var link = e.target.closest && e.target.closest('.k7-settings-split__index a[href]');
        if (!link) return;
        _openedFromIndex = {
            path: new URL(link.href, window.location.href).pathname,
            position: historyPosition() + 1
        };
    }, true);

    function historyPosition() {
        return window.history.state ? window.history.state._index : NaN;
    }

    // The index is the page before when the sub-page was opened from it. Otherwise (a search, a
    // link to another menu) it takes the place of the sub-page, so that going back once more does
    // not return to it.
    function replaceWithIndex() {
        var back = visibleZone(document, '.k7-settings-split__back');
        if (!back || !back.href || !window.Blazor) return false;
        if (_openedFromIndex && _openedFromIndex.path === window.location.pathname
            && _openedFromIndex.position === historyPosition()) return false;
        window.Blazor.navigateTo(back.href, { replaceHistoryEntry: true });
        return true;
    }

    // The index comes back on screen with the focus on the entry that was left.
    function focusIndexAfterBack(path) {
        var gen = _zoneEntryGen;
        var attempts = ZONE_ENTRY_ATTEMPTS;
        var timer = setInterval(function () {
            if (gen !== _zoneEntryGen || --attempts <= 0) {
                clearInterval(timer);
                return;
            }
            if (window.location.pathname === path) return;
            var index = visibleZone(document, '.k7-settings-split__index');
            if (!index) return;
            clearInterval(timer);
            var entry = Array.from(index.querySelectorAll('a[href]')).filter(function (a) {
                return new URL(a.href, window.location.href).pathname === path;
            })[0];
            focusInZone(index, entry || indexEntry(index));
        }, ZONE_ENTRY_POLL_MS);
    }

    // Back from the detail to its entry, then from the page to the sidebar.
    function leaveZone() {
        _zoneContext = null;
        _zoneEntryGen++;
        // Back on a touch screen goes to the previous page, as everywhere.
        if (_zoneTouched) return false;

        var zones = getZoneContext();
        // Nothing has the focus, or something that cannot be moved from: in the page all the same.
        var active = zones.active && zones.active.matches(FOCUSABLE + ', input, textarea, select, button, a[href], summary, [tabindex="0"]')
            ? zones.active
            : zones.body;
        if (inDetail(zones, active))
            return focusInZone(zones.index, indexEntry(zones.index));

        // A sub-page that hides its index (narrow windows) goes back to it first. The sidebar
        // may be hidden too.
        if (!zones.index && (!zones.sidebar || zones.body.contains(active))
            && visibleZone(document, '.k7-settings-split--detail-open')) {
            focusIndexAfterBack(window.location.pathname);
            return replaceWithIndex();
        }

        if (!active) return false;
        if (!zones.sidebar || !zones.body.contains(active)) return false;

        // A page opened from another one of the same entry goes back to it before the sidebar.
        var parent = visibleZone(zones.body, '[data-zone-back]');
        if (parent && window.Blazor) {
            if (historyPosition() > 0) return false;
            window.Blazor.navigateTo(parent.href, { replaceHistoryEntry: true });
            return true;
        }

        var entry = currentInZone(zones.sidebar, '.nav-link.active')
            || currentInZone(zones.sidebar, '.nav-group--active .nav-group-toggle')
            || firstInZone(zones.sidebar);
        return focusInZone(zones.sidebar, entry);
    }

    function handleBackKey(e) {
        var key = e.key;
        if (key === 'Backspace') {
            var active = document.activeElement;
            if (active && isTextInput(active) && (isEditing(active) || !isActivatable(active)))
                return;

            var layer = peekLayer();
            // On dialogs, only Escape (and platform back keys) close - keyboard Backspace
            // is reserved for editing (PIN pad, etc.).
            if (layer && layer.type === 'dialog')
                return;
        } else if (key !== 'GoBack' && key !== 'XF86Back') {
            return;
        }
        handleEscape(e);
    }

    function handleBackNav() {
        if (isVideoPlayerActive()) {
            if (handleVideoPlayerBack()) return;
            return;
        }

        var path = window.location.pathname;
        if (_homePattern.test(path)) {
            if (_homeEscapeTimer) {
                clearTimeout(_homeEscapeTimer);
                _homeEscapeTimer = null;
                if (_homeEscapeCallback) invokeCallback(_homeEscapeCallback, 'OnHomeEscapeSecond');
                return;
            }
            if (_homeEscapeCallback) invokeCallback(_homeEscapeCallback, 'OnHomeEscapeFirst');
            _homeEscapeTimer = setTimeout(function () { _homeEscapeTimer = null; }, 3000);
            return;
        }

        // Block back navigation on auth pages (no navbar flicker)
        if (/^\/(sign-in|sign-up|linkdevice|select-profile|select-user)(\/|$)/.test(path)) {
            return;
        }

        var previousUrl = window.location.href;
        window.history.back();
        var checkCount = 0;
        var checker = setInterval(function () {
            checkCount++;
            if (window.location.href !== previousUrl || checkCount > 10) {
                clearInterval(checker);
                setTimeout(function () {
                    if (shouldRefocusPage(document.activeElement)) {
                        ensurePageFocus();
                    }
                }, 100);
            }
        }, 50);
    }

    function closeLayerDom(layer) {
        if (!layer || !layer.el) return;
        popLayer(layer.el);
        var closeTarget = null;
        var closeSelector = layer.el.getAttribute('data-sn-layer-close');
        if (closeSelector === 'self') {
            closeTarget = layer.el;
        } else if (closeSelector) {
            closeTarget = document.querySelector(closeSelector);
        }
        if (!closeTarget) {
            var parent = layer.el.parentElement;
            while (parent && parent !== document.body) {
                closeTarget = parent.querySelector(':scope > .k7-backdrop');
                if (closeTarget) break;
                parent = parent.parentElement;
            }
        }
        if (closeTarget) closeTarget.click();
    }

    function invokeCallback(callback, methodName, onComplete) {
        if (!callback) {
            if (onComplete) onComplete(false);
            return;
        }
        if (callback.invokeMethodAsync) {
            try {
                var promise = callback.invokeMethodAsync(methodName || 'Invoke');
                if (promise && promise.then) {
                    promise.then(
                        function () { if (onComplete) onComplete(true); },
                        function () { if (onComplete) onComplete(false); }
                    );
                } else if (onComplete) {
                    onComplete(true);
                }
            } catch (ex) {
                if (onComplete) onComplete(false);
            }
            return;
        }
        if (typeof callback === 'function') callback();
        if (onComplete) onComplete(true);
    }

    // Key Handler

    function isOpenSearchSelectInput(el) {
        return !!(el && el.closest && el.closest('.k7-search-select--open'));
    }

    function isPrintableCharacterKey(e) {
        return e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey;
    }

    function handleKeyDown(e) {
        var key = e.key;
        var layer = peekLayer();
        _zoneContext = null;
        editOnTyping(e);
        if (!isEnterKey(key, e.code, e.keyCode)) _searchIntentAt = 0;
        // The remote of a TV often sends the key code alone.
        _zoneSideways = key === 'ArrowLeft' || key === 'ArrowRight' || [21, 22, 37, 39].indexOf(e.keyCode) !== -1;
        _zoneUp = key === 'ArrowUp' || [19, 38].indexOf(e.keyCode) !== -1;
        var isArrow = _zoneSideways || _zoneUp || key === 'ArrowDown' || [20, 40].indexOf(e.keyCode) !== -1;
        if ((isArrow || key === 'Escape' || key === 'GoBack' || key === 'XF86Back') && restoreZone() && isArrow) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        if (!window.__snBlurAdded) {
            window.__snBlurAdded = true;
            document.addEventListener('blur', function (ev) {
                if (!ev.target || !ev.target.hasAttribute || !ev.target.hasAttribute('data-sn-editing')) return;
                var editingEl = ev.target;
                // Seekbar/slider: Android TV WebView often blurs mid-edit; keep editing and refocus.
                // Explicit OK (commit) or Back (cancel) still exit via toggleActivatableEdit / Escape.
                var role = editingEl.getAttribute('role') || '';
                if (editingEl.classList.contains('seekbar-container') || role === 'slider') {
                    setTimeout(function () {
                        if (!editingEl.isConnected || !editingEl.hasAttribute('data-sn-editing')) return;
                        if (document.activeElement !== editingEl)
                            editingEl.focus({ preventScroll: true });
                    }, 0);
                    return;
                }
                // Other non-text activatables and desktop blur-to-commit keep the old behavior.
                // Sortable handles stay in grab mode across Blazor re-renders after arrow moves.
                if (editingEl.classList.contains('k7-sortable-list__handle')
                    || (editingEl.closest && editingEl.closest('.k7-sortable-list__handle'))) {
                    setTimeout(function () {
                        var grabbed = document.querySelector('.k7-sortable-list__handle--grabbing');
                        if (grabbed && document.activeElement !== grabbed)
                            grabbed.focus({ preventScroll: true });
                        else if (editingEl.isConnected)
                            editingEl.setAttribute('data-sn-editing', 'true');
                    }, 0);
                    return;
                }
                if (!isTextInput(editingEl) || !isTvLongPressMode()) {
                    stopEditing(editingEl);
                    if (window.SpatialNavigation) SpatialNavigation.resume();
                    return;
                }
                if (_tvEditDismissViaBack) {
                    _tvEditDismissViaBack = false;
                    return;
                }
                // TV text inputs: blur right after edit start is usually a spurious WebView/IME
                // side effect while the keyboard opens. Later blur (IME Back) should exit edit
                // mode in one step instead of leaving data-sn-editing set.
                setTimeout(function () {
                    if (!editingEl.isConnected || !editingEl.hasAttribute('data-sn-editing')) return;
                    if (document.activeElement === editingEl) return;
                    if (Date.now() - _tvTextEditStartedAt < TV_TEXT_EDIT_BLUR_GRACE_MS) {
                        editingEl.focus({ preventScroll: true });
                        requestSoftKeyboard(editingEl);
                        return;
                    }
                    stopEditing(editingEl);
                    editingEl.dispatchEvent(new CustomEvent('sn:editcancel', { bubbles: false }));
                    if (isOpenSearchSelectRoot(editingEl)) {
                        editingEl.focus({ preventScroll: true });
                    }
                    resumeSpatialNavUnlessSearchSelectOpen(editingEl);
                }, 50);
            }, true);
        }

        var activeEl = document.activeElement;
        var searchRoot = activeEl && activeEl.closest ? activeEl.closest('.k7-search-select') : null;
        if (searchRoot) {
            if (isPrintableCharacterKey(e)) {
                var searchInput = searchRoot.querySelector('input, textarea');
                if (searchInput && isEditing(searchInput)) {
                    if (window.SpatialNavigation) SpatialNavigation.pause();
                    return;
                }
            }
            if (searchRoot.classList.contains('k7-search-select--open')) {
                if (key === 'ArrowDown' || key === 'ArrowUp') {
                    if (window.SpatialNavigation) SpatialNavigation.pause();
                    return;
                }
                if (key === 'Escape') {
                    var escapeInput = searchRoot.querySelector('input, textarea');
                    // While editing, fall through to handleEscape so Back dismisses IME first
                    // and keeps hints. After edit end, Blazor closes the dropdown.
                    if (escapeInput && !isEditing(escapeInput)) {
                        if (window.SpatialNavigation) SpatialNavigation.pause();
                        return;
                    }
                }
                if (isEnterKey(key, e.code, e.keyCode)) {
                    // Let Blazor select a highlighted hint whether still editing or after IME dismiss.
                    if (window.SpatialNavigation) SpatialNavigation.pause();
                    return;
                }
            }
        }

        if ((key === 'ArrowUp' || key === 'ArrowDown')
            && activeEl && activeEl.closest
            && activeEl.closest('.k7-sortable-list__handle')
            && !activeEl.disabled
            && (isEditing(activeEl) || activeEl.closest('.k7-sortable-list--keyboard-grab'))) {
            if (window.SpatialNavigation) {
                SpatialNavigation.pause();
                _sortableListPausedSn = true;
            }
            return;
        }

        if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].indexOf(key) !== -1
            || ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].indexOf(e.code || '') !== -1
            || [19, 20, 21, 22, 37, 38, 39, 40].indexOf(e.keyCode || 0) !== -1) {
            ensureSidebarFocusVisible();
            var el = document.activeElement;
            // Next-episode overlay: keep focus and navigation inside the overlay
            var nepOverlay = document.querySelector('.nep-overlay');
            if (nepOverlay && nepOverlay.isConnected) {
                var nepLayer = peekLayer();
                if (!nepLayer || nepLayer.el !== nepOverlay) {
                    pushLayer(nepOverlay, 'overlay', { focusSelector: '.k7-btn' });
                }
                if (!nepOverlay.contains(el)) {
                    var nepItems = getFocusables(nepOverlay);
                    if (nepItems.length > 0) {
                        nepItems[0].focus({ preventScroll: true });
                        e.preventDefault();
                        return;
                    }
                }
            }
            // Text inputs/textareas: let arrows through when focused (editing or non-activatable)
            if (el && isTextInput(el) && (isEditing(el) || !isActivatable(el))) {
                if (window.SpatialNavigation) SpatialNavigation.pause();
                return;
            }
            // When overlay is hidden, route arrows to the player (seekbar edit / volume / phone HUD).
            var videoOverlay = getVideoControlsOverlay(el);
            if (videoOverlay && isVideoControlsHidden(videoOverlay)) {
                if (handleHiddenVideoPlayerArrow(key, e.code || '', e)) return;
            }
            // Normalize TV remote keyCodes (Android/WebView often omit e.key).
            var arrowKey = key;
            if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].indexOf(arrowKey) === -1) {
                if (e.code === 'ArrowLeft' || e.keyCode === 37 || e.keyCode === 21) arrowKey = 'ArrowLeft';
                else if (e.code === 'ArrowRight' || e.keyCode === 39 || e.keyCode === 22) arrowKey = 'ArrowRight';
                else if (e.code === 'ArrowUp' || e.keyCode === 38 || e.keyCode === 19) arrowKey = 'ArrowUp';
                else if (e.code === 'ArrowDown' || e.keyCode === 40 || e.keyCode === 20) arrowKey = 'ArrowDown';
            }
            // Overlay just opened for scrub but focus may still be on the overlay root:
            // keep routing L/R into seekbar edit instead of SpatialNav.
            if (videoOverlay && !isVideoControlsHidden(videoOverlay)
                && (arrowKey === 'ArrowLeft' || arrowKey === 'ArrowRight')
                && (el === videoOverlay || (el && el.classList && el.classList.contains('video-controls-overlay')))) {
                e.preventDefault();
                e.stopImmediatePropagation();
                var cardButton = videoOverlay.querySelector('.credits-card .k7-btn');
                if (cardButton) cardButton.focus({ preventScroll: true });
                else if (window.K7 && window.K7.beginSeekBarScrub)
                    window.K7.beginSeekBarScrub(arrowKey === 'ArrowLeft' ? -1 : 1);
                return;
            }
            if (videoOverlay && handleFocusedSeekBarArrow(el, videoOverlay, arrowKey, e)) return;
            if (el && el.closest('[data-carousel]') && handleCarouselNav(el, arrowKey, !!e.repeat)) {
                e.preventDefault();
                e.stopPropagation();
                return;
            }
            // The page is still loading and has nothing to focus: Down would land in the top bar.
            if (arrowKey === 'ArrowDown' && (!el || el === document.body)
                && !peekLayer() && getFocusablesInPageContent().length === 0) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            if (arrowKey === 'ArrowUp' || arrowKey === 'ArrowDown')
                placeSlidingCarouselsAtTarget();
            if (el && el.closest('.k7-menu-dropdown--open') && handleMenuPanelNav(el, arrowKey)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            if (el && el.closest('.media-list-row') && handleListRowNav(el, arrowKey)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            if ((arrowKey === 'ArrowLeft' || arrowKey === 'ArrowRight')
                && el && el.closest('tr.k7-data-table-row') && handleTableRowNav(el, arrowKey)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            // Virtual browse grids: keep Up/Down inside the grid (placeholders / next row).
            // Right still reaches the jump-index via SpatialNavigation.
            if ((arrowKey === 'ArrowDown' || arrowKey === 'ArrowUp')
                && window.K7 && typeof window.K7.handleVirtualBrowseArrow === 'function'
                && window.K7.handleVirtualBrowseArrow(arrowKey, el, !!e.repeat)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            if ((arrowKey === 'ArrowDown' || arrowKey === 'ArrowUp') && isWaitingForListLine(el, arrowKey)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                el.scrollIntoView({ block: 'nearest' });
                return;
            }
            if ((arrowKey === 'ArrowDown' || arrowKey === 'ArrowUp') && window.K7 && window.K7.TvDetailScroll) {
                if (window.K7.TvDetailScroll.handleVerticalNav(arrowKey, el)) {
                    e.preventDefault();
                    e.stopPropagation();
                    return;
                }
            }
            // Help dialogs / overflow panels: scroll remaining content before leaving
            // the region (e.g. last expansion header -> dialog Close).
            if ((arrowKey === 'ArrowDown' || arrowKey === 'ArrowUp')
                && tryScrollOverflowOnArrow(el, arrowKey)) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            // When an activatable element is in editing mode, let the event through
            if (el && isActivatable(el) && isEditing(el)) {
                // Post-commit lock: Arrow key-repeat must not keep scrubbing / keep SN paused.
                if (el.classList.contains('seekbar-container')
                    && window.K7 && K7.SeekBar && K7.SeekBar._commitLock) {
                    stopEditing(el);
                    if (window.K7 && K7.SeekBar) K7.SeekBar.clearLocalScrub(el);
                    if (window.SpatialNavigation) SpatialNavigation.resume();
                    e.preventDefault();
                    e.stopImmediatePropagation();
                    return;
                }
                if (window.SpatialNavigation) SpatialNavigation.pause();
                // Seekbar: drive scrub via JS->.NET so TV key-repeat does not wait on Blazor @onkeydown.
                if (el.classList.contains('seekbar-container')
                    && (arrowKey === 'ArrowLeft' || arrowKey === 'ArrowRight')) {
                    e.preventDefault();
                    e.stopImmediatePropagation();
                    if (window.K7 && window.K7.scrubSeekBar)
                        window.K7.scrubSeekBar(arrowKey === 'ArrowLeft' ? -1 : 1);
                    return;
                }
                // Don't preventDefault on native range inputs - browser handles arrow keys
                if (!isRangeInput(el)) {
                    e.preventDefault();
                }
                return;
            }
        }

        var active = document.activeElement;
        if (window.SpatialNavigation) {
            if (active && (isEditing(active) || (isTextInput(active) && !isActivatable(active)))) {
                SpatialNavigation.pause();
            } else {
                SpatialNavigation.resume();
            }
        }

        if (isEnterKey(key, e.code, e.keyCode)) {
            if (handleMediaCardLongPressKeyDown(e)) return;
            var videoOverlay = getVideoControlsOverlay(activeEl);
            if (videoOverlay && isVideoControlsHidden(videoOverlay)) {
                handleHiddenVideoPlayerSelect(e);
                return;
            }
            if (window.K7 && window.K7._suppressEnterUntilKeyUp) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }
            if (window.K7 && window.K7._swallowNextEnterClick) {
                window.K7._swallowNextEnterClick = false;
            }
            handleEnter(e);
            return;
        }
        if (key === 'Escape' || key === 'GoBack' || key === 'BrowserBack') { handleEscape(e); return; }
        if (key === 'Backspace' || key === 'XF86Back') { handleBackKey(e); return; }
        if ((e.ctrlKey || e.metaKey) && (key === 'a' || key === 'A') && _selectionModeCallback) {
            var layerForSelectAll = peekLayer();
            if (layerForSelectAll && layerForSelectAll.type !== 'page')
                return;
            var activeForSelectAll = document.activeElement;
            if (!(activeForSelectAll && isTextInput(activeForSelectAll))) {
                e.preventDefault();
                e.stopImmediatePropagation();
                invokeCallback(_selectionModeCallback, 'OnSelectionSelectAll');
                return;
            }
        }
        if (key === ' ' && active && active.closest('.video-controls-overlay')) { e.preventDefault(); }
    }

    function isReachable(el, layer) {
        if (layer && layer.el && !layer.el.contains(el)) return false;
        // The controls of a line are reached sideways (handleListRowNav). Going up
        // from a tall card, its own menu would be the closest target, for ever.
        var line = document.activeElement && document.activeElement.closest('.media-list-row');
        if (line && line.contains(el)) return false;
        // select-profile can stay painted over a page that was not unmounted
        // after a TV activity recreate. Do not move onto that page.
        if (!layer) {
            var authRoot = getStandaloneAuthRoot();
            if (authRoot && !authRoot.contains(el)) return false;
        }
        if (isInsideInactiveFeedHub(el)) return false;
        if (isInClosedDetailsContent(el)) return false;
        if (!layer && isZoneCrossing(el)) return false;
        return window.getComputedStyle(el).visibility !== 'hidden';
    }

    // The menu of a narrow sidebar opens on hover and on focus, and both are still there once an
    // entry was picked: it stays shut until the pointer or the focus comes back.
    var RAIL_GROUP = '.nav-group--rail';
    document.addEventListener('click', function (e) {
        var link = e.target.closest && e.target.closest(RAIL_GROUP + ' .nav-group-flyout .nav-link');
        var trigger = !link && e.target.closest && e.target.closest(RAIL_GROUP + ' > .nav-group-toggle');
        if (link) link.closest(RAIL_GROUP).setAttribute('data-rail-picked', '');
        else if (trigger) trigger.parentElement.removeAttribute('data-rail-picked');
    }, true);
    document.addEventListener('mouseover', function (e) {
        var group = e.target.closest && e.target.closest(RAIL_GROUP + '[data-rail-picked]');
        if (group && !group.contains(e.relatedTarget)) group.removeAttribute('data-rail-picked');
    }, true);
    document.addEventListener('focusout', function (e) {
        var group = e.target.closest && e.target.closest(RAIL_GROUP + '[data-rail-picked]');
        if (group && e.relatedTarget && !group.contains(e.relatedTarget) && !group.matches(':hover'))
            group.removeAttribute('data-rail-picked');
    }, true);

    // Focus Guard - prevent focus from escaping the active layer

    var _guardingFocus = false;

    document.addEventListener('toggle', handleNavGroupToggle, true);

    // Track intentional AppNav focus so delayed focusFirst / MutationObserver
    // retries do not yank the user back to the page carousel.
    document.addEventListener('focusin', function (e) {
        if (!e.target) return;
        rememberPageContentFocus(e.target);
        if (!isAppNavFocusable(e.target)) return;
        var from = e.relatedTarget;
        // A menu that closes gives the focus back to its button: nobody chose the bar.
        if (from && from.closest && !from.closest('.app-nav') && !isInsideInactiveFeedHub(from)
            && !isOverlayFocus(from)) {
            _userChoseAppNav = true;
            markPageFocusSettled();
        }
    }, true);

    document.addEventListener('focus', function (e) {
        if (_guardingFocus) return;

        // Layer guard
        var layer = peekLayer();
        if (layer && layer.el) {
            if (!e.target || e.target === document.body) return;
            if (!layer.el.contains(e.target)) {
                var start = initialFocusOf(layer.el);
                if (start) {
                    _guardingFocus = true;
                    start.focus({ preventScroll: true });
                    _guardingFocus = false;
                }
                return;
            }
        }

        // Section enter-to-last-focused
        if (e.target && e.target !== document.body && e.target.closest) {
            var section = e.target.closest('[data-sn-section]');
            if (section) {
                var id = section.getAttribute('data-sn-section');
                var enterTo = section.getAttribute('data-sn-enter');
                if (id !== _currentSectionId && enterTo === 'last-focused' && _sectionLastFocused[id]) {
                    var last = _sectionLastFocused[id];
                    if (last.isConnected && last !== e.target && section.contains(last) && isElementVisible(last)) {
                        _guardingFocus = true;
                        _currentSectionId = id;
                        last.focus({ preventScroll: true });
                        _guardingFocus = false;
                        return;
                    }
                }
                _currentSectionId = id;
                _sectionLastFocused[id] = e.target;
            } else {
                _currentSectionId = null;
            }
        }
    }, true);

    // Back up to the actions of a media page: its picture and its title come back with them,
    // rather than the line of buttons alone at the edge of the screen.
    function showTopOfDetail(el) {
        var root = el.closest('[data-tv-scroll]');
        if (!root || root.scrollTop <= 0 || !el.closest('[data-tv-scroll-zone="main"]')) return false;
        var bottom = el.getBoundingClientRect().bottom - root.getBoundingClientRect().top + root.scrollTop;
        if (bottom > root.clientHeight) return false;
        // Already on its way: a second call starts the movement again and it shows as a jolt.
        if (!window.K7.TvDetailScroll.hasInstance(root)) root.scrollTo({ top: 0, behavior: 'smooth' });
        else if (window.K7.TvDetailScroll.pendingTop(root) !== 0) window.K7.TvDetailScroll.scrollToMain(root, false);
        return true;
    }

    // A control of a settings page shows with its whole line: its name and its hint.
    function settingRowOf(el) {
        var row = el.closest('.settings-form-page__body :is(.k7-setting-row, .k7-sortable-list__row)');
        return row && row.offsetHeight < window.innerHeight * 0.5 ? row : el;
    }

    // Focus Scroll Listener

    var _focusCameFrom = null;

    document.addEventListener('focus', function (e) {
        var el = e.target;
        if (!el || !el.closest) return;
        // Not relatedTarget: it is null when the page gave up focus before it set the next one.
        var from = _focusCameFrom;
        _focusCameFrom = el;
        var row = el.closest('[data-carousel]');
        var scrollRow = row && from && from.isConnected && !row.contains(from)
            ? scrollCarouselForArrival
            : scrollCarouselToElement;

        setTimeout(function () {
            if (!el.matches || !el.matches(FOCUSABLE)) return;
            // Focus moved on before this ran. A held key on a busy TV box queues one of
            // these per card (input runs before timers) and they all ran after release:
            // the carousel jumped back to each old card and walked forward again.
            if (document.activeElement !== el) return;
            // Mouse / touch focus must not auto-scroll the page (carousel drag, clicks).
            if (window.K7 && window.K7.isKeyboardNavMode && !window.K7.isKeyboardNavMode()) return;
            // Virtual browse grids own vertical scroll (browseView.js). Generic
            // scrollIntoView / near-top snap fights D-pad and yanks the list to 0.
            if (el.closest('.k7-virtual-grid, .k7-virtual-list, .k7-data-table-scroll, .browse-view-table'))
                return;
            // Menus, selects, and dialogs are overlay layers. Auto-scroll of the page
            // behind them moves the activator, then deferred positioning jumps the panel.
            if (el.closest('.k7-menu-dropdown, .k7-select-dropdown, .k7-search-select-dropdown, .k7-dialog-backdrop, .k7-dialog-paper'))
                return;
            // Hero pages: return to hero only via TvDetailScroll actions zone, never via
            // "near top" heuristics (that wrongly snaps when moving between below carousels).
            var tvScrollRootEarly = el.closest('[data-tv-scroll]');
            if (isNearPageTop(el) && !tvScrollRootEarly) {
                var nearTopScrollRoot = getFocusScrollRoot(el);
                // Home / Explore feeds: never yank to scrollTop 0 - that overshoots and
                // leaves the focused carousel truncated below the viewport. Incremental
                // scrollCardIntoTvView below keeps the row in view instead.
                if (nearTopScrollRoot
                    && !nearTopScrollRoot.classList.contains('page-scrollable')
                    && nearTopScrollRoot.scrollTop > 0) {
                    nearTopScrollRoot.scrollTo({ top: 0, behavior: 'smooth' });
                    return;
                }
            }
            if (!_carouselNavHandled) {
                scrollRow(el);
            }
            var tvScrollRoot = tvScrollRootEarly;
            var hasTvScroll = !!(tvScrollRoot && window.K7 && window.K7.TvDetailScroll && window.K7.TvDetailScroll.hasInstance(tvScrollRoot));
            if (tvScrollRoot && !el.closest('[data-tv-scroll-zone="below"]')) {
                if (!_carouselNavHandled) {
                    scrollRow(el);
                }
                // Only clamp the hero view for the actions row; other hero focusables
                // (synopsis, etc.) must not yank scroll while browsing below content.
                if (hasTvScroll && el.closest('[data-tv-scroll-zone="actions"]')) {
                    window.K7.TvDetailScroll.clampMainView(el);
                    return;
                }
                if (hasTvScroll) {
                    showTopOfDetail(el);
                    return;
                }
            }
            if (el.closest('[data-carousel-item]')) {
                // Carousel items are horizontally positioned by embla (handled above);
                // only the vertical page position may still need adjusting so the card's
                // footer metadata below the poster is not clipped.
                var cardScrollRoot = hasTvScroll ? tvScrollRoot : getFocusScrollRoot(el);
                if (cardScrollRoot) {
                    scrollCardIntoTvView(cardScrollRoot, el);
                }
                return;
            }
            if (hasTvScroll && el.closest('.media-list-row')) {
                window.K7.TvDetailScroll.showListRow(tvScrollRoot, el);
                return;
            }
            var focusScrollRoot = getFocusScrollRoot(el);
            if (focusScrollRoot && focusScrollRoot.classList.contains('page-scrollable')) {
                scrollCardIntoTvView(focusScrollRoot, el);
                return;
            }
            if (showTopOfDetail(el)) return;
            settingRowOf(el).scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'nearest' });
        }, 10);
    }, true);

    // Focus First

    function queryFocusSelector(selector) {
        if (!selector) return null;
        var layer = peekLayer();
        if (layer && layer.el) {
            var inLayer = layer.el.querySelectorAll(selector);
            for (var l = 0; l < inLayer.length; l++) {
                if (!isInsideInactiveFeedHub(inLayer[l]))
                    return inLayer[l];
            }
        }
        var authRoot = getStandaloneAuthRoot();
        if (authRoot) {
            var authMatches = authRoot.querySelectorAll(selector);
            for (var a = 0; a < authMatches.length; a++) {
                if (!isInsideInactiveFeedHub(authMatches[a]))
                    return authMatches[a];
            }
            return null;
        }
        var roots = [
            document.querySelector('.app-main .page-viewport'),
            document.querySelector('.empty-layout'),
            document.querySelector('.app-main')
        ];
        for (var i = 0; i < roots.length; i++) {
            if (!roots[i]) continue;
            var matches = roots[i].querySelectorAll(selector);
            for (var j = 0; j < matches.length; j++) {
                if (!isInsideInactiveFeedHub(matches[j]))
                    return matches[j];
            }
        }
        var fallback = document.querySelectorAll(selector);
        for (var k = 0; k < fallback.length; k++) {
            if (!isInsideInactiveFeedHub(fallback[k]))
                return fallback[k];
        }
        return null;
    }

    function isStandaloneAuthPage() {
        return /^\/(welcome|sign-in|sign-up|linkdevice|select-profile|select-user)(\/|$)/.test(window.location.pathname);
    }

    function getStandaloneAuthRoot() {
        if (!isStandaloneAuthPage()) return null;
        return document.querySelector('.empty-layout')
            || document.querySelector('.select-profile-page');
    }

    function applyDomFocus(el) {
        if (!el) return;
        // SpatialNavigation would blur it and focus it again, 150 ms each on a TV box.
        if (el === document.activeElement) return;
        if (window.SpatialNavigation && SpatialNavigation.focus) {
            try {
                if (SpatialNavigation.focus(el, true)) return;
            } catch (ex) { }
        }
        var prev = document.activeElement;
        if (prev && prev !== el && prev !== document.body && typeof prev.blur === 'function') {
            try { prev.blur(); } catch (ex) { }
        }
        try {
            el.focus({ preventScroll: true, focusVisible: true });
        } catch (ex) {
            el.focus({ preventScroll: true });
        }
    }

    function focusTargetElement(el) {
        if (!el || !el.isConnected) return false;
        if (isInsideInactiveFeedHub(el)) return false;
        if (el.closest('[data-carousel-item]')) {
            scrollCarouselToElement(el);
        }
        if (el.matches(FOCUSABLE) && isElementVisible(el)) {
            applyDomFocus(el);
            return true;
        }
        var focusable = Array.from(el.querySelectorAll(FOCUSABLE)).find(function (candidate) {
            return !isInsideInactiveFeedHub(candidate) && isElementVisible(candidate);
        });
        if (focusable) {
            applyDomFocus(focusable);
            return true;
        }
        if (el.matches('input, textarea, select, button, a[href], [tabindex]:not([tabindex="-1"])')
            && isElementVisible(el)) {
            applyDomFocus(el);
            return true;
        }
        return false;
    }

    function getPageFocusRoot() {
        var authRoot = getStandaloneAuthRoot();
        if (authRoot) return authRoot;
        return document.querySelector('[data-page-focus]')
            || document.querySelector('.app-main .page-viewport')
            || document.querySelector('.empty-layout')
            || document.querySelector('.app-main');
    }

    function getFocusablesInPageContent() {
        var root = getPageFocusRoot();
        return root ? getFocusables(root) : [];
    }

    // Blazor bool true attributes render as "True"; treat those as marker-self, not CSS selectors.
    function isInitialFocusSelector(value) {
        if (value == null) return false;
        var v = String(value).trim();
        if (!v) return false;
        if (/^(true|false)$/i.test(v)) return false;
        return true;
    }

    function getPageFocusTarget() {
        var authRoot = getStandaloneAuthRoot();
        var markers = (authRoot || document).querySelectorAll('[data-initial-focus]');
        for (var i = 0; i < markers.length; i++) {
            var marker = markers[i];
            if (isInsideInactiveFeedHub(marker)) continue;
            var selector = marker.getAttribute('data-initial-focus');
            if (isInitialFocusSelector(selector)) {
                var scoped = null;
                var scopedMatches = marker.querySelectorAll(selector);
                for (var s = 0; s < scopedMatches.length; s++) {
                    if (!isInsideInactiveFeedHub(scopedMatches[s])) {
                        scoped = scopedMatches[s];
                        break;
                    }
                }
                var target = scoped || queryFocusSelector(selector);
                if (target && !isInsideInactiveFeedHub(target)) return target;
                continue;
            }
            return marker;
        }
        return null;
    }

    function markPageFocusSettled() {
        _pageFocusSettled = true;
    }

    function resetPageFocusSettled() {
        _pageFocusSettled = false;
        _userChoseAppNav = false;
        _lastPageContentFocus = null;
        _lastPageContentFocusId = null;
        _focusFirstGen++;
    }

    function isOverlayFocus(el) {
        return !!(el && el.closest && el.closest(
            '.k7-menu-dropdown--open, .k7-select-dropdown, .k7-search-select-dropdown, .k7-dialog-backdrop, .k7-dialog-paper, [data-sn-layer]'
        ));
    }

    function rememberPageContentFocus(el) {
        if (!el || !el.closest) return;
        if (isAppNavFocusable(el)) return;
        if (isOverlayFocus(el)) return;
        if (!el.matches || !el.matches(FOCUSABLE)) return;
        if (isInsideInactiveFeedHub(el)) return;
        _lastPageContentFocus = el;
        var item = el.closest('[data-carousel-item]');
        _lastPageContentFocusId = (item && item.id) || el.id || null;
        // A real carousel card (has an id) means the user or a restore already
        // owns focus. Cancel delayed focusFirst retries that would yank to card 1.
        if (_lastPageContentFocusId) {
            _focusFirstGen++;
            markPageFocusSettled();
        }
    }

    function restoreLastPageContentFocus() {
        if (_lastPageContentFocus
            && _lastPageContentFocus.isConnected
            && isElementVisible(_lastPageContentFocus)
            && !isInsideInactiveFeedHub(_lastPageContentFocus)) {
            return focusTargetElement(_lastPageContentFocus);
        }

        if (_lastPageContentFocusId) {
            var host = document.getElementById(_lastPageContentFocusId);
            if (host && !isInsideInactiveFeedHub(host))
                return focusTargetElement(host);
        }

        return false;
    }

    function shouldAbortFocusFirst(target) {
        var active = document.activeElement;
        if (!active || active === document.body || active === document.documentElement)
            return false;
        if (isInsideInactiveFeedHub(active))
            return false;
        if (isAppNavFocusable(active))
            return _pageFocusSettled || _userChoseAppNav;
        if (isOverlayFocus(active))
            return true;
        if (!active.matches || !active.matches(FOCUSABLE))
            return false;
        if (target && (active === target || target.contains(active) || active.contains(target)))
            return false;
        return true;
    }

    function isAppNavFocusable(el) {
        return !!(el && el.closest && el.closest('.app-nav') && el.matches && el.matches(FOCUSABLE));
    }

    function focusFirst(selector) {
        var delays = selector
            ? (isStandaloneAuthPage() ? [100, 300, 600, 1200, 2000] : [100, 300, 600])
            : [100];
        var resolved = false;
        var gen = ++_focusFirstGen;

        function attempt(index) {
            if (resolved || gen !== _focusFirstGen) return;

            // Back on a page: the card it was left from comes first.
            if (window.K7 && K7.PagePosition && K7.PagePosition.holdsFocus()) {
                setTimeout(function () { attempt(index); }, 60);
                return;
            }

            var el = selector ? queryFocusSelector(selector) : null;

            // User already moved to another MediaCard / control. Do not yank back
            // to data-initial-focus (usually the first carousel card).
            if (shouldAbortFocusFirst(el)) {
                resolved = true;
                markPageFocusSettled();
                return;
            }

            var pageLayer = peekLayer();
            if ((!pageLayer || pageLayer.type === 'page') && restoreLastPageContentFocus()) {
                resolved = true;
                markPageFocusSettled();
                return;
            }

            if (el && focusTargetElement(el)) {
                resolved = true;
                markPageFocusSettled();
                return;
            }

            // A specific selector (dialog keypad, overlay control) must not fall back to
            // the page's [data-initial-focus] - on select-profile that is the profile card.
            var layer = peekLayer();
            if (selector && layer && layer.type !== 'page') {
                if (index < delays.length - 1) {
                    setTimeout(function () { attempt(index + 1); }, delays[index + 1] - delays[index]);
                }
                return;
            }

            var pageTarget = getPageFocusTarget();
            if (pageTarget && focusTargetElement(pageTarget)) {
                resolved = true;
                markPageFocusSettled();
                return;
            }

            if (index < delays.length - 1) {
                setTimeout(function () { attempt(index + 1); }, delays[index + 1] - delays[index]);
            } else if (!resolved) {
                focusFirstInPage();
            }
        }

        setTimeout(function () { attempt(0); }, delays[0]);
    }

    function focusFirstFocusableInPage() {
        var layer = peekLayer();
        if (layer) {
            var start = initialFocusOf(layer.el);
            if (start) {
                start.focus({ preventScroll: true });
                markPageFocusSettled();
                return;
            }
        }

        var items = getFocusablesInPageContent();
        if (items.length > 0) {
            items[0].focus({ preventScroll: true });
            markPageFocusSettled();
            return;
        }

        var all = getFocusables(document.body).filter(function (el) {
            return !el.closest('.app-nav');
        });
        if (all.length > 0) {
            all[0].focus({ preventScroll: true });
            markPageFocusSettled();
        }
    }

    function focusFirstInPage() {
        var pageTarget = getPageFocusTarget();
        if (pageTarget && focusTargetElement(pageTarget)) {
            markPageFocusSettled();
            return;
        }
        focusFirstFocusableInPage();
    }

    function shouldRefocusPage(el) {
        if (!el || el === document.body || el === document.documentElement) return true;
        // Focus left on a hidden Movie/detail route while FeedHub Home is showing.
        if (el.closest && el.closest('.page-route--hub-delegated')) return true;
        // Focus stuck on a parked (inert / inactive) hub page.
        if (isInsideInactiveFeedHub(el)) return true;
        if (/^H[1-6]$/.test(el.tagName)) return true;
        if (el.hasAttribute('tabindex') && el.getAttribute('tabindex') === '-1' && !el.matches(FOCUSABLE)) return true;
        // Pull focus off the navbar only until the page's initial focus has landed.
        // After that (or once the user intentionally moved to AppNav), do not yank back.
        if (el.closest && el.closest('.app-nav') && getPageFocusTarget()) {
            if (_pageFocusSettled || _userChoseAppNav) return false;
            return true;
        }
        if (isStandaloneAuthPage()) {
            var authTarget = getPageFocusTarget();
            if (authTarget && el !== authTarget && !authTarget.contains(el)) return true;
        }
        return false;
    }

    function ensurePageFocus() {
        if (_layers.length > 0) return;
        if (document.querySelector('[data-sn-editing]')) return;
        if (window.K7 && K7.PagePosition && K7.PagePosition.holdsFocus()) return;
        // The row a held key reached is mounting behind its stand-in (browseView.js) and takes focus.
        if (document.querySelector('.k7-grid-glide')) return;
        if (!shouldRefocusPage(document.activeElement)) return;

        if (isStandaloneAuthPage()) {
            _lastPageContentFocus = null;
            _lastPageContentFocusId = null;
        } else if (restoreLastPageContentFocus()) {
            markPageFocusSettled();
            return;
        }

        var pageTarget = getPageFocusTarget();
        if (pageTarget) {
            if (isStandaloneAuthPage()) {
                focusFirst('[data-initial-focus]');
            } else if (focusTargetElement(pageTarget)) {
                markPageFocusSettled();
            }
            return;
        }

        if (document.documentElement.classList.contains('platform-tv')) {
            focusFirstFocusableInPage();
        }
    }

    function focusElement(el) {
        applyDomFocus(el);
    }

    // Enter edit mode on an activatable control (removes readonly, pauses SN).
    // Used for programmatic autofocus where FocusAsync alone leaves the field locked.
    function startEditingElement(el) {
        if (!el) return;
        if (isActivatable(el)) {
            // A page that focuses its field does not open the keyboard of a TV: OK does, on the
            // field or on the button that led to it. The field asks again each time it gets the
            // focus: giving it once more would never end.
            if (isTextInput(el) && isTvLongPressMode() && !isEditing(el) && !takeSearchIntent()) {
                if (document.activeElement !== el) applyDomFocus(el);
                return;
            }
            if (isEditing(el)) {
                if (isTextInput(el)) el.focus({ preventScroll: true });
                return;
            }
            startEditing(el);
            if (window.SpatialNavigation) SpatialNavigation.pause();
            el.dispatchEvent(new CustomEvent('sn:editstart', { bubbles: false }));
            return;
        }
        applyDomFocus(el);
    }

    function onPageNavigated() {
        _selectionModeCallback = null;
        resetPageFocusSettled();
        setTimeout(ensurePageFocus, 150);
    }

    // A page opened from the account menu: the menu gives the focus back to the avatar when it
    // closes, and the page would open with nothing in focus. A key pressed meanwhile wins.
    function followAccountMenu(e) {
        if (!e.target || !e.target.closest || !e.target.closest('.app-nav-popover')) return;
        if (!document.documentElement.classList.contains('platform-tv')
            && document.documentElement.dataset.inputModality !== 'keyboard') return;

        var from = window.location.pathname;
        var done = false;
        function onKey() { done = true; }
        var delays = [300, 700, 1300, 2200];
        // The key that made this click is still down.
        setTimeout(function () { window.addEventListener('keydown', onKey, true); }, 0);
        delays.forEach(function (delay, index) {
            setTimeout(function () {
                var active = document.activeElement;
                var inBar = !active || active === document.body || isAppNavFocusable(active);
                if (!done && inBar && window.location.pathname !== from && !peekLayer()
                    && getFocusablesInPageContent().length > 0) {
                    resetPageFocusSettled();
                    // Settings: the entry of the page on screen, not the search above it.
                    var entry = document.querySelector('.page-sidebar a.active.focusable');
                    if (!entry || !focusTargetElement(entry)) focusFirstInPage();
                    done = true;
                }
                if (index === delays.length - 1) window.removeEventListener('keydown', onKey, true);
            }, delay);
        });
    }

    // Home Escape

    function registerHomeEscape(dotNetRef, homePattern) {
        _homeEscapeCallback = dotNetRef;
        if (homePattern) _homePattern = new RegExp(homePattern);
    }

    function registerSelectionMode(dotNetRef) {
        _selectionModeCallback = dotNetRef;
    }

    function unregisterSelectionMode() {
        _selectionModeCallback = null;
    }

    function isVideoPlayerActive() {
        var container = document.querySelector('.video-container');
        return !!(container && isElementVisible(container));
    }

    function registerVideoPlayerBack(dotNetRef) {
        _videoPlayerBackCallback = dotNetRef;
    }

    function unregisterVideoPlayerBack() {
        _videoPlayerBackCallback = null;
    }

    function registerVideoPlayerRemote(dotNetRef) {
        _videoPlayerRemoteRef = dotNetRef;
    }

    function unregisterVideoPlayerRemote() {
        _videoPlayerRemoteRef = null;
    }

    function handleVideoPlayerBack() {
        if (!_videoPlayerBackCallback) return false;
        invokeCallback(_videoPlayerBackCallback, 'OnLayerClosed');
        return true;
    }

    // Close playback settings one level: detail -> root menu, root menu -> closed.
    // Returns true when a level was closed (caller must not hide the video overlay).
    function tryClosePlaybackSettingsLevel() {
        var menu = document.querySelector('.playback-settings-menu--open');
        if (!menu) return false;

        if (menu.classList.contains('playback-settings-menu--detail')) {
            var backBtn = menu.querySelector('.playback-settings-panel--detail .playback-settings-back');
            if (backBtn) {
                var backStyle = window.getComputedStyle(backBtn);
                if (backStyle.display !== 'none' && backStyle.visibility !== 'hidden') {
                    backBtn.click();
                    return true;
                }
            }
            var activeNav = menu.querySelector('.playback-settings-nav-item--active');
            if (activeNav) {
                activeNav.click();
                return true;
            }
            return true;
        }

        var closeBtn = menu.querySelector('.playback-settings-close');
        if (closeBtn) closeBtn.click();
        return true;
    }

    function cancelEditingIn(rootSelector) {
        var root = rootSelector ? document.querySelector(rootSelector) : document;
        if (!root) return;
        var editing = root.querySelector('[data-sn-editing]');
        if (!editing) return;
        stopEditing(editing);
        restoreRangeValue(editing);
        editing.dispatchEvent(new CustomEvent('sn:editcancel', { bubbles: false }));
        if (isTextInput(editing) && isOpenSearchSelectRoot(editing)) {
            editing.focus({ preventScroll: true });
        }
        resumeSpatialNavUnlessSearchSelectOpen(editing);
    }

    // Utility

    function isFocusInside(el) {
        return !!(el && el.contains(document.activeElement));
    }

    function isElementEditing(el) {
        return !!(el && el.hasAttribute('data-sn-editing'));
    }

    function hasEditingIn(rootSelector) {
        var root = rootSelector ? document.querySelector(rootSelector) : document;
        if (!root) return false;
        if (root.querySelector('[data-sn-editing]')) return true;
        // Active JS scrub only - Blazor leftover `.scrubbing` must not count as editing.
        if (window.K7 && K7.SeekBar && K7.SeekBar._scrub && K7.SeekBar._scrub.el
            && root.contains(K7.SeekBar._scrub.el))
            return true;
        return false;
    }

    // Init

    function init() {
        if (_initialized) return;
        _initialized = true;

        if (window.SpatialNavigation) {
            SpatialNavigation.init();

            // Global filter: when a layer is open, restrict navigation to it.
            SpatialNavigation.set({
                // Runs once per candidate on every key press: when a layer is open it rejects most
                // of the page first, and the computed style (an allocation and possibly a style
                // flush per element) only runs for candidates that passed everything else.
                navigableFilter: function (el) {
                    var layer = peekLayer();
                    if (!layer && isMenuBeforePage(el)) return false;
                    return isReachable(el, layer);
                }
            });

            // Default section covering the full page.
            SpatialNavigation.add('default', {
                selector: FOCUSABLE,
                restrict: 'self-first',
                enterTo: 'last-focused'
            });

            SpatialNavigation.makeFocusable();

            // Auto-detection: watch for data-sn-layer and data-sn-section attributes.
            // More reliable than C# JS interop which can fail in MAUI.
            var _trackedLayerIds = {};
            var _layerUidCounter = 0;
            var _trackedSections = new Set();

            function syncSections() {
                var sectionEls = document.querySelectorAll('[data-sn-section]');
                var currentSet = new Set();

                sectionEls.forEach(function (el) {
                    var id = el.getAttribute('data-sn-section');
                    if (!id) return;
                    currentSet.add(id);
                    if (!_trackedSections.has(id)) {
                        var enterTo = el.getAttribute('data-sn-enter') || 'last-focused';
                        var restrict = el.getAttribute('data-sn-restrict') || 'self-first';
                        addSection(id, { enterTo: enterTo, restrict: restrict });
                    }
                });

                _trackedSections.forEach(function (id) {
                    if (!currentSet.has(id)) {
                        removeSection(id);
                    }
                });

                _trackedSections = currentSet;
            }

            function syncLayers() {
                var layerEls = document.querySelectorAll('[data-sn-layer]');
                var currentIds = {};

                layerEls.forEach(function (el) {
                    // Prefer an existing stack entry for the same DOM node. Blazor re-renders
                    // strip JS-assigned data-sn-layer-uid; treating that as a new layer would
                    // autoFocus the first item and yank remote/menu focus.
                    var existingLayer = null;
                    for (var i = 0; i < _layers.length; i++) {
                        if (_layers[i].el === el || layerElementsMatch(_layers[i].el, el)) {
                            existingLayer = _layers[i];
                            break;
                        }
                    }

                    var uid = el.getAttribute('data-sn-layer-uid');
                    if (!uid && existingLayer && existingLayer.el && existingLayer.el.getAttribute) {
                        uid = existingLayer.el.getAttribute('data-sn-layer-uid');
                    }
                    if (!uid) {
                        uid = 'snl-' + (++_layerUidCounter);
                    }
                    el.setAttribute('data-sn-layer-uid', uid);
                    currentIds[uid] = el;

                    if (existingLayer) {
                        existingLayer.el = el;
                        _trackedLayerIds[uid] = el;
                        return;
                    }

                    if (!_trackedLayerIds[uid]) {
                        var type = el.getAttribute('data-sn-layer') || 'popover';
                        pushLayer(el, type, {});
                    } else {
                        for (var j = 0; j < _layers.length; j++) {
                            if (_layers[j].el === _trackedLayerIds[uid]
                                || (_layers[j].el.getAttribute
                                    && _layers[j].el.getAttribute('data-sn-layer-uid') === uid)) {
                                _layers[j].el = el;
                                break;
                            }
                        }
                    }
                });

                // Drop layers whose element is gone - not merely reassigned a new uid.
                for (var uid in _trackedLayerIds) {
                    if (currentIds[uid])
                        continue;

                    var oldEl = _trackedLayerIds[uid];
                    var stillPresent = false;
                    for (var newUid in currentIds) {
                        if (currentIds[newUid] === oldEl || layerElementsMatch(currentIds[newUid], oldEl)) {
                            stillPresent = true;
                            break;
                        }
                    }
                    if (!stillPresent)
                        popLayer(oldEl);
                }

                _trackedLayerIds = currentIds;
            }

            // Auto-refresh after meaningful DOM mutations (covers Blazor re-renders).
            // Ignore image loading churn (spinner nodes under .k7-img-wrap) so TV remote
            // input is not starved while a grid of MediaCards finishes loading.
            syncSections();
            var observer = new MutationObserver(function (mutations) {
                if (!hasMeaningfulDomMutation(mutations))
                    return;
                scheduleRefresh();
                syncSections();
                syncLayers();
            });
            observer.observe(document.body, {
                childList: true,
                subtree: true,
                attributes: true,
                attributeFilter: ['disabled', 'tabindex', 'hidden', 'open', 'data-initial-focus', 'data-sn-layer', 'data-sn-section']
            });
        }

        function isImageLoadingNode(node) {
            if (!node || node.nodeType !== 1) return false;
            var el = node;
            if (el.classList && el.classList.contains('k7-img-loading')) return true;
            if (el.closest && el.closest('.k7-img-loading')) return true;
            return false;
        }

        function isImageLoadingMutation(mutation) {
            if (mutation.type !== 'childList') return false;
            var i;
            for (i = 0; i < mutation.addedNodes.length; i++) {
                if (!isImageLoadingNode(mutation.addedNodes[i])) return false;
            }
            for (i = 0; i < mutation.removedNodes.length; i++) {
                if (!isImageLoadingNode(mutation.removedNodes[i])) return false;
            }
            return mutation.addedNodes.length > 0 || mutation.removedNodes.length > 0;
        }

        function hasMeaningfulDomMutation(mutations) {
            for (var i = 0; i < mutations.length; i++) {
                if (!isImageLoadingMutation(mutations[i]))
                    return true;
            }
            return false;
        }

        // Android WebView sends a held key as keydown after keydown with repeat false (the
        // KeyEvent repeat count is dropped), and one keyup at the end. A keydown of a key
        // that has not come up again is a repeat: mark it so before any other listener reads
        // e.repeat (window capture runs first). Held-key paths (grid glide, carousel steps)
        // never started on a real remote without this.
        var heldKeys = new Set();
        window.addEventListener('keydown', function (e) {
            if (!e.key) return;
            if (!e.repeat && heldKeys.has(e.key)) {
                try {
                    Object.defineProperty(e, 'repeat', { value: true });
                } catch (exRepeat) { }
            }
            heldKeys.add(e.key);
        }, true);
        window.addEventListener('keyup', function (e) {
            heldKeys.delete(e.key);
        }, true);
        window.addEventListener('blur', function () {
            heldKeys.clear();
        });

        document.addEventListener('keydown', handleKeyDown, true);
        document.addEventListener('keyup', handleKeyUp, true);
        document.addEventListener('click', function (e) {
            if (!window.K7 || !window.K7._swallowNextEnterClick) return;
            window.K7._swallowNextEnterClick = false;
            e.preventDefault();
            e.stopImmediatePropagation();
        }, true);
        document.addEventListener('click', function (e) {
            if (!isTvLongPressMode()) return;
            var target = e.target;
            if (!target || !target.closest) return;
            var link = target.closest('a.media-card-link[href]');
            if (!link || !link.closest('[data-longpress]')) return;
            if (window.K7 && window.K7._allowMediaCardLinkClick === link) {
                window.K7._allowMediaCardLinkClick = null;
                return;
            }
            e.preventDefault();
            e.stopImmediatePropagation();
        }, true);
        document.addEventListener('enhancedload', onPageNavigated);
        document.addEventListener('click', followAccountMenu, true);
        setTimeout(ensurePageFocus, 200);

        document.addEventListener('click', noteSearchIntent, true);
        window.addEventListener('popstate', function () { _searchIntentAt = 0; });

        // Mouse click on activatable text inputs immediately enters edit mode
        document.addEventListener('mousedown', function (e) {
            var el = e.target;
            if (el && isTextInput(el) && isActivatable(el) && !isEditing(el)) {
                toggleActivatableEdit(el);
            }
        }, true);

        // A left press asks for the menu of a button, not for one at the pointer.
        document.addEventListener('pointerdown', function (e) {
            if (e.button === 0) window.K7._pointerMenuRequest = null;
        }, true);

        document.addEventListener('contextmenu', function (e) {
            var target = e.target;
            if (!target || !target.closest) return;
            window.K7._rememberMenuPoint(e);

            // An open menu covers the page with its backdrop, which would swallow the right
            // click. Hand it to the element underneath, so a second right click opens that
            // element's menu; when nothing underneath has one, it just closes the open menu.
            if (target.classList && target.classList.contains('k7-backdrop')
                && document.querySelector('.k7-menu-dropdown--open')) {
                e.preventDefault();
                e.stopPropagation();
                var previousPointerEvents = target.style.pointerEvents;
                target.style.pointerEvents = 'none';
                var below = document.elementFromPoint(e.clientX, e.clientY);
                target.style.pointerEvents = previousPointerEvents;

                var handled = !!below && !below.dispatchEvent(new MouseEvent('contextmenu', {
                    bubbles: true,
                    cancelable: true,
                    view: window,
                    button: 2,
                    clientX: e.clientX,
                    clientY: e.clientY
                }));
                // The shared card menu swaps its content by itself; any other menu is closed.
                var sharedMenuOpen = !!document.querySelector('.media-card-context-menu-host__menu.k7-menu--open');
                if (!handled || !sharedMenuOpen) target.click();
                else window.K7._moveOpenCardMenu();
                return;
            }

            if (target.closest('[data-longpress]')) {
                e.preventDefault();
                return;
            }

            // Anywhere on a line of a list: the menu of its three dots.
            var line = target.closest('.media-list-row, .library-browse-list-row, .k7-data-table-row');
            var dots = line && line.querySelector(
                '.track-context-menu__trigger, .library-browse-row-actions__menu-trigger, .media-card-menu-trigger, .k7-menu-activator-inner');
            if (dots) {
                e.preventDefault();
                dots.click();
            }
        }, true);

        window.K7 = window.K7 || {};
        window.K7.onTvRemoteSelect = handleTvRemoteSelect;
        window.K7.isBridgeAlive = function () {
            return !!(document.body && document.getElementById('app') && window.SpatialNavigation);
        };
        window.K7.recoverAfterHostResume = function () {
            try {
                if (window.K7.dismissPreload) K7.dismissPreload();
                if (window.K7.setNativePlayerActive) K7.setNativePlayerActive(false, false);
                if (window.SpatialNavigation && SpatialNavigation.resume) SpatialNavigation.resume();
                if (window.K7.reInitAndRestoreCarousels) K7.reInitAndRestoreCarousels();
                if (window.SpatialNav && SpatialNav.refresh) SpatialNav.refresh();
                var authRoot = getStandaloneAuthRoot();
                if (authRoot) {
                    _lastPageContentFocus = null;
                    _lastPageContentFocusId = null;
                    var outside = document.activeElement;
                    if (outside && outside.blur && !authRoot.contains(outside)) {
                        try { outside.blur(); } catch (exBlur) { }
                    }
                }
                ensurePageFocus();
                var scope = authRoot || document;
                var initial = scope.querySelector('[data-initial-focus]');
                if (initial && window.SpatialNav && SpatialNav.focusElement) {
                    SpatialNav.focusElement(initial);
                } else if (window.SpatialNavigation && SpatialNavigation.focus) {
                    var first = scope.querySelector('.focusable');
                    if (first) SpatialNavigation.focus(first);
                }
            } catch (e) { /* host resume best-effort */ }
            return true;
        };
        window.K7.cancelVideoSeekOrEdit = cancelVideoSeekBarScrubIfAny;
        // Native Activity Back while video is up - never wait on Blazor JSRuntime.
        window.K7.handleVideoTvBack = function () {
            if (window.K7.tvDpadHoldStop) K7.tvDpadHoldStop();
            var cancel = cancelVideoSeekBarScrubIfAny();
            if (cancel === 'soft') {
                return 'soft';
            }
            if (cancel === 'hard') {
                return 'hard';
            }

            // Close playback settings menu / submenu one level at a time (do not hide overlay).
            if (tryClosePlaybackSettingsLevel()) {
                return 'menu';
            }

            var overlay = document.querySelector('.video-controls-overlay');
            if (overlay && !overlay.classList.contains('controls-hidden')) {
                if (window.K7.hideVideoControlsOverlay) K7.hideVideoControlsOverlay();
                invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteOverlayHidden');
                return 'hide';
            }

            // Close player via native JavascriptInterface (K7.tvNativeClosePlayer may be missing
            // if SpatialNav init raced the bridge inject).
            var closed = false;
            try {
                if (window.K7TvVideo && typeof K7TvVideo.closePlayer === 'function') {
                    K7TvVideo.closePlayer();
                    closed = true;
                } else if (window.K7 && typeof K7.tvNativeClosePlayer === 'function') {
                    K7.tvNativeClosePlayer();
                    closed = true;
                }
            } catch (exNative) { }
            if (closed) {
                return 'close';
            }
            if (_videoPlayerBackCallback) {
                try {
                    if (_videoPlayerBackCallback.invokeMethod)
                        _videoPlayerBackCallback.invokeMethod('OnLayerClosed');
                    else if (_videoPlayerBackCallback.invokeMethodAsync)
                        _videoPlayerBackCallback.invokeMethodAsync('OnLayerClosed');
                } catch (exClose) { }
            }
            return 'close';
        };
        // Native Activity forwards DPAD here when ExoPlayer stole WebView focus after seek.
        window.K7.dispatchTvArrowKey = function (arrowKey, action, keyCode, repeat) {
            var fake = {
                key: arrowKey || '',
                code: arrowKey || '',
                keyCode: keyCode || 0,
                which: keyCode || 0,
                repeat: !!repeat,
                target: document.activeElement,
                preventDefault: function () { },
                stopImmediatePropagation: function () { },
                stopPropagation: function () { }
            };
            if (action === 'keyup') {
                handleKeyUp(fake);
            } else {
                handleKeyDown(fake);
            }
        };

        // Used when Android focus is not on the WebView (TV wake). Native keydown
        // never reaches SpatialNavigation, so move from here.
        window.K7.dispatchTvShellDpad = function (arrowKey, keyCode, repeat) {
            try {
                if (window.SpatialNavigation && SpatialNavigation.resume)
                    SpatialNavigation.resume();

                var hadTarget = !!resolveSelectActivationTarget(document.activeElement);
                if (!hadTarget && !isVideoPlayerActive())
                    ensurePageFocus();
                if (!hadTarget)
                    return true;

                var active = document.activeElement;
                if ((arrowKey === 'ArrowLeft' || arrowKey === 'ArrowRight')
                    && active && active.closest && active.closest('[data-carousel]')) {
                    if (handleCarouselNav(active, arrowKey, !!repeat))
                        return true;
                }

                if (active && active.closest && active.closest('.media-list-row') && handleListRowNav(active, arrowKey))
                    return true;

                var dir = arrowKey === 'ArrowLeft' ? 'left'
                    : arrowKey === 'ArrowRight' ? 'right'
                    : arrowKey === 'ArrowUp' ? 'up'
                    : arrowKey === 'ArrowDown' ? 'down'
                    : '';
                if (dir && window.SpatialNavigation && SpatialNavigation.move(dir))
                    return true;

                window.K7.dispatchTvArrowKey(arrowKey, 'keydown', keyCode || 0, !!repeat);
                return true;
            } catch (ex) {
                return false;
            }
        };

        // Short press L/R (chrome hidden): configured skip prefs. Long press: overlay scrub.
        // While seekbar editing: hold-scrub. While chrome visible: SpatialNav.move + fallback.
        window.K7.navigateVideoOverlay = function (arrowKey) {
            var overlay = document.querySelector('.video-controls-overlay');
            if (!overlay || overlay.classList.contains('controls-hidden')) return false;

            var snDir = arrowKey === 'ArrowLeft' ? 'left'
                : arrowKey === 'ArrowRight' ? 'right'
                : arrowKey === 'ArrowUp' ? 'up'
                : arrowKey === 'ArrowDown' ? 'down'
                : '';
            if (!snDir) return false;

            var before = document.activeElement;
            if (window.SpatialNavigation) {
                try { SpatialNavigation.resume(); } catch (exResume) { }
                try { SpatialNavigation.makeFocusable(); } catch (exMf) { }
                try {
                    SpatialNavigation.move(snDir);
                } catch (exMove) { }
            }

            var after = document.activeElement;
            if (after && after !== before && overlay.contains(after)) {
                return true;
            }

            // SpatialNav.move often no-ops with injected keys / pause / 0-size siblings.
            // Fall back to geometric focus among visible .focusable controls in the overlay.
            var items = Array.prototype.slice.call(overlay.querySelectorAll('.focusable')).filter(function (el) {
                return el.offsetWidth > 0 && el.offsetHeight > 0 && !el.hasAttribute('disabled');
            });
            if (!items.length) return false;

            var cur = (before && overlay.contains(before)) ? before : items[0];
            if (items.indexOf(cur) < 0) cur = items[0];
            var curRect = cur.getBoundingClientRect();
            var curCx = curRect.left + curRect.width / 2;
            var curCy = curRect.top + curRect.height / 2;
            var best = null;
            var bestScore = Infinity;
            for (var i = 0; i < items.length; i++) {
                var el = items[i];
                if (el === cur) continue;
                var r = el.getBoundingClientRect();
                var cx = r.left + r.width / 2;
                var cy = r.top + r.height / 2;
                var dx = cx - curCx;
                var dy = cy - curCy;
                var primary = 0;
                var secondary = 0;
                if (snDir === 'left') {
                    if (dx >= -2) continue;
                    primary = -dx;
                    secondary = Math.abs(dy);
                } else if (snDir === 'right') {
                    if (dx <= 2) continue;
                    primary = dx;
                    secondary = Math.abs(dy);
                } else if (snDir === 'up') {
                    if (dy >= -2) continue;
                    primary = -dy;
                    secondary = Math.abs(dx);
                } else {
                    if (dy <= 2) continue;
                    primary = dy;
                    secondary = Math.abs(dx);
                }
                var score = primary * 1000 + secondary;
                if (score < bestScore) {
                    bestScore = score;
                    best = el;
                }
            }

            if (!best) {
                return false;
            }

            try { best.focus({ preventScroll: true }); } catch (exFocus) { }
            if (window.SpatialNavigation && SpatialNavigation.focus) {
                try { SpatialNavigation.focus(best, true); } catch (exSnFocus) { }
            }
            return true;
        };

        window.K7.tvDpadHoldStop = function (isKeyUp) {
            var hold = window.K7._tvDpadHold;
            window.K7._tvDpadHold = null;
            if (!hold) return;

            if (hold.longTimer) clearTimeout(hold.longTimer);
            if (hold.timer) clearInterval(hold.timer);

            // Short press released before long-press threshold.
            if (isKeyUp && hold.mode === 'pending' && hold.dir) {
                var delta = window.K7.getTvSkipDelta
                    ? window.K7.getTvSkipDelta(hold.dir)
                    : (hold.dir < 0 ? -10 : 10);
                var nativeOk = false;
                try {
                    if (window.K7TvVideo && typeof K7TvVideo.skip === 'function') {
                        K7TvVideo.skip(hold.dir);
                        nativeOk = true;
                    } else if (window.K7TvVideo && typeof K7TvVideo.seekBy === 'function') {
                        K7TvVideo.seekBy(delta);
                        nativeOk = true;
                    }
                } catch (exBy) { }
                // Native already seeked - only ask Blazor for HUD. Otherwise full skip via DotNet.
                if (nativeOk)
                    invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSkipHud', delta);
                else
                    invokeCallbackAsync(_videoPlayerRemoteRef, 'OnRemoteSkipDirection', hold.dir);
            }
            // mode === 'scrub': interval stopped; leave scrub session for Select commit.
        };
        window.K7.tvDpadHoldStart = function (arrowKey, keyCode) {
            var arrow = arrowKey || '';
            var overlay = document.querySelector('.video-controls-overlay');
            var seekbar = overlay && overlay.querySelector('.seekbar-container');
            var editing = !!(seekbar && seekbar.hasAttribute('data-sn-editing'));
            var hidden = !!(overlay && overlay.classList.contains('controls-hidden'));
            var isHorizontal = arrow === 'ArrowLeft' || arrow === 'ArrowRight';
            var dir = arrow === 'ArrowLeft' ? -1 : 1;

            var onBar = !!(seekbar && document.activeElement === seekbar);
            if (hidden || !onBar || !isHorizontal) K7.SeekBar._shownBySkip = false;
            var skipOnBar = onBar && K7.SeekBar._shownBySkip;
            var cursorOnBar = onBar && !hidden && !skipOnBar && K7.SeekBar.arrowsMoveCursor(seekbar);

            // Chrome visible: navigate controls (all directions). Fake keydown never reaches
            // SpatialNavigation's own listener - move() + geometric fallback.
            if (overlay && !hidden && !(isHorizontal && (skipOnBar || cursorOnBar))
                && !(editing || (seekbar && seekbar.classList.contains('scrubbing')))) {
                window.K7.tvDpadHoldStop(false);
                if (!window.K7.navigateVideoOverlay(arrow))
                    window.K7.dispatchTvArrowKey(arrow, 'keydown', keyCode || 0, false);
                return;
            }

            if (!isHorizontal) {
                window.K7.tvDpadHoldStop(false);
                window.K7.dispatchTvArrowKey(arrow, 'keydown', keyCode || 0, false);
                return;
            }

            if (hidden && window.K7.selectCreditsCardButton(dir > 0)) {
                window.K7.tvDpadHoldStop(false);
                return;
            }

            // Already scrubbing (seekbar edit): accelerate with hold interval.
            if (editing || cursorOnBar || (seekbar && seekbar.classList.contains('scrubbing'))) {
                if (window.K7._tvDpadHold && window.K7._tvDpadHold.dir === dir
                    && window.K7._tvDpadHold.mode === 'scrub')
                    return;
                window.K7.tvDpadHoldStop(false);
                if (window.K7.beginSeekBarScrub) window.K7.beginSeekBarScrub(dir);
                window.K7._tvDpadHold = {
                    dir: dir,
                    mode: 'scrub',
                    timer: setInterval(function () {
                        if (window.K7.beginSeekBarScrub) window.K7.beginSeekBarScrub(dir);
                    }, 90)
                };
                return;
            }

            // Chrome hidden: arm short-skip vs long-scrub.
            // Ignore key-repeat while pending/scrubbing so OS auto-repeat cannot reset the
            // 400ms long-press timer (web keyboard) or stack a second hold.
            if (window.K7._tvDpadHold && window.K7._tvDpadHold.dir === dir
                && (window.K7._tvDpadHold.mode === 'pending' || window.K7._tvDpadHold.mode === 'scrub'))
                return;
            window.K7.tvDpadHoldStop(false);
            window.K7._tvDpadHold = {
                dir: dir,
                mode: 'pending',
                longTimer: setTimeout(function () {
                    var h = window.K7._tvDpadHold;
                    if (!h || h.dir !== dir || h.mode !== 'pending') return;
                    h.mode = 'scrub';
                    h.longTimer = null;
                    if (window.K7.beginSeekBarScrub) window.K7.beginSeekBarScrub(dir);
                    h.timer = setInterval(function () {
                        if (window.K7.beginSeekBarScrub) window.K7.beginSeekBarScrub(dir);
                    }, 90);
                }, 400)
            };
        };

        watchBlazorErrorUi();
    }

    // When Blazor shows #blazor-error-ui (circuit/render failure outside ErrorBoundary),
    // promote it as the top spatial-nav layer and focus Reload so TV remotes can recover.
    function watchBlazorErrorUi() {
        var el = document.getElementById('blazor-error-ui');
        if (!el) return;

        var reload = el.querySelector('a.reload, .reload');
        var dismiss = el.querySelector('.dismiss');
        if (reload) {
            reload.classList.add('focusable');
            if (!reload.hasAttribute('tabindex')) reload.setAttribute('tabindex', '0');
        }
        if (dismiss) {
            dismiss.classList.add('focusable');
            if (!dismiss.hasAttribute('tabindex')) dismiss.setAttribute('tabindex', '0');
        }

        var wasVisible = isBlazorErrorUiVisible(el);

        function sync() {
            var visible = isBlazorErrorUiVisible(el);
            if (visible === wasVisible) return;
            wasVisible = visible;

            if (visible) {
                pushLayer(el, 'error', {});
                if (window.SpatialNavigation) {
                    try { SpatialNavigation.makeFocusable(); } catch (e) { }
                }
                if (reload) {
                    setTimeout(function () {
                        try { reload.focus({ preventScroll: true }); } catch (e2) { }
                    }, 50);
                }
            } else {
                popLayer(el);
            }
        }

        var observer = new MutationObserver(sync);
        observer.observe(el, { attributes: true, attributeFilter: ['style', 'class'] });
    }

    function isBlazorErrorUiVisible(el) {
        if (!el) return false;
        // Blazor toggles the inline style to display:block on unhandled errors.
        if (el.style && el.style.display === 'block') return true;
        if (el.style && el.style.display === 'none') return false;
        return isElementVisible(el);
    }

    // Public API

    function handleBack() {
        var fakeEvent = { key: 'GoBack', preventDefault: function () {}, stopImmediatePropagation: function () {} };
        handleEscape(fakeEvent);
    }

    return {
        init: init,
        pushLayer: pushLayer,
        popLayer: popLayer,
        attachLayerCallback: attachLayerCallback,
        focusFirst: focusFirst,
        focusElement: focusElement,
        startEditing: startEditingElement,
        refresh: refresh,
        addSection: addSection,
        removeSection: removeSection,
        registerHomeEscape: registerHomeEscape,
        registerSelectionMode: registerSelectionMode,
        unregisterSelectionMode: unregisterSelectionMode,
        registerVideoPlayerBack: registerVideoPlayerBack,
        unregisterVideoPlayerBack: unregisterVideoPlayerBack,
        registerVideoPlayerRemote: registerVideoPlayerRemote,
        unregisterVideoPlayerRemote: unregisterVideoPlayerRemote,
        cancelEditingIn: cancelEditingIn,
        isFocusInside: isFocusInside,
        isElementEditing: isElementEditing,
        hasEditingIn: hasEditingIn,
        handleBack: handleBack
    };

})();

// RatingStars JS helper
window.K7 = window.K7 || {};

// Hero snap / focus-scroll is for keyboard and TV remotes only.
// Mouse and touch must not move the page when focusing or dragging carousels.
K7._inputModality = 'keyboard';
K7.isKeyboardNavMode = function () {
    return document.documentElement.classList.contains('platform-tv')
        || K7._inputModality === 'keyboard';
};
(function trackInputModality() {
    function setModality(mode) {
        if (K7._inputModality === mode
            && document.documentElement.getAttribute('data-input-modality') === mode) {
            return;
        }
        K7._inputModality = mode;
        document.documentElement.setAttribute('data-input-modality', mode);
    }

    setModality('keyboard');

    document.addEventListener('pointerdown', function () {
        setModality('pointer');
    }, true);
    // Mouse hover without a click must still exit keyboard mode, otherwise
    // hover overlays stay suppressed after arrow-key navigation.
    document.addEventListener('pointermove', function (e) {
        if (e.pointerType === 'mouse' || e.pointerType === 'pen') {
            setModality('pointer');
        }
    }, true);
    document.addEventListener('keydown', function (e) {
        var key = e.key;
        if (key === 'Tab'
            || key === 'ArrowUp' || key === 'ArrowDown'
            || key === 'ArrowLeft' || key === 'ArrowRight'
            || key === 'Home' || key === 'End'
            || key === 'PageUp' || key === 'PageDown') {
            setModality('keyboard');
        }
    }, true);
})();

// Menu rows keep one highlight: mouse hover moves DOM focus so :focus and
// :hover are never on two different items (that stacked outset rings and
// changed the dropdown height).
(function focusMenuItemOnHover() {
    var MENU_ITEM = '.k7-menu-item, .k7-menu-close, .k7-menu-back, .k7-menu-action,'
        + ' .playback-settings-nav-item, .playback-settings-close, .playback-settings-back,'
        + ' .k7-filter-menu__option, .k7-select-option,'
        + ' .k7-menu-dropdown .k7-btn, .app-nav-popover .k7-menu-item';
    var MENU_ROOT = '.k7-menu-dropdown--open, .k7-select-dropdown--open,'
        + ' .playback-settings-panel, .k7-filter-menu__menu, .app-nav-popover.open';

    document.addEventListener('pointerover', function (e) {
        if (e.pointerType !== 'mouse' && e.pointerType !== 'pen')
            return;

        var raw = e.target;
        if (!raw || !raw.closest)
            return;

        var item = raw.closest(MENU_ITEM);
        if (!item || item.disabled || item.getAttribute('aria-disabled') === 'true')
            return;

        var menu = item.closest(MENU_ROOT);
        if (!menu)
            return;

        var active = document.activeElement;
        if (active === item)
            return;
        if (active && (active.tagName === 'INPUT' || active.tagName === 'TEXTAREA' || active.isContentEditable))
            return;
        if (active && active.hasAttribute && active.hasAttribute('data-sn-editing'))
            return;

        try {
            item.focus({ preventScroll: true });
        } catch (ex) { }
    }, true);
})();

K7._backgroundLockCount = 0;
K7._dialogLockActive = false;

K7.setNativePlayerActive = function (active, windowsWebVideo) {
    document.documentElement.classList.toggle('native-player-active', !!active);
    document.body.classList.toggle('native-player-active', !!active);
    var useWindowsWebVideo = !!active && !!windowsWebVideo;
    document.documentElement.classList.toggle('windows-web-video', useWindowsWebVideo);
    document.body.classList.toggle('windows-web-video', useWindowsWebVideo);
    if (!useWindowsWebVideo && active) {
        if (window.blankK7VideoSurfaces)
            window.blankK7VideoSurfaces();
        document.querySelectorAll('.video-container, .video-js, .vjs-error-display, .vjs-modal-dialog, .vjs-poster, video').forEach(function (node) {
            node.style.display = 'none';
            node.style.visibility = 'hidden';
            node.style.opacity = '0';
            node.style.background = '#0d0907';
        });
    }
    if (!active) {
        document.documentElement.classList.remove('native-player-playing');
        document.body.classList.remove('native-player-playing');
        // Native path stamped inline display:none on .video-container. Clear it or
        // RemoteControlPanel (and the next local player shell) stay invisible.
        document.querySelectorAll('.video-container, .video-js, .vjs-error-display, .vjs-modal-dialog, .vjs-poster, video').forEach(function (node) {
            node.style.removeProperty('display');
            node.style.removeProperty('visibility');
            node.style.removeProperty('opacity');
            node.style.removeProperty('background');
        });
        requestAnimationFrame(function () {
            var app = document.getElementById('app');
            if (app) app.style.removeProperty('visibility');
            var chrome = document.querySelectorAll('.app-nav, .app-nav-bar, .app-nav-popover, .k7-menu-dropdown');
            for (var i = 0; i < chrome.length; i++) {
                chrome[i].style.removeProperty('visibility');
                chrome[i].style.removeProperty('opacity');
            }
            // Native video hides the WebView; Embla keeps stale 0-width snaps until reInit.
            // Delay past Android WebView IsVisible restore + layout.
            var settleAfterNativeVideo = function () {
                // Restore carousel snaps before focus so SpatialNav cannot land on loop-back.
                if (window.K7 && window.K7.reInitAndRestoreCarousels) {
                    window.K7.reInitAndRestoreCarousels();
                }
                if (window.K7 && window.K7.restoreFocusAfterNativeVideo) {
                    window.K7.restoreFocusAfterNativeVideo();
                }
                if (window.SpatialNav && window.SpatialNav.refresh) window.SpatialNav.refresh();
                if (window.K7 && window.K7.restoreFocusAfterNativeVideo) {
                    window.K7.restoreFocusAfterNativeVideo();
                }
            };
            setTimeout(function () {
                requestAnimationFrame(settleAfterNativeVideo);
            }, 50);
            setTimeout(function () {
                requestAnimationFrame(settleAfterNativeVideo);
            }, 220);
            // The page then reads the progress again and may replace its Play button: the focus
            // would fall to the top bar. Until a key is pressed, bring it back.
            var keyPressed = false;
            var onKey = function () { keyPressed = true; };
            window.addEventListener('keydown', onKey, true);
            [600, 1200, 2000].forEach(function (delay, index, delays) {
                setTimeout(function () {
                    var active = document.activeElement;
                    var lost = !active || active === document.body || !!active.closest('.app-nav');
                    if (!keyPressed && lost && !document.body.classList.contains('native-player-active'))
                        window.K7.restoreFocusAfterNativeVideo();
                    if (index === delays.length - 1) window.removeEventListener('keydown', onKey, true);
                }, delay);
            });
        });
    }
};

/** ReInit Embla after the WebView is shown again, keeping the last real snap. */
K7.reInitAndRestoreCarousels = function () {
    var nodes = document.querySelectorAll('[data-carousel]');
    for (var i = 0; i < nodes.length; i++) {
        var restore = nodes[i].__k7RestoreCarousel;
        if (typeof restore === 'function') {
            try { restore(); } catch (e) { /* ignore */ }
            continue;
        }
        if (nodes[i].__embla) {
            try { nodes[i].__embla.reInit(); } catch (e2) { /* ignore */ }
        }
    }
};

function resolveHeroFocusable(target) {
    if (!target) return null;
    if (target.classList && target.classList.contains('focusable')) return target;
    if (target.querySelector) {
        var inner = target.querySelector('.focusable, button, a, [tabindex]:not([tabindex="-1"])');
        if (inner) return inner;
    }
    return target;
}

function scrollCarouselToFocusedItem(el) {
    if (!el || !el.closest) return;
    var carousel = el.closest('[data-carousel]');
    if (!carousel || !carousel.__embla) return;
    var item = el.closest('[data-carousel-item]');
    if (!item) return;
    var slides = [];
    try { slides = carousel.__embla.slideNodes(); } catch (e) { return; }
    for (var i = 0; i < slides.length; i++) {
        if (slides[i] === item) {
            try { carousel.__embla.scrollTo(i, true); } catch (e2) { }
            return;
        }
    }
}

/** After Android/iOS native chrome closes, put TV focus back on Play or the hero carousel card. */
K7.restoreFocusAfterNativeVideo = function () {
    var root = document.querySelector('[data-tv-scroll]');
    if (root && window.K7 && window.K7.TvDetailScroll && window.K7.TvDetailScroll.hasInstance(root)) {
        try { window.K7.TvDetailScroll.scrollToMain(root, true); } catch (e) { /* ignore */ }
    }

    var lastHero = null;
    if (root && window.K7 && window.K7.TvDetailScroll && window.K7.TvDetailScroll.getLastHeroFocus) {
        try { lastHero = window.K7.TvDetailScroll.getLastHeroFocus(root); } catch (e2) { lastHero = null; }
    }

    var target =
        document.querySelector('[data-tv-scroll-zone="actions"] [data-initial-focus]')
        || document.querySelector('.movie-actions-play[data-initial-focus], .serie-actions-play[data-initial-focus], .episode-actions-play[data-initial-focus]')
        || document.querySelector('[data-tv-scroll-zone="actions"][data-initial-focus]')
        || document.querySelector('[data-tv-scroll-zone="episodes"] [data-initial-focus]')
        || document.querySelector('[data-tv-scroll-zone="seasons"] [data-initial-focus]')
        || lastHero
        || document.querySelector('[data-initial-focus]');
    if (!target) return;

    target = resolveHeroFocusable(target);
    scrollCarouselToFocusedItem(target);

    if (window.SpatialNav && window.SpatialNav.focusElement) {
        window.SpatialNav.focusElement(target);
    } else {
        target.focus({ preventScroll: true });
    }
};

/** Android/iOS native MediaElement: unlock CSS/WebView see-through once frames can show. */
K7.setNativePlayerPlaying = function (playing) {
    document.documentElement.classList.toggle('native-player-playing', !!playing);
    document.body.classList.toggle('native-player-playing', !!playing);
};

K7._updateBackgroundLock = function () {
    var locked = K7._backgroundLockCount > 0 || K7._dialogLockActive;
    document.body.classList.toggle('k7-overlay-locked', locked);
};

K7.acquireBackgroundInteractionLock = function () {
    K7._backgroundLockCount++;
    K7._updateBackgroundLock();
};

K7.releaseBackgroundInteractionLock = function () {
    K7._backgroundLockCount = Math.max(0, K7._backgroundLockCount - 1);
    K7._updateBackgroundLock();
};

K7.acquireMobileBackgroundInteractionLock = function () {
    if (window.innerWidth >= 600) return false;
    K7.acquireBackgroundInteractionLock();
    return true;
};

K7.releaseMobileBackgroundInteractionLock = function () {
    if (window.innerWidth >= 600) return;
    K7.releaseBackgroundInteractionLock();
};

K7.setDialogOpen = function (open) {
    var shouldLock = !!open;
    if (shouldLock === !!K7._dialogLockActive) return;
    K7._dialogLockActive = shouldLock;
    K7._updateBackgroundLock();
};

K7.isImageLoaded = function (element) {
    return !!element && element.complete && element.naturalHeight > 0;
};

K7.scrollSearchSelectOptionIntoView = function (dropdown, index) {
    if (!dropdown || index < 0) return;
    var options = dropdown.querySelectorAll('.k7-search-select-option');
    var option = options[index];
    if (option) option.scrollIntoView({ block: 'nearest' });
};

K7.attachSearchSelectPortal = function (root, dropdown) {
    if (!root || !dropdown) return;
    K7._teleportMenuElement(dropdown, root);
    dropdown.classList.add('k7-search-select-dropdown--teleported');
};

K7.detachSearchSelectPortal = function (root, dropdown) {
    // A dropdown that never rendered (closed, or Inline mode) arrives as an empty
    // element reference: an object without classList.
    if (!dropdown || !dropdown.classList) return;
    K7._restoreMenuElement(dropdown, root);
    dropdown.classList.remove('k7-search-select-dropdown--teleported');
};

K7.positionSearchSelectDropdown = function (root, dropdown) {
    if (!root || !dropdown) return;

    dropdown._k7SearchSelectRoot = root;
    // Escape dialog/rule-row stacking so hints paint above later controls.
    K7.attachSearchSelectPortal(root, dropdown);

    var rect = root.getBoundingClientRect();
    var gap = 4;
    var maxHeight = Math.min(240, Math.floor(window.innerHeight * 0.4));
    var spaceBelow = window.innerHeight - rect.bottom - gap;
    var spaceAbove = rect.top - gap;
    var openUp = spaceBelow < 120 && spaceAbove > spaceBelow;
    var z = String((parseInt(getComputedStyle(document.documentElement).getPropertyValue('--z-dialog'), 10) || 1300) + 10);

    dropdown.style.position = 'fixed';
    dropdown.style.left = Math.max(8, Math.min(rect.left, window.innerWidth - rect.width - 8)) + 'px';
    dropdown.style.width = Math.max(rect.width, 160) + 'px';
    dropdown.style.right = 'auto';
    dropdown.style.maxHeight = maxHeight + 'px';
    dropdown.style.zIndex = z;

    if (openUp) {
        dropdown.style.top = 'auto';
        dropdown.style.bottom = (window.innerHeight - rect.top + gap) + 'px';
    } else {
        dropdown.style.bottom = 'auto';
        dropdown.style.top = (rect.bottom + gap) + 'px';
    }
};

K7.scrollSearchSelectIntoMenuView = function (root) {
    if (!root || window.innerWidth >= 600) return;
    var menu = root.closest('.k7-menu-dropdown');
    if (!menu) return;
    root.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
};

K7.bindSearchSelectMenuDismiss = function (root) {
    if (!root || window.innerWidth >= 600) return;
    var menu = root.closest('.k7-menu-dropdown');
    if (!menu) return;

    if (menu.__k7SearchSelectRoot === root && menu.__k7SearchDismissHandler) return;

    if (menu.__k7SearchDismissHandler) {
        menu.removeEventListener('pointerdown', menu.__k7SearchDismissHandler, true);
    }

    menu.__k7SearchSelectRoot = root;
    menu.__k7SearchDismissHandler = function (e) {
        if (!root.classList.contains('k7-search-select--editing')
            && !root.classList.contains('k7-search-select--open')) {
            return;
        }
        if (root.contains(e.target)) return;
        var input = root.querySelector('input, textarea');
        if (input) input.blur();
    };
    menu.addEventListener('pointerdown', menu.__k7SearchDismissHandler, true);
};

K7.unbindSearchSelectMenuDismiss = function (root) {
    if (!root) return;
    var menu = root.closest('.k7-menu-dropdown');
    if (!menu || menu.__k7SearchSelectRoot !== root) return;
    if (menu.__k7SearchDismissHandler) {
        menu.removeEventListener('pointerdown', menu.__k7SearchDismissHandler, true);
    }
    menu.__k7SearchDismissHandler = null;
    menu.__k7SearchSelectRoot = null;
};

K7.isFocusWithin = function (root) {
    return !!(root && document.activeElement && root.contains(document.activeElement));
};

K7.isSpatialEditingIn = function (root) {
    if (!root || !root.querySelector) return false;
    var input = root.querySelector('input, textarea');
    return !!(input && input.hasAttribute('data-sn-editing'));
};

K7.resumeSpatialNavIfIdle = function () {
    if (document.querySelector('[data-sn-editing]')) return;
    if (document.querySelector('.k7-search-select--open')) return;
    if (window.SpatialNavigation) SpatialNavigation.resume();
};

K7.initSoftKeyboardBridge = function (dotNetRef) {
    K7._softKeyboardDotNetRef = dotNetRef;
};

K7.showSoftKeyboard = function () {
    if (K7._softKeyboardDotNetRef) {
        K7._softKeyboardDotNetRef.invokeMethodAsync('Show').catch(function () { });
    }
};

K7.hideSoftKeyboard = function () {
    if (K7._softKeyboardDotNetRef) {
        K7._softKeyboardDotNetRef.invokeMethodAsync('Hide').catch(function () { });
    }
};

// Gives the input real DOM focus without entering edit mode, so the existing
// OK/Enter activation flow (SpatialNav.handleEnter -> startEditing) picks it up
// the same way it does for a control the user spatial-navigated to manually.
// Do NOT start editing here: this runs from Blazor's OnAfterRenderAsync, outside
// a direct user gesture, so most WebViews (Android TV included) will not raise
// the on-screen keyboard even if we removed readonly and focused synchronously.
K7.focusSearchSelectInput = function (root) {
    var input = root && root.querySelector ? root.querySelector('input, textarea') : null;
    if (input) input.focus({ preventScroll: true });
};

K7.bindSearchSelectEditing = function (root, dotNetRef) {
    if (!root || !dotNetRef) return;
    var input = root.querySelector('input, textarea');
    if (!input || input.__k7SearchSelectBound) return;
    input.__k7SearchSelectBound = true;
    input.addEventListener('sn:editstart', function () {
        dotNetRef.invokeMethodAsync('OnSpatialEditStarted');
    });
    input.addEventListener('sn:editcancel', function () {
        dotNetRef.invokeMethodAsync('OnSpatialEditEnded');
    });
    input.addEventListener('sn:editcommit', function () {
        dotNetRef.invokeMethodAsync('OnSpatialEditEnded');
    });
};

K7.setSafeArea = function (top, bottom, left, right) {
    var s = document.documentElement.style;
    s.setProperty('--k7-safe-top', top + 'px');
    s.setProperty('--k7-safe-bottom', bottom + 'px');
    s.setProperty('--k7-safe-left', left + 'px');
    s.setProperty('--k7-safe-right', right + 'px');
};

// Same cutoff as the CSS bottom sheet (@media max-width: 599.98px).
// window.innerWidth includes the scrollbar, so a desktop window shrunk into
// the mobile layout can still report >= 600 and skip the sheet path.
K7.isNarrowViewport = function () {
    return window.matchMedia('(max-width: 599.98px)').matches;
};

// Tells a browser back / forward from a link or a NavigateTo: Blazor reports them the same way.
K7.HistoryBack = {
    _popped: false,
    reset: function () {
        K7.HistoryBack._popped = false;
    },
    consume: function () {
        var popped = K7.HistoryBack._popped;
        K7.HistoryBack._popped = false;
        return popped;
    },
    // Closes the menu or dialog on top as Escape does. False when there is none.
    closeMenuOrDialog: function () {
        if (!document.querySelector('.k7-menu-dropdown--open, .k7-dialog-backdrop, .k7-dialog-paper')) return false;
        SpatialNav.handleBack();
        return true;
    }
};
window.addEventListener('popstate', function () { K7.HistoryBack._popped = true; }, true);

// Mini music player slots: the navbar copy shows from 600px, the bottom dock below. Both stay
// mounted (layout CSS keys off them), but only the displayed one keeps rendering its progress.
K7.MiniPlayerSlot = {
    _entries: {},
    _nextId: 1,
    observe: function (query, dotNetRef) {
        var mql = window.matchMedia(query);
        var id = K7.MiniPlayerSlot._nextId++;
        var handler = function (e) {
            dotNetRef.invokeMethodAsync('OnSlotVisibilityChanged', e.matches).catch(function () { });
        };
        if (mql.addEventListener) mql.addEventListener('change', handler);
        else mql.addListener(handler);
        K7.MiniPlayerSlot._entries[id] = { mql: mql, handler: handler };
        return id;
    },
    matches: function (query) {
        return window.matchMedia(query).matches;
    },
    unobserve: function (id) {
        var entry = K7.MiniPlayerSlot._entries[id];
        if (!entry) return;
        if (entry.mql.removeEventListener) entry.mql.removeEventListener('change', entry.handler);
        else entry.mql.removeListener(entry.handler);
        delete K7.MiniPlayerSlot._entries[id];
    }
};

K7._resetMenuInlineLayout = function (dropdown) {
    if (!dropdown || !dropdown.style) return;
    var s = dropdown.style;
    s.position = '';
    s.top = '';
    s.bottom = '';
    s.left = '';
    s.right = '';
    s.width = '';
    s.minWidth = '';
    s.maxWidth = '';
    s.maxHeight = '';
    s.transform = '';
    s.overflowY = '';
    s.zIndex = '';
    s.opacity = '';
    s.visibility = '';
    s.display = '';
};

K7.positionDropdown = function (root, dropdown) {
    if (!root || !dropdown) return;

    // On mobile, CSS bottom sheet handles positioning.
    // Drop leftover desktop inline top/left or the sheet collapses against CSS bottom.
    if (K7.isNarrowViewport()) {
        K7._resetMenuInlineLayout(dropdown);
        return;
    }

    var isSubmenu = !!root.closest('.k7-menu-dropdown');
    var positionAnchor = K7._menuPositionAnchor;
    var anchor = K7._resolveMenuAnchor(root);
    if (positionAnchor) {
        anchor = positionAnchor;
    }
    var anchorRect = anchor.getBoundingClientRect();
    if (anchorRect.width === 0 && anchorRect.height === 0) {
        var mediaCardFallback = resolveMediaCardFromMenuRoot(root, positionAnchor);
        if (mediaCardFallback) {
            anchor = mediaCardFallback.querySelector('.media-card-container') || mediaCardFallback;
            anchorRect = anchor.getBoundingClientRect();
        }
    }
    var gap = 4;
    var inVideoPlayer = root.closest('.video-controls-overlay');
    if (inVideoPlayer && isSubmenu) gap = 8;

    // Use fixed positioning to escape stacking contexts
    dropdown.style.position = 'fixed';
    dropdown.style.top = '';
    dropdown.style.bottom = '';
    dropdown.style.left = '';
    dropdown.style.right = '';
    dropdown.style.maxHeight = '';
    dropdown.style.maxWidth = '';
    dropdown.style.width = '';
    dropdown.style.minWidth = '';
    dropdown.style.overflowY = '';

    // Measure dropdown size
    dropdown.style.visibility = 'hidden';
    dropdown.style.opacity = '0';
    dropdown.style.display = 'block';
    var ddRect = dropdown.getBoundingClientRect();
    dropdown.style.display = '';
    dropdown.style.visibility = '';
    dropdown.style.opacity = '';

    var isPortaled = dropdown.classList.contains('k7-menu-portal');
    var cbOffset = isPortaled ? { left: 0, top: 0 } : K7._getFixedContainingBlockOffset(dropdown);

    var vw = window.innerWidth;
    var vh = window.innerHeight;

    if (isSubmenu) {
        var parentDropdown = root.parentElement && root.parentElement.closest
            ? root.parentElement.closest('.k7-menu-dropdown')
            : root.closest('.k7-menu-dropdown');
        if (!parentDropdown) return;
        var parentRect = parentDropdown.getBoundingClientRect();

        var leftOfParent = parentRect.left - ddRect.width - gap;
        if (inVideoPlayer || leftOfParent >= 8) {
            dropdown.style.left = (Math.max(8, leftOfParent) - cbOffset.left) + 'px';
        } else {
            var rightOfParent = parentRect.right + gap;
            if (rightOfParent + ddRect.width <= vw - 8) {
                dropdown.style.left = (rightOfParent - cbOffset.left) + 'px';
            } else {
                dropdown.style.left = (8 - cbOffset.left) + 'px';
            }
        }

        var top = anchorRect.top;
        if (top + ddRect.height > vh - 8) {
            top = vh - ddRect.height - 8;
        }
        if (top < 8) top = 8;
        dropdown.style.top = (top - cbOffset.top) + 'px';
        dropdown.style.maxHeight = 'calc(100vh - 16px)';
        dropdown.style.overflowY = 'auto';
        dropdown.style.minWidth = Math.max(parentRect.width, 180) + 'px';
        dropdown.style.transform = 'none';
        dropdown.style.zIndex = '100014';
    } else {
        root.classList.remove('k7-menu--upward');
        var mediaCard = resolveMediaCardFromMenuRoot(root, positionAnchor);
        if (dropdown._k7MenuPoint) {
            dropdown.classList.toggle('k7-menu-dropdown--card-corner', !!mediaCard);
            K7._positionAtPoint(dropdown, dropdown._k7MenuPoint, cbOffset, vw, vh);
            return;
        }
        if (mediaCard) {
            dropdown.classList.add('k7-menu-dropdown--card-corner');
            var cardEl = mediaCard.querySelector('.media-card-container') || anchor;
            var cardRect = cardEl.getBoundingClientRect();
            K7._positionMediaCardDropdown(dropdown, mediaCard, cardRect, ddRect, cbOffset, vw, vh);
            return;
        }

        dropdown.classList.remove('k7-menu-dropdown--card-corner');

        // TV toolbar menus (library filters / sort): keep them under the activator.
        // Do not flip above the top chrome.
        if (K7._isTvUi() && !inVideoPlayer && K7._isTvToolbarOverlay(root)) {
            K7._positionBelowAnchor(dropdown, anchorRect, ddRect, cbOffset, vw, vh, gap);
            return;
        }

        // Root menu: open below/above the activator
        var spaceBelow = vh - anchorRect.bottom - gap;
        var spaceAbove = anchorRect.top - gap;
        var placeAbove = spaceBelow < ddRect.height && spaceAbove > spaceBelow;

        if (placeAbove) root.classList.add('k7-menu--upward');
        // Room on neither side: the menu slides over its button rather than out of the screen.
        K7._clampMenuVertically(
            dropdown,
            placeAbove ? anchorRect.top - gap - ddRect.height : anchorRect.bottom + gap,
            ddRect.height, vh, 8, cbOffset);

        // Horizontal: align right edge to anchor right, shift if overflows
        var left = anchorRect.right - ddRect.width;
        if (left < 8) {
            left = 8;
        }
        if (left + ddRect.width > vw - 8) {
            left = vw - ddRect.width - 8;
        }
        dropdown.style.left = (left - cbOffset.left) + 'px';
    }
};

// Right click with a mouse: the menu opens at the pointer, on the side that has room.
K7._pointerMenuRequest = null;

K7._rememberMenuPoint = function (e) {
    // A long press and the menu key fire the same event: their menu stays on the element.
    var mouse = e.button === 2 && (!e.pointerType || e.pointerType === 'mouse');
    K7._pointerMenuRequest = mouse && !K7._isTvUi()
        ? { x: e.clientX, y: e.clientY, at: performance.now() }
        : null;
};

K7._takeMenuPoint = function () {
    var request = K7._pointerMenuRequest;
    K7._pointerMenuRequest = null;
    return request && performance.now() - request.at < 2000 ? request : null;
};

// Second right click on the card whose menu is open: the menu is not opened again, so it
// has to be moved. Another card opens it anew and takes the point by itself.
K7._moveOpenCardMenu = function () {
    setTimeout(function () {
        var dropdown = document.querySelector('.k7-menu-dropdown--open');
        if (!K7._pointerMenuRequest || !dropdown || !dropdown._k7MenuRoot || K7.isNarrowViewport()) return;
        dropdown._k7MenuPoint = K7._takeMenuPoint();
        K7._anchorMenuPoint(dropdown);
        K7.positionDropdown(dropdown._k7MenuRoot, dropdown);
    }, 150);
};

K7._positionAtPoint = function (dropdown, point, cbOffset, vw, vh) {
    var margin = 8;
    dropdown.style.transform = 'none';
    dropdown.style.zIndex = '100014';
    dropdown.style.maxHeight = 'none';

    dropdown.style.visibility = 'hidden';
    dropdown.style.display = 'block';
    var width = dropdown.offsetWidth;
    var height = dropdown.offsetHeight;
    dropdown.style.visibility = '';
    dropdown.style.display = '';

    var top = point.y + height <= vh - margin || point.y - height < margin
        ? point.y
        : point.y - height;
    K7._clampMenuVertically(dropdown, top, height, vh, margin, cbOffset);

    var left = point.x + width <= vw - margin ? point.x : point.x - width;
    dropdown.style.left = (Math.max(margin, left) - cbOffset.left) + 'px';
};

function resolveMediaCardFromMenuRoot(root, positionAnchor) {
    if (positionAnchor && positionAnchor.closest) {
        var fromAnchor = positionAnchor.closest('.media-card');
        if (fromAnchor) return fromAnchor;
        if (positionAnchor.classList && positionAnchor.classList.contains('media-card'))
            return positionAnchor;
    }
    return root && root.closest ? root.closest('.media-card') : null;
}

K7._positionMediaCardDropdown = function (dropdown, mediaCard, cardRect, ddRect, cbOffset, vw, vh) {
    var margin = 8;
    var gap = 4;
    var isTv = document.documentElement.classList.contains('platform-tv')
        || window.__k7TvNativeRemote === true;

    dropdown.style.transform = 'none';
    dropdown.style.zIndex = '100014';
    dropdown.style.width = '';
    dropdown.style.minWidth = '';
    dropdown.style.maxWidth = (vw - margin * 2) + 'px';

    dropdown.style.visibility = 'hidden';
    dropdown.style.display = 'block';
    var box = dropdown.getBoundingClientRect();
    dropdown.style.visibility = '';
    dropdown.style.display = '';

    var menuWidth = box.width || ddRect.width;
    var menuHeight = box.height || ddRect.height;

    if (isTv) {
        dropdown.style.maxHeight = 'none';
        dropdown.style.overflowY = 'visible';

        var tvTop = cardRect.top + (cardRect.height - menuHeight) / 2;
        K7._clampMenuVertically(dropdown, tvTop, menuHeight, vh, margin, cbOffset);

        var tvLeft = cardRect.left + (cardRect.width - menuWidth) / 2;
        if (tvLeft < margin) tvLeft = margin;
        if (tvLeft + menuWidth > vw - margin) tvLeft = Math.max(margin, vw - margin - menuWidth);

        dropdown.style.left = (tvLeft - cbOffset.left) + 'px';
        return;
    }

    var available = Math.max(80, vh - margin * 2);
    var needsScroll = menuHeight > available;
    dropdown.style.overflowY = needsScroll ? 'auto' : 'visible';
    dropdown.style.maxHeight = needsScroll ? available + 'px' : 'none';

    var activator = mediaCard.querySelector('.media-card-menu .media-card-menu-trigger')
        || mediaCard.querySelector('.media-card-menu .k7-menu-activator-inner');
    var trigger = activator ? activator.getBoundingClientRect() : null;
    var triggerTop = trigger && trigger.height > 0 ? trigger.top : cardRect.bottom - 48;
    var triggerBottom = trigger && trigger.height > 0 ? trigger.bottom : cardRect.bottom;
    var cap = Math.min(menuHeight, available);
    var fitsAbove = triggerTop - gap - cap >= margin;
    var fitsBelow = triggerBottom + gap + cap <= vh - margin;
    var placeAbove = fitsAbove || (!fitsBelow && (triggerTop - margin) >= (vh - triggerBottom));
    var preferredTop = placeAbove ? triggerTop - gap - cap : triggerBottom + gap;

    K7._clampMenuVertically(dropdown, preferredTop, cap, vh, margin, cbOffset);

    // Left-aligned to card when there is room on the right; otherwise right-aligned to card
    var left = cardRect.left;
    if (left + menuWidth > vw - margin) {
        left = cardRect.right - menuWidth;
    }
    if (left < margin) {
        left = margin;
    }

    dropdown.style.left = (left - cbOffset.left) + 'px';
};

K7._clampMenuVertically = function (dropdown, preferredTop, menuHeight, vh, margin, cbOffset) {
    var maxBox = Math.max(80, vh - margin * 2);
    var height = Math.min(menuHeight, maxBox);
    var top = preferredTop;
    if (top + height > vh - margin) {
        top = vh - margin - height;
    }
    if (top < margin || menuHeight > maxBox) {
        top = margin;
        height = Math.min(height, vh - margin - top);
        dropdown.style.maxHeight = Math.max(80, height) + 'px';
        dropdown.style.overflowY = 'auto';
    }
    dropdown.style.top = (top - cbOffset.top) + 'px';
    dropdown.style.bottom = '';
};

K7._suppressEnterUntilKeyUp = false;
K7._swallowNextEnterClick = false;
K7._enterSuppressCallbacks = [];

// Physical keyboard / TV numpad capture for PinDialog.
K7.pinDialogKeyCapture = {
    _ref: null,
    _onKey: null,
    _focusTimer: null,

    attach: function (dotNetRef) {
        this.detach();
        this._ref = dotNetRef;
        var self = this;
        this._onKey = function (e) {
            if (!self._ref) return;
            if (!document.querySelector('.pin-dialog')) return;

            var digit = K7.pinDialogKeyCapture._digitFromEvent(e);
            if (digit !== null) {
                e.preventDefault();
                e.stopPropagation();
                self._ref.invokeMethodAsync('OnCapturedKey', digit);
                return;
            }

            var key = e.key;
            if (key !== 'Backspace')
                return;

            e.preventDefault();
            e.stopPropagation();
            self._ref.invokeMethodAsync('OnCapturedKey', key);
        };
        // Capture so TV number keys are seen even when focus is still on the profile card.
        document.addEventListener('keydown', this._onKey, true);
        this._focusKeypad();
    },

    _digitFromEvent: function (e) {
        var key = e.key || '';
        if (key === 'Backspace' || key === 'Tab' || key === 'Enter' || key === 'Escape'
            || key === 'ArrowUp' || key === 'ArrowDown' || key === 'ArrowLeft' || key === 'ArrowRight')
            return null;
        if (key.length === 1 && key >= '0' && key <= '9')
            return key;
        if (/^Numpad[0-9]$/.test(key))
            return key.charAt(6);

        var code = e.code || '';
        if (/^Digit[0-9]$/.test(code))
            return code.charAt(5);
        if (/^Numpad[0-9]$/.test(code))
            return code.charAt(6);

        var kc = e.keyCode || 0;
        if (kc >= 48 && kc <= 57)
            return String(kc - 48);
        if (kc >= 96 && kc <= 105)
            return String(kc - 96);
        // Android KEYCODE_0..9 (7-16) and KEYCODE_NUMPAD_0..9 (144-153) when e.key is omitted.
        if (key === '' || key === 'Unidentified') {
            if (kc >= 7 && kc <= 16)
                return String(kc - 7);
            if (kc >= 144 && kc <= 153)
                return String(kc - 144);
        }
        return null;
    },

    _focusKeypad: function () {
        var self = this;
        function waitForEnterRelease() {
            if (!self._ref) return;
            if (window.K7 && (K7._suppressEnterUntilKeyUp || K7._swallowNextEnterClick)) {
                self._focusTimer = setTimeout(waitForEnterRelease, 40);
                return;
            }
            self._focusKeypadNow(0);
        }
        waitForEnterRelease();
    },

    _focusKeypadNow: function (attempt) {
        var self = this;
        var delays = [0, 50, 120, 250, 450, 800];
        if (!self._ref) return;
        var key = document.querySelector('.pin-dialog__keypad .focusable, .pin-dialog__keypad .k7-btn');
        if (key) {
            try { key.focus({ preventScroll: true }); } catch (ex) { }
            if (document.activeElement === key)
                return;
        }
        var next = attempt + 1;
        if (next < delays.length) {
            self._focusTimer = setTimeout(function () { self._focusKeypadNow(next); }, delays[next] - delays[attempt]);
        }
    },

    detach: function () {
        if (this._focusTimer) {
            clearTimeout(this._focusTimer);
            this._focusTimer = null;
        }
        if (this._onKey) {
            document.removeEventListener('keydown', this._onKey, true);
            this._onKey = null;
        }
        this._ref = null;
    }
};

K7.registerMediaCardLongPress = function (el, dotNetRef) {
    if (!el) return;
    el._k7MediaCardDotNet = dotNetRef;
};

K7.unregisterMediaCardLongPress = function (el) {
    if (!el) return;
    el._k7MediaCardDotNet = null;
};

K7._menuPositionAnchor = null;

K7.setMenuPositionAnchor = function (el) {
    K7._menuPositionAnchor = el || null;
};

K7.clearMenuPositionAnchor = function () {
    K7._menuPositionAnchor = null;
};

// K7Menu open: anchor, portal and position in one interop call.
K7.placeMenuDropdown = function (root, dropdown, backdrop, anchor) {
    K7._menuPositionAnchor = anchor || null;
    dropdown._k7MenuPoint = K7._takeMenuPoint();
    dropdown._k7MenuRoot = root;
    dropdown._k7MenuBackdrop = backdrop;
    dropdown._k7MenuPlacedOn = anchor || null;
    K7._anchorMenuPoint(dropdown);
    K7.attachMobileMenu(root, dropdown, backdrop);
    K7.positionDropdownDeferred(root, dropdown);
    K7._followMenuSize(root, dropdown);
    K7._followMenuScroll(dropdown);
};

// What an open menu hangs on: its button, its card or its line.
K7._menuAnchorRect = function (dropdown) {
    var el = dropdown._k7MenuPlacedOn || K7._resolveMenuAnchor(dropdown._k7MenuRoot);
    var rect = el && el.isConnected ? el.getBoundingClientRect() : null;
    return rect && (rect.width || rect.height) ? rect : null;
};

// Where the right click fell on the card or the line, to find the place again when they move.
K7._anchorMenuPoint = function (dropdown) {
    var point = dropdown._k7MenuPoint;
    var rect = point && K7._menuAnchorRect(dropdown);
    if (rect) point.from = { x: point.x - rect.left, y: point.y - rect.top };
};

// The window changed size: an open menu goes back to its button, or becomes the card of the phones
// (and the other way round). The style sheet does nothing against the place written on the element.
K7._replaceOpenMenu = function (dropdown) {
    var root = dropdown._k7MenuRoot;
    if (!root || !root.isConnected) return;

    var focused = dropdown.contains(document.activeElement) ? document.activeElement : null;
    var scrolled = dropdown.scrollTop;
    var shared = K7._menuPositionAnchor;
    K7._menuPositionAnchor = dropdown._k7MenuPlacedOn;
    try {
        if (K7.isNarrowViewport()) {
            K7.attachMobileMenu(root, dropdown, dropdown._k7MenuBackdrop);
            K7._resetMenuInlineLayout(dropdown);
        } else {
            // It stays in the portal: only what belongs to the phones goes.
            dropdown.classList.remove('k7-menu-dropdown--teleported');
            K7._releaseMobileOverlayLock(root);

            var rect = K7._menuAnchorRect(dropdown);
            var point = dropdown._k7MenuPoint;
            if (rect && point && point.from) {
                point.x = Math.min(rect.left + point.from.x, window.innerWidth - 8);
                point.y = Math.min(rect.top + point.from.y, window.innerHeight - 8);
            }
            // A button that this width does not show gives no place: the menu keeps its own.
            if (rect || point) K7.positionDropdown(root, dropdown);
        }
    } finally {
        K7._menuPositionAnchor = shared;
    }
    dropdown.scrollTop = scrolled;
    // Moving the menu in the page takes the focus away from it.
    if (focused && document.activeElement !== focused) focused.focus({ preventScroll: true });
    K7._markMenuEnds(dropdown);
    K7._placeMenuPanel(dropdown.querySelector('.k7-menu-panel'));
};

K7._replaceOpenOverlays = function () {
    document.querySelectorAll('.k7-menu-dropdown--open.k7-menu-dropdown--placed').forEach(K7._replaceOpenMenu);

    document.querySelectorAll('.k7-select-dropdown--open.k7-select-dropdown--placed').forEach(function (dropdown) {
        var button = dropdown._k7SelectButton;
        if (!button || !button.isConnected) return;
        if (K7.isNarrowViewport()) K7._acquireMobileOverlayLock(dropdown._k7SelectRoot);
        else K7._releaseMobileOverlayLock(dropdown._k7SelectRoot);
        K7.positionSelectDropdown(button, dropdown);
    });

    document.querySelectorAll('.k7-search-select-dropdown--teleported').forEach(function (dropdown) {
        var root = dropdown._k7SearchSelectRoot;
        if (root && root.isConnected) K7.positionSearchSelectDropdown(root, dropdown);
    });

    document.querySelectorAll('.playback-settings-stack').forEach(function (stack) {
        if (stack._k7Detail && stack._k7Detail.isConnected) K7.positionPlaybackSettingsDetail(stack, stack._k7Detail);
    });
};

(function () {
    var frame = 0;
    var settled = 0;
    window.addEventListener('resize', function () {
        if (!frame) {
            frame = requestAnimationFrame(function () {
                frame = 0;
                K7._replaceOpenOverlays();
            });
        }
        // Pages change layout after the event, once Blazor has rendered: the button moves again.
        clearTimeout(settled);
        settled = setTimeout(K7._replaceOpenOverlays, 250);
    }, { passive: true });
})();

// Height of the arrow at an end of a menu that scrolls (components.css).
K7._menuEdge = 36;

// Says which ends of a menu hide entries, for the fade and the arrow of the style sheet.
K7._markMenuEnds = function (dropdown) {
    var max = dropdown.scrollHeight - dropdown.clientHeight;
    var scrolls = max > 1 && getComputedStyle(dropdown).overflowY !== 'visible';
    dropdown.toggleAttribute('data-more-above', scrolls && dropdown.scrollTop > 1);
    dropdown.toggleAttribute('data-more-below', scrolls && dropdown.scrollTop < max - 1);
};

// A menu too high for the screen: its arrows scroll it, as long as the mouse stays on them, or by
// most of a page on a click or a tap. The arrows are drawn by the menu itself, hence the target.
K7._followMenuScroll = function (dropdown) {
    if (!dropdown) return;
    dropdown.scrollTop = 0;
    if (dropdown._k7ScrollFollowed) return;
    dropdown._k7ScrollFollowed = true;

    var direction = 0;
    var frame = 0;

    function endAt(e) {
        if (e.target !== dropdown) return 0;
        var box = dropdown.getBoundingClientRect();
        if (dropdown.hasAttribute('data-more-above') && e.clientY < box.top + K7._menuEdge) return -1;
        if (dropdown.hasAttribute('data-more-below') && e.clientY > box.bottom - K7._menuEdge) return 1;
        return 0;
    }

    function step() {
        frame = 0;
        if (!direction || !dropdown.isConnected) return;
        var before = dropdown.scrollTop;
        dropdown.scrollTop = before + direction * 5;
        if (dropdown.scrollTop === before) direction = 0;
        else frame = requestAnimationFrame(step);
    }

    dropdown.addEventListener('scroll', function () {
        K7._markMenuEnds(dropdown);
        K7._placeMenuPanel(dropdown.querySelector('.k7-menu-panel'));
    }, { passive: true });
    dropdown.addEventListener('pointermove', function (e) {
        direction = e.pointerType === 'mouse' ? endAt(e) : 0;
        if (direction && !frame) frame = requestAnimationFrame(step);
    }, { passive: true });
    dropdown.addEventListener('pointerleave', function () { direction = 0; }, { passive: true });
    dropdown.addEventListener('click', function (e) {
        var end = endAt(e);
        if (end) dropdown.scrollBy({ top: end * dropdown.clientHeight * 0.7, behavior: 'smooth' });
    });
};

// A submenu beside its menu: on the right when there is room, its first line level with the line that
// opened it. The side is kept on the panel, for the style sheet (shown once placed) and the arrows.
K7._placeMenuPanel = function (panel) {
    var dropdown = panel && panel.closest ? panel.closest('.k7-menu-dropdown') : null;
    var row = panel && panel.previousElementSibling;
    if (!dropdown || !row) return;

    if (K7.isNarrowViewport()) {
        panel.style.left = '';
        panel.style.top = '';
        panel.removeAttribute('data-side');
        return;
    }

    var gap = 4, margin = 8;
    var menu = dropdown.getBoundingClientRect();
    var line = row.getBoundingClientRect();
    var width = panel.offsetWidth, height = panel.offsetHeight;
    var room = window.innerWidth - margin - menu.right - gap;
    var right = room >= width || room >= menu.left - gap - margin;
    var left = right ? menu.right + gap : menu.left - gap - width;
    left = Math.max(margin, Math.min(left, window.innerWidth - margin - width));

    var first = panel.querySelector('.k7-menu-panel-body .focusable');
    var inset = first ? first.getBoundingClientRect().top - panel.getBoundingClientRect().top + panel.scrollTop : 0;
    // A heading or stars come first: their panel starts at the line, not above it.
    var top = line.top - (inset < 16 ? inset : 0);
    top = Math.max(margin, Math.min(top, window.innerHeight - margin - height));

    var block = K7._getFixedContainingBlockOffset(panel);
    panel.style.left = Math.round(left - block.left) + 'px';
    panel.style.top = Math.round(top - block.top) + 'px';
    panel.dataset.side = right ? 'right' : 'left';
};

// A submenu opened. The focus goes to its first line, except under a mouse, which stays on its own.
K7.enterMenuPanel = function (panel, focus) {
    var dropdown = panel && panel.closest ? panel.closest('.k7-menu-dropdown') : null;
    if (!dropdown) return;
    if (K7.isNarrowViewport()) dropdown.scrollTop = 0;
    K7._placeMenuPanel(panel);
    // Some lines come later (the lists of the account): the panel must still fit the screen.
    if (window.ResizeObserver && !panel._k7SizeFollowed) {
        panel._k7SizeFollowed = true;
        new ResizeObserver(function () {
            if (panel.isConnected) K7._placeMenuPanel(panel);
        }).observe(panel);
    }
    if (!focus && !K7.isNarrowViewport()) return;
    var first = panel.querySelector('.k7-menu-panel-body .focusable:not([disabled])')
        || panel.querySelector('.k7-menu-back');
    if (first) first.focus({ preventScroll: true });
};

K7.leaveMenuPanel = function (row) {
    if (row && row.isConnected) row.focus();
};

// Some entries come after the menu is shown (sharing, reports): it is placed again when it
// grows, or its end would leave the screen.
K7._followMenuSize = function (root, dropdown) {
    if (!window.ResizeObserver || !dropdown) return;
    if (dropdown._k7SizeObserver) dropdown._k7SizeObserver.disconnect();

    var content = dropdown.scrollHeight;
    var observer = new ResizeObserver(function () {
        if (!dropdown.isConnected || !dropdown.classList.contains('k7-menu-dropdown--open')) {
            observer.disconnect();
            return;
        }
        if (dropdown.scrollHeight !== content) {
            content = dropdown.scrollHeight;
            // Measured without its height limit, the menu would go back to its top.
            var scrolled = dropdown.scrollTop;
            if (!K7.isNarrowViewport()) K7.positionDropdown(root, dropdown);
            dropdown.scrollTop = scrolled;
            K7._placeMenuPanel(dropdown.querySelector('.k7-menu-panel'));
        }
        K7._markMenuEnds(dropdown);
    });
    dropdown._k7SizeObserver = observer;
    observer.observe(dropdown);
};

K7.suppressEnterUntilKeyUp = function (callback) {
    K7._suppressEnterUntilKeyUp = true;
    K7._swallowNextEnterClick = true;
    if (typeof callback === 'function') {
        K7._enterSuppressCallbacks.push(callback);
    }
    // Pointer-driven ActivateAsync (Explore category cards, MediaCard) sets the
    // swallow flag after the capture-phase click listener has already run, so it
    // would otherwise stick and block the next real click (e.g. Explore "Browse all").
    // Do not clear _suppressEnterUntilKeyUp here: keyboard long-press still holds
    // Enter and relies on keyup to clear it.
    setTimeout(function () {
        if (window.K7) K7._swallowNextEnterClick = false;
    }, 50);
};

// Update the URL hash without involving Blazor navigation (so a mouse click
// on a focused episode link is not cancelled by NavigateTo).
K7.replaceUrlHash = function (hash) {
    if (!hash) return;
    var normalized = hash.charAt(0) === '#' ? hash : '#' + hash;
    if (window.location.hash === normalized) return;
    // The state carries the place in the history: Back needs it to find the page again.
    history.replaceState(history.state, '', window.location.pathname + window.location.search + normalized);
};

// Capture-phase: stamp #ep-N on the season URL before the browser follows an
// episode link. Touch often skips focusin, so Back would otherwise remount the
// season list at scrollTop 0.
document.addEventListener('click', function (e) {
    if (e.defaultPrevented) return;
    if (e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    var el = e.target && e.target.closest && e.target.closest('[data-episode-anchor]');
    if (!el) return;
    var hash = el.getAttribute('data-episode-anchor');
    if (hash) K7.replaceUrlHash(hash);
}, true);

K7._isTvUi = function () {
    return document.documentElement.classList.contains('platform-tv')
        || window.__k7TvNativeRemote === true;
};

K7._isTvToolbarOverlay = function (fromEl) {
    if (!fromEl || !fromEl.closest) return false;
    return !!(fromEl.closest('.library-browse-filters')
        || fromEl.closest('.library-toolbar-sort')
        || fromEl.closest('.library-toolbar-selects')
        || fromEl.closest('.browse-view-toolbar'));
};

K7._positionBelowAnchor = function (dropdown, anchorRect, ddRect, cbOffset, vw, vh, gap) {
    gap = gap || 4;
    var margin = 16;
    dropdown.style.transform = 'none';
    dropdown.style.zIndex = '100014';
    dropdown.style.top = (anchorRect.bottom + gap - cbOffset.top) + 'px';
    dropdown.style.bottom = '';
    dropdown.style.right = '';
    dropdown.style.maxHeight = Math.max(160, vh - anchorRect.bottom - gap - margin) + 'px';
    dropdown.style.overflowY = 'auto';

    var width = ddRect.width || anchorRect.width || 280;
    var left = anchorRect.left;
    if (left + width > vw - margin) {
        left = Math.max(margin, vw - width - margin);
    }
    if (left < margin) {
        left = margin;
    }
    dropdown.style.left = (left - cbOffset.left) + 'px';
};

K7.revealDropdown = function (dropdown) {
    if (!dropdown || !dropdown.classList) return;
    if (K7.isNarrowViewport()) {
        K7._resetMenuInlineLayout(dropdown);
        if (dropdown.parentElement === document.body)
            dropdown.classList.add('k7-menu-dropdown--teleported');
    }
    dropdown.classList.add('k7-menu-dropdown--placed');
    K7._markMenuEnds(dropdown);
};

K7.positionDropdownDeferred = function (root, dropdown) {
    if (!dropdown) return;
    dropdown.classList.remove('k7-menu-dropdown--placed');
    var reveal = function () {
        K7.revealDropdown(dropdown);
    };

    // Mobile bottom sheet is CSS-positioned. Reveal on the same turn.
    if (K7.isNarrowViewport()) {
        K7._resetMenuInlineLayout(dropdown);
        reveal();
        return;
    }

    try {
        K7.positionDropdown(root, dropdown);
        requestAnimationFrame(function () {
            try {
                K7.positionDropdown(root, dropdown);
            } finally {
                reveal();
            }
        });
    } catch (e) {
        reveal();
    }
    setTimeout(reveal, 80);
};

K7._resolveMenuAnchor = function (root) {
    if (!root) return root;
    var mediaCard = root.closest('.media-card');
    if (mediaCard) {
        var cardContainer = mediaCard.querySelector('.media-card-container')
            || mediaCard.querySelector('[data-longpress]');
        if (cardContainer) return cardContainer;
    }
    var episodeRow = root.closest('.episode-row');
    if (episodeRow) return episodeRow;
    var activatorEl = root.querySelector('.k7-menu-activator');
    return (activatorEl && activatorEl.firstElementChild) || root;
};

K7._getFixedContainingBlockOffset = function (el) {
    var parent = el.parentElement;
    while (parent && parent !== document.documentElement) {
        var style = getComputedStyle(parent);
        if (style.transform !== 'none' || style.filter !== 'none' ||
            style.backdropFilter !== 'none' || style.willChange === 'transform') {
            var rect = parent.getBoundingClientRect();
            return { left: rect.left, top: rect.top };
        }
        parent = parent.parentElement;
    }
    return { left: 0, top: 0 };
};

K7.resetDropdown = function (root) {
    if (!root) return;
    root.classList.remove('k7-menu--open', 'k7-menu--upward');
    var dropdown = root.querySelector && root.querySelector('.k7-menu-dropdown');
    if (dropdown) dropdown.classList.remove('k7-menu-dropdown--placed');
};

K7._teleportMenuElement = function (el, root) {
    if (!el) return;
    if (!el._k7MenuAnchor) {
        el._k7MenuAnchor = document.createComment('k7-menu-portal');
        root.appendChild(el._k7MenuAnchor);
    }
    if (el.parentElement !== document.body) {
        document.body.appendChild(el);
    }
    el.classList.add('k7-menu-portal');
};

K7._restoreMenuElement = function (el, root) {
    if (!el || !el.classList) return;
    if (el._k7MenuAnchor && root && root.isConnected && el._k7MenuAnchor.parentNode === root) {
        root.insertBefore(el, el._k7MenuAnchor);
    } else if (el._k7MenuAnchor && el._k7MenuAnchor.parentNode) {
        el._k7MenuAnchor.remove();
        el._k7MenuAnchor = null;
    } else if (el.parentElement === document.body) {
        // Blazor loses track of reparented nodes; drop body orphans.
        el.remove();
        return;
    }
    el.classList.remove('k7-menu-portal', 'k7-menu-dropdown--teleported');
};

K7._pruneOrphanedMenuBackdrops = function () {
    if (document.querySelector('.k7-menu-dropdown--open')) return;
    var orphans = document.body.querySelectorAll('.k7-menu-portal.k7-backdrop');
    for (var i = 0; i < orphans.length; i++) {
        orphans[i].remove();
    }
    var menus = document.querySelectorAll('.k7-menu');
    for (var m = 0; m < menus.length; m++) {
        K7._releaseMobileOverlayLock(menus[m]);
    }
};

K7._releaseMobileOverlayLock = function (owner) {
    if (owner && owner._k7MobileLockAcquired) {
        K7.releaseBackgroundInteractionLock();
        owner._k7MobileLockAcquired = false;
    }
};

K7._acquireMobileOverlayLock = function (owner) {
    if (!K7.isNarrowViewport() || !owner || owner._k7MobileLockAcquired) return;
    K7.acquireBackgroundInteractionLock();
    owner._k7MobileLockAcquired = true;
};

K7.releaseMobileOverlayLock = function (owner) {
    K7._releaseMobileOverlayLock(owner);
};

K7._hasFixedContainingBlockAncestor = function (el) {
    var parent = el.parentElement;
    while (parent && parent !== document.body) {
        var style = getComputedStyle(parent);
        if (style.transform !== 'none' || style.filter !== 'none' ||
            style.backdropFilter !== 'none' || style.willChange === 'transform') {
            return true;
        }
        if (style.overflow === 'hidden' || style.overflowX === 'hidden' || style.overflowY === 'hidden') {
            if (parent.classList.contains('carousel-viewport') || parent.closest('.carousel-viewport')) {
                return true;
            }
        }
        // Page-level z-index stacking contexts trap fixed dropdowns under later siblings
        // (e.g. movie hero vs cast carousel). Skip dialog/modal layers (z >= 500).
        if (style.position !== 'static' && style.zIndex !== 'auto') {
            var z = parseInt(style.zIndex, 10);
            if (!isNaN(z) && z > 0 && z < 500) {
                return true;
            }
        }
        parent = parent.parentElement;
    }
    return false;
};

K7._needsMenuPortal = function (root) {
    if (!root) return false;
    if (root.closest('.fullscreen-player')) {
        return false;
    }
    if (root.closest('.k7-dialog-backdrop')) {
        return false;
    }
    if (K7.isNarrowViewport()) {
        return true;
    }
    return K7._hasFixedContainingBlockAncestor(root);
};

K7.attachMobileMenu = function (root, dropdown, backdrop) {
    if (!root || !dropdown) return;

    var positionAnchor = K7._menuPositionAnchor;
    var inMediaCard = !!root.closest('.media-card')
        || !!(positionAnchor && positionAnchor.closest && positionAnchor.closest('.media-card'));
    var forcePortal = !!positionAnchor;
    if (!inMediaCard && !forcePortal && !K7._needsMenuPortal(root)) {
        if (dropdown.classList.contains('k7-menu-portal')) {
            K7._restoreMenuElement(dropdown, root);
            K7._restoreMenuElement(backdrop, root);
        }
        K7._releaseMobileOverlayLock(root);
        dropdown.classList.remove('k7-menu-dropdown--video-player');
        if (backdrop) backdrop.classList.remove('k7-backdrop--video-player');
        if (dropdown) dropdown.classList.remove('k7-menu-dropdown--teleported');
        return;
    }

    K7._teleportMenuElement(dropdown, root);
    if (backdrop) K7._teleportMenuElement(backdrop, root);
    if (K7.isNarrowViewport()) {
        dropdown.classList.add('k7-menu-dropdown--teleported');
        K7._acquireMobileOverlayLock(root);
    } else {
        dropdown.classList.remove('k7-menu-dropdown--teleported');
        K7._releaseMobileOverlayLock(root);
    }
    if (root.closest('.video-controls-overlay')) {
        dropdown.classList.add('k7-menu-dropdown--video-player');
        if (backdrop) backdrop.classList.add('k7-backdrop--video-player');
    }
};

K7.positionPlaybackSettingsDetail = function (stack, detail) {
    if (!stack || !detail) return;
    stack._k7Detail = detail;

    detail.style.top = '';
    detail.style.maxHeight = '';
    detail.style.overflowY = '';
    if (K7.isNarrowViewport()) return;

    var pad = 8;
    var vh = window.innerHeight;
    var stackRect = stack.getBoundingClientRect();
    var detailRect = detail.getBoundingClientRect();

    var top = detailRect.top;
    var height = detailRect.height;
    var maxAvailable = vh - pad * 2;

    if (height > maxAvailable) {
        detail.style.maxHeight = maxAvailable + 'px';
        detail.style.overflowY = 'auto';
        height = maxAvailable;
    }

    var bottom = top + height;
    if (bottom > vh - pad) {
        top = Math.max(pad, vh - pad - height);
    }

    if (top < pad) {
        top = pad;
        detail.style.maxHeight = maxAvailable + 'px';
        detail.style.overflowY = 'auto';
    }

    detail.style.top = Math.round(top - stackRect.top) + 'px';
};

// The way out of a menu is a picture of it that fades (or slides down on a phone). The menu itself is
// gone at once: it moves back in the page and loses its lines, which must not be seen.
K7._leaveMenuPicture = function (dropdown, backdrop) {
    // Read before anything changes: a menu that never showed leaves nothing.
    var shown = getComputedStyle(dropdown);
    if (shown.visibility === 'hidden' || shown.opacity === '0') return;

    var narrow = K7.isNarrowViewport();
    var fade = [{ opacity: 1 }, { opacity: 0 }];
    var leave = function (el, frames, duration) {
        var picture = el.cloneNode(true);
        picture.removeAttribute('data-sn-layer');
        picture.removeAttribute('data-sn-layer-uid');
        picture.removeAttribute('role');
        picture.setAttribute('aria-hidden', 'true');
        picture.inert = true;
        picture.classList.remove('k7-menu-dropdown--open', 'k7-menu-portal');
        [picture].concat(Array.from(picture.querySelectorAll('*'))).forEach(function (node) {
            node.classList.remove('focusable');
            // Blazor finds an element by this mark: on the picture, it would take one for the other.
            Array.from(node.attributes).forEach(function (mark) {
                if (mark.name.indexOf('_bl_') === 0) node.removeAttribute(mark.name);
            });
        });
        picture.style.visibility = 'visible';
        picture.style.opacity = '1';
        picture.style.transform = 'none';
        picture.style.transition = 'none';
        picture.style.pointerEvents = 'none';
        picture.style.zIndex = getComputedStyle(el).zIndex;
        el.parentNode.insertBefore(picture, el.nextSibling);
        picture.scrollTop = el.scrollTop;
        var remove = function () { picture.remove(); };
        picture.animate(frames, { duration: duration, easing: 'ease-out', fill: 'forwards' });
        setTimeout(remove, duration);
    };
    if (narrow) {
        if (backdrop && backdrop.isConnected) leave(backdrop, fade, 200);
        leave(dropdown, [{ transform: 'none' }, { transform: 'translateY(calc(100% + 6rem))' }], 220);
    } else {
        leave(dropdown, fade, 120);
    }
};

// K7Menu close, in one interop call.
K7.closeMenuDropdown = function (root, dropdown, backdrop) {
    K7.clearMenuPositionAnchor();
    if (dropdown && dropdown.isConnected) {
        if (!K7._isTvUi()) K7._leaveMenuPicture(dropdown, backdrop);
        dropdown.style.transition = 'none';
        setTimeout(function () { dropdown.style.transition = ''; }, 200);
    }
    K7.resetDropdown(root);
    K7.detachMobileMenu(root, dropdown, backdrop);
};

K7.detachMobileMenu = function (root, dropdown, backdrop) {
    if (root) K7._releaseMobileOverlayLock(root);
    if (dropdown && dropdown.classList) {
        K7._restoreMenuElement(dropdown, root);
        dropdown.classList.remove(
            'k7-menu-dropdown--video-player',
            'k7-menu-dropdown--teleported',
            'k7-menu-dropdown--open',
            'k7-menu-dropdown--placed');
    }
    if (backdrop && backdrop.classList) {
        K7._restoreMenuElement(backdrop, root);
        if (backdrop.isConnected && backdrop.parentElement === document.body) {
            backdrop.remove();
        }
        backdrop.classList.remove('k7-backdrop--video-player');
    }
    K7._pruneOrphanedMenuBackdrops();
};

K7.attachSelectPortal = function (root, dropdown, backdrop) {
    if (!root || !dropdown) return;
    K7._teleportMenuElement(dropdown, root);
    if (backdrop) {
        K7._teleportMenuElement(backdrop, root);
        backdrop.classList.add('k7-backdrop--teleported');
    }
    dropdown.classList.add('k7-select-dropdown--teleported');
    dropdown._k7SelectRoot = root;
    K7._acquireMobileOverlayLock(root);
};

K7.detachSelectPortal = function (root, dropdown, backdrop) {
    if (!root) return;
    K7._releaseMobileOverlayLock(root);
    K7._restoreMenuElement(dropdown, root);
    if (backdrop) {
        K7._restoreMenuElement(backdrop, root);
        backdrop.classList.remove('k7-backdrop--teleported');
    }
    if (dropdown) dropdown.classList.remove('k7-select-dropdown--teleported', 'k7-select-dropdown--placed');
};

K7.positionSelectDropdown = function (button, dropdown) {
    if (!button || !dropdown) return;
    dropdown._k7SelectButton = button;

    var reveal = function () {
        dropdown.classList.add('k7-select-dropdown--placed');
    };

    // On mobile, CSS bottom sheet handles positioning after teleport.
    if (K7.isNarrowViewport()) {
        K7._resetMenuInlineLayout(dropdown);
        reveal();
        return;
    }

    var rect = button.getBoundingClientRect();
    var gap = 4;
    var cbOffset = K7._getFixedContainingBlockOffset(dropdown);

    dropdown.style.position = 'fixed';
    dropdown.style.top = '';
    dropdown.style.bottom = '';
    dropdown.style.left = '';
    dropdown.style.right = '';
    dropdown.style.maxHeight = 'min(280px, calc(100vh - 80px))';
    dropdown.style.overflowY = 'auto';

    dropdown.style.visibility = 'hidden';
    dropdown.style.opacity = '0';
    dropdown.style.display = 'block';
    dropdown.style.width = 'max-content';
    dropdown.style.minWidth = rect.width + 'px';
    dropdown.style.maxWidth = (window.innerWidth - 16) + 'px';
    var ddRect = dropdown.getBoundingClientRect();
    dropdown.style.display = '';
    dropdown.style.visibility = '';
    dropdown.style.opacity = '';

    var vh = window.innerHeight;
    var vw = window.innerWidth;

    if (K7._isTvUi() && K7._isTvToolbarOverlay(button)) {
        K7._positionBelowAnchor(dropdown, rect, ddRect, cbOffset, vw, vh, gap);
        reveal();
        return;
    }

    var spaceBelow = vh - rect.bottom - gap;
    var spaceAbove = rect.top - gap;
    var placeAbove = spaceBelow < ddRect.height && spaceAbove > spaceBelow;

    if (placeAbove) {
        dropdown.style.bottom = (vh - rect.top + gap - cbOffset.top) + 'px';
        dropdown.style.top = '';
    } else {
        dropdown.style.top = (rect.bottom + gap - cbOffset.top) + 'px';
        dropdown.style.bottom = '';
    }

    var width = Math.min(Math.max(rect.width, ddRect.width), vw - 16);
    var left = rect.left;
    if (left + width > vw - 8) {
        left = vw - width - 8;
    }
    if (left < 8) left = 8;
    dropdown.style.left = (left - cbOffset.left) + 'px';
    dropdown.style.width = width + 'px';
    dropdown.style.minWidth = rect.width + 'px';
    reveal();
};

K7.TvDetailScroll = (function () {
    var _instances = new WeakMap();

    // Scroll position that puts what follows the hero at the top of the view. The hero can
    // have margins (banner style of media pages): its height alone would leave its edge in view.
    function belowOffset(root, main) {
        if (!root || !main) return 0;
        var marginBottom = parseFloat(getComputedStyle(main).marginBottom) || 0;
        return Math.max(0, Math.round(
            main.getBoundingClientRect().bottom - root.getBoundingClientRect().top + root.scrollTop + marginBottom));
    }

    function getZone(root, name) {
        return root.querySelector('[data-tv-scroll-zone="' + name + '"]');
    }

    // MAUI WebView can pass a serialized ElementReference that did not map to a node.
    function isElement(el) {
        return !!(el && typeof el.addEventListener === 'function');
    }

    function createHandlers(inst) {
        // The smooth scroll between hero and below content is still running while focus moves
        // (the focus handlers run a few milliseconds after the key). pendingTop is where it is
        // heading: the handlers that pin the view (snap to below, clamp to the hero) leave it
        // alone until it lands, otherwise the animation starts and is cut by a jump.
        function clearPending() {
            inst.pendingTop = null;
            clearTimeout(inst.pendingTimer);
        }

        function smoothTo(top) {
            var max = Math.max(0, inst.root.scrollHeight - inst.root.clientHeight);
            top = Math.max(0, Math.min(top, max));
            // The key, the focus it moves and the focus listener all ask for the same place. Each
            // call would start the easing again from a standstill, in jolts.
            if (inst.pendingTop === top) return;
            clearPending();
            if (Math.abs(inst.root.scrollTop - top) > 1) {
                inst.pendingTop = top;
                // Safety net for a scroll that never lands (interrupted, no scrollend event).
                inst.pendingTimer = setTimeout(clearPending, 1000);
            }
            inst.root.scrollTo({ top: top, behavior: 'smooth' });
        }

        function onScroll() {
            if (inst.pendingTop !== null && Math.abs(inst.root.scrollTop - inst.pendingTop) <= 1) clearPending();
        }

        function scrollToMain(instant) {
            inst.showingBelow = false;
            if (instant) {
                clearPending();
                inst.root.scrollTo({ top: 0, behavior: 'instant' });
            } else {
                smoothTo(0);
            }
        }

        function scrollToBelow() {
            var main = getZone(inst.root, 'main');
            var below = getZone(inst.root, 'below');
            if (!main || !below) return;
            inst.showingBelow = true;
            smoothTo(belowOffset(inst.root, main));
        }

        function clampMainView() {
            // Already on its way back to the hero: let the animation finish.
            if (inst.pendingTop === 0) return;
            if (!inst.showingBelow && inst.root.scrollTop !== 0) {
                inst.root.scrollTop = 0;
            }
        }

        function isInZone(el, zoneName) {
            if (!el || !el.closest) return false;
            var zone = getZone(inst.root, zoneName);
            return !!(zone && zone.contains(el));
        }

        function isInZoneCarousel(el, zoneName) {
            return isInZone(el, zoneName) && !!el.closest('[data-carousel]');
        }

        // The first item of the first block, a carousel or a list, whichever comes first on the page.
        // The buttons in the heading of that block are one step up from its first item.
        function firstInBelow(below) {
            function isShown(el) {
                return el.offsetWidth > 0 || el.offsetHeight > 0;
            }
            var first = Array.from(below.querySelectorAll('.focusable')).find(isShown);
            if (!first) return null;
            var block = first.closest('section, [data-carousel]');
            if (!block || !below.contains(block)) return first;
            var items = block.querySelectorAll(
                '[data-carousel-item]:not([data-carousel-loop-back]) .focusable, .media-list-row.focusable');
            return Array.from(items).find(isShown) || first;
        }

        function onFocusIn(e) {
            if (!inst.root.contains(e.target)) return;
            if (window.K7 && window.K7.isKeyboardNavMode && !window.K7.isKeyboardNavMode()) return;
            // Return to hero only when focusing the hero controls row.
            if (isInZone(e.target, 'actions')) {
                scrollToMain(false);
            } else if (isInZone(e.target, 'below')) {
                if (!inst.showingBelow) {
                    scrollToBelow();
                } else if (inst.pendingTop === null) {
                    // Keep the below snap if a prior scroll nudge revealed the hero. Not while
                    // the scroll to below is still animating: it is on its way there.
                    var main = getZone(inst.root, 'main');
                    var belowTop = belowOffset(inst.root, main);
                    if (main && inst.root.scrollTop < belowTop - 8) {
                        inst.root.scrollTop = belowTop;
                    }
                }
            } else if (isInZoneCarousel(e.target, 'episodes') || isInZoneCarousel(e.target, 'seasons')) {
                // Keep the last hero tile so ArrowUp from casting restores the same episode.
                inst.lastHeroFocus = e.target;
                if (inst.showingBelow) {
                    // Focus returned to episodes/seasons while the view still shows casting.
                    scrollToMain(false);
                } else {
                    clampMainView();
                }
            }
        }

        // A list stands at the top of the view with its heading, like a carousel, and only moves on
        // for a line that would not fit under it.
        function showListRow(el) {
            var main = getZone(inst.root, 'main');
            var block = el.closest('section') || el;
            if (!main || inst.pendingTop === 0) return;
            var margin = 24;
            var origin = inst.root.scrollTop - inst.root.getBoundingClientRect().top;
            var top = Math.max(belowOffset(inst.root, main), block.getBoundingClientRect().top + origin - margin);
            var bottom = el.getBoundingClientRect().bottom + origin + margin;
            smoothTo(Math.round(Math.max(top, bottom - inst.root.clientHeight)));
        }

        inst.showListRow = showListRow;
        inst.onScroll = onScroll;
        inst.clearPending = clearPending;
        inst.scrollToMain = scrollToMain;
        inst.scrollToBelow = scrollToBelow;
        inst.clampMainView = clampMainView;
        inst.onFocusIn = onFocusIn;
        inst.handleVerticalNav = function (key, el) {
            if (!el || !inst.root.contains(el)) return false;

            if (!getZone(inst.root, 'below')) return false;

            function focusFirstInBelow() {
                var below = getZone(inst.root, 'below');
                var target = below && firstInBelow(below);
                if (!target) return false;
                target.focus({ preventScroll: true });
                return document.activeElement === target || target.contains(document.activeElement);
            }

            if (key === 'ArrowDown') {
                if (isInZoneCarousel(el, 'episodes') || isInZoneCarousel(el, 'seasons')) {
                    inst.lastHeroFocus = el;
                    scrollToBelow();
                    // Defer focus so this keydown finishes while focus is still on the
                    // episodes carousel (sync focus+preventDefault raced with Embla nav).
                    setTimeout(function () {
                        if (!inst.showingBelow) return;
                        focusFirstInBelow();
                    }, 0);
                    return true;
                }
                if (isInZone(el, 'actions') && !getZone(inst.root, 'seasons') && !getZone(inst.root, 'episodes')) {
                    scrollToBelow();
                    setTimeout(function () {
                        if (!inst.showingBelow) return;
                        focusFirstInBelow();
                    }, 0);
                    return true;
                }
                return false;
            }

            if (key === 'ArrowUp' && isInZone(el, 'below')) {
                // If nothing in the below zone sits above the focused card, leave toward
                // the hero carousel (seasons/episodes), then actions, then back. Otherwise
                // spatial nav would pick the top navbar because hero controls are off-screen.
                var below = getZone(inst.root, 'below');
                var currentRect = el.getBoundingClientRect();
                var candidates = below ? below.querySelectorAll('.focusable') : [];
                var hasAboveInBelow = false;
                for (var i = 0; i < candidates.length; i++) {
                    var cand = candidates[i];
                    if (cand === el || el.contains(cand) || cand.contains(el)) continue;
                    if (cand.offsetWidth <= 0 && cand.offsetHeight <= 0) continue;
                    var r = cand.getBoundingClientRect();
                    // The way back to the start of a carousel waits there, invisible.
                    if (r.bottom < currentRect.top + 8 && getComputedStyle(cand).visibility !== 'hidden') {
                        hasAboveInBelow = true;
                        break;
                    }
                }
                if (hasAboveInBelow) return false;

                scrollToMain(false);
                var target = null;
                if (inst.lastHeroFocus && inst.lastHeroFocus.isConnected
                    && inst.root.contains(inst.lastHeroFocus)) {
                    target = inst.lastHeroFocus;
                }
                // TV detail pages keep seasons/episodes on the hero between casting and
                // actions/synopsis; prefer those so ArrowUp from casting does not skip them.
                if (!target) {
                    var heroCarousel = getZone(inst.root, 'seasons') || getZone(inst.root, 'episodes');
                    if (heroCarousel) {
                        target = heroCarousel.querySelector('.focusable');
                    }
                }
                if (!target) {
                    var actions = getZone(inst.root, 'actions');
                    if (actions) {
                        target = actions.matches('.focusable') ? actions : actions.querySelector('.focusable');
                    }
                }
                if (!target) {
                    var main = getZone(inst.root, 'main');
                    target = main && main.querySelector('.k7-back-btn.focusable, .k7-back-btn .focusable, .focusable');
                }
                if (target) {
                    target.focus({ preventScroll: true });
                    return true;
                }
            }

            return false;
        };
    }

    return {
        belowOffset: belowOffset,
        init: function (root) {
            if (!isElement(root)) return false;
            K7.TvDetailScroll.dispose(root);
            var inst = { root: root, showingBelow: false, lastHeroFocus: null, onFocusIn: null, pendingTop: null, pendingTimer: 0 };
            createHandlers(inst);
            root.scrollTop = 0;
            root.addEventListener('focusin', inst.onFocusIn, true);
            root.addEventListener('scroll', inst.onScroll, { passive: true });
            root.addEventListener('scrollend', inst.clearPending);
            _instances.set(root, inst);
            return true;
        },
        dispose: function (root) {
            if (!isElement(root)) return;
            var inst = _instances.get(root);
            if (!inst) return;
            if (inst.onFocusIn) {
                inst.root.removeEventListener('focusin', inst.onFocusIn, true);
            }
            inst.root.removeEventListener('scroll', inst.onScroll);
            inst.root.removeEventListener('scrollend', inst.clearPending);
            inst.clearPending();
            _instances.delete(root);
        },
        sync: function (root) {
            if (!isElement(root)) return;
            var inst = _instances.get(root);
            if (!inst || inst.showingBelow) return;
            // Do not yank scroll back to the hero while the user is on mouse/touch.
            if (window.K7 && window.K7.isKeyboardNavMode && !window.K7.isKeyboardNavMode()) return;
            // A render landing while the view animates back to the hero must not cut it.
            if (inst.pendingTop === 0) return;
            inst.root.scrollTop = 0;
        },
        // Where a running hero <-> below scroll is heading, null when the view is at rest.
        pendingTop: function (root) {
            var inst = isElement(root) ? _instances.get(root) : null;
            return inst ? inst.pendingTop : null;
        },
        hasInstance: function (root) {
            return isElement(root) && _instances.has(root);
        },
        getLastHeroFocus: function (root) {
            var inst = root ? _instances.get(root) : null;
            var el = inst && inst.lastHeroFocus;
            return (el && el.isConnected && inst.root.contains(el)) ? el : null;
        },
        scrollToMain: function (root, instant) {
            var inst = root ? _instances.get(root) : null;
            if (inst) inst.scrollToMain(!!instant);
        },
        showListRow: function (root, el) {
            var inst = isElement(root) ? _instances.get(root) : null;
            if (inst) inst.showListRow(el);
        },
        // Coming back to a page left from below the hero: no animation, and nothing pins the hero.
        restoreBelow: function (root, top) {
            var inst = isElement(root) ? _instances.get(root) : null;
            if (!inst) return;
            inst.clearPending();
            inst.showingBelow = true;
            inst.root.scrollTop = top;
        },
        clampMainView: function (el) {
            if (window.K7 && window.K7.isKeyboardNavMode && !window.K7.isKeyboardNavMode()) return;
            var root = el && el.closest('[data-tv-scroll]');
            var inst = root && _instances.get(root);
            if (inst) inst.clampMainView();
        },
        handleVerticalNav: function (key, el) {
            var root = el && el.closest('[data-tv-scroll]');
            var inst = root && _instances.get(root);
            return !!(inst && inst.handleVerticalNav(key, el));
        }
    };
})();

K7.SeasonTv = K7.TvDetailScroll;

K7.scrollToElement = function (id) {
    var el = document.getElementById(id);
    if (el) el.scrollIntoView({ behavior: 'smooth', block: 'center' });
};

K7.scrollToPage = function (page) {
    if (!page) return;
    var still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    page.scrollIntoView({ behavior: still ? 'auto' : 'smooth', block: 'start' });
};

K7.scrollToTop = function (element) {
    if (element) element.scrollTop = 0;
};

// The same title can sit in several rows of a hub page, with the same card id in each: the card
// the page was left from wins over the first one of the document.
K7.findCard = function (id) {
    var page = document.querySelector('.feed-hub-page--active');
    var left = page && page.__k7LeftFrom;
    var host = left && left.isConnected && page.contains(left) ? left.closest('[id="' + CSS.escape(id) + '"]') : null;
    return host || document.getElementById(id);
};

K7.focusById = function (id, preventScroll) {
    var el = K7.findCard(id);
    if (!el) return false;
    if (el.closest && (el.closest('[inert]') || el.closest('.feed-hub-page:not(.feed-hub-page--active)')))
        return false;
    // A line of a list is what gets the focus, not the stars in it.
    var target = el.classList.contains('focusable') ? el : el.querySelector('.focusable') || el;
    target.focus({ preventScroll: !!preventScroll });
    return true;
};

// Hub pages whose cards carry no element id (discover): the link of the last focused card is
// kept on the page itself, which stays mounted while a title is open, and focused again when
// the page comes back.
document.addEventListener('focusin', function (e) {
    var link = e.target && e.target.closest && e.target.closest('a.media-card-link[href]');
    if (!link) return;
    var page = link.closest('.feed-hub-page--active');
    if (page) page.setAttribute('data-last-card-href', link.getAttribute('href'));
}, true);

K7.restoreHubCardFocus = function () {
    var page = document.querySelector('.feed-hub-page--active');
    var left = page && page.__k7LeftFrom;
    var link = left && left.isConnected && page.contains(left) ? left : null;
    var href = page && page.getAttribute('data-last-card-href');
    if (!link && !href) return false;
    var links = link ? [] : page.querySelectorAll('a.media-card-link[href]');
    for (var i = 0; i < links.length; i++) {
        if (links[i].getAttribute('href') === href) { link = links[i]; break; }
    }
    if (!link) return false;
    var carousel = link.closest('[data-carousel]');
    var item = link.closest('[data-carousel-item]');
    if (carousel && carousel.__embla && item && item.parentElement) {
        var items = item.parentElement.querySelectorAll('[data-carousel-item]:not([data-carousel-loop-back])');
        for (var j = 0; j < items.length; j++) {
            if (items[j] === item) { carousel.__embla.scrollTo(j, true); break; }
        }
    }
    (item ? (carousel || item) : link).scrollIntoView({ block: 'nearest', behavior: 'instant' });
    var focusLink = function () {
        if (window.SpatialNav && window.SpatialNav.focusElement) window.SpatialNav.focusElement(link);
        else link.focus({ preventScroll: true });
    };
    focusLink();
    // The page focus that follows a back navigation can land a moment later on the first
    // control of the page: take the card back once, unless focus already went to a card.
    setTimeout(function () {
        var active = document.activeElement;
        if (active === link || !link.isConnected || !page.classList.contains('feed-hub-page--active')) return;
        if (active && active.closest && active.closest('.media-card, [data-carousel-item]')) return;
        focusLink();
    }, 300);
    return document.activeElement === link;
};

K7.isAppNavFocused = function () {
    var el = document.activeElement;
    return !!(el && el.closest && el.closest('.app-nav'));
};

K7.RatingStars = {
    _instances: new WeakMap(),
    init: function (el, dotNetRef) {
        if (!el || typeof el.addEventListener !== 'function') return;
        var handlers = {
            start: function () { dotNetRef.invokeMethodAsync('OnEditStart'); },
            commit: function () { dotNetRef.invokeMethodAsync('OnEditCommit'); },
            cancel: function () { dotNetRef.invokeMethodAsync('OnEditCancel'); },
            pointerDown: function (e) {
                if (e.button != null && e.button !== 0) return;
                // WebKitGTK: setPointerCapture can SIGSEGV (try/catch cannot catch native abort).
                // Blazor pointermove/up still handle drag-to-rate without capture.
                if (window.K7_LINUX_GTK) return;
                try { el.setPointerCapture(e.pointerId); } catch (ex) { }
            }
        };
        el.addEventListener('sn:editstart', handlers.start);
        el.addEventListener('sn:editcommit', handlers.commit);
        el.addEventListener('sn:editcancel', handlers.cancel);
        el.addEventListener('pointerdown', handlers.pointerDown);
        K7.RatingStars._instances.set(el, handlers);
    },
    dispose: function (el) {
        var h = K7.RatingStars._instances.get(el);
        if (h) {
            el.removeEventListener('sn:editstart', h.start);
            el.removeEventListener('sn:editcommit', h.commit);
            el.removeEventListener('sn:editcancel', h.cancel);
            el.removeEventListener('pointerdown', h.pointerDown);
            K7.RatingStars._instances.delete(el);
        }
    }
};

K7.SeekBar = {
    _instances: new WeakMap(),
    _scrub: null,
    _afterScrubCommitBusy: false,
    _commitLock: false,
    // The bar came up with a short skip: arrows go on skipping until the focus moves.
    _shownBySkip: false,
    // Synchronous interop exists in the browser (WASM) only: Blazor Server and the MAUI WebView
    // throw, and the bar would keep the hint of the previous state.
    notify: function (dotNetRef, methodName) {
        try {
            dotNetRef.invokeMethod(methodName);
        } catch (ex) {
            try { dotNetRef.invokeMethodAsync(methodName); } catch (exAsync) { }
        }
    },
    arrowsMoveCursor: function (el) {
        return !!(el && el.hasAttribute && el.hasAttribute('data-arrows-seek'));
    },
    directChild: function (el, className) {
        if (!el || !el.children) return null;
        for (var i = 0; i < el.children.length; i++) {
            var child = el.children[i];
            if (child && child.classList && child.classList.contains(className))
                return child;
        }
        return null;
    },
    removeDirectChildren: function (el, className) {
        if (!el || !el.children) return;
        for (var i = el.children.length - 1; i >= 0; i--) {
            var child = el.children[i];
            if (child && child.classList && child.classList.contains(className))
                child.remove();
        }
    },
    init: function (el, dotNetRef) {
        if (!el || typeof el.addEventListener !== 'function') return;
        // Called after each render: the hint or the preview may have changed.
        K7.SeekBar.placePreview(el);
        var existing = K7.SeekBar._instances.get(el);
        // Same node + same DotNet ref: already wired (progress re-renders call init often).
        if (existing && existing.dotNetRef === dotNetRef) {
            el._k7SeekBarDotNet = dotNetRef;
            return;
        }
        if (existing && existing.handlers) {
            el.removeEventListener('sn:editstart', existing.handlers.start);
            el.removeEventListener('sn:editcommit', existing.handlers.commit);
            el.removeEventListener('sn:editcancel', existing.handlers.cancel);
            el.removeEventListener('pointerdown', existing.handlers.pointerDown);
            K7.SeekBar._instances.delete(el);
        }
        var handlers = {
            start: function () {
                K7.SeekBar.notify(dotNetRef, 'OnEditStart');
            },
            commit: function () {
                // The music bars keep the position on the .NET side: only the video scrubs here.
                if (!el.classList.contains('seekbar-container')) {
                    dotNetRef.invokeMethodAsync('OnEditCommit');
                    return;
                }
                if (K7.SeekBar._commitLock) return;
                var scrubTime = K7.SeekBar.getScrubTime(el);
                K7.SeekBar.clearLocalScrub(el);
                K7.SeekBar._commitLock = true;
                setTimeout(function () { K7.SeekBar._commitLock = false; }, 600);
                try {
                    if (dotNetRef.invokeMethodAsync)
                        dotNetRef.invokeMethodAsync('OnEditCommitAt', scrubTime);
                    else if (dotNetRef.invokeMethod)
                        dotNetRef.invokeMethod('OnEditCommitAt', scrubTime);
                } catch (ex) { }
            },
            cancel: function () {
                K7.SeekBar.clearLocalScrub(el);
                dotNetRef.invokeMethodAsync('OnEditCancel');
            },
            // A drag goes on outside the bar, and over the cover inside a ring.
            pointerDown: function (e) {
                if (el.classList.contains('seekbar-container') || window.K7_LINUX_GTK) return;
                try { el.setPointerCapture(e.pointerId); } catch (ex) { }
            }
        };
        el.addEventListener('pointerdown', handlers.pointerDown);
        el.addEventListener('sn:editstart', handlers.start);
        el.addEventListener('sn:editcommit', handlers.commit);
        el.addEventListener('sn:editcancel', handlers.cancel);
        el._k7SeekBarDotNet = dotNetRef;
        K7.SeekBar._instances.set(el, { handlers: handlers, dotNetRef: dotNetRef });
    },
    dispose: function (el) {
        var inst = K7.SeekBar._instances.get(el);
        if (inst && inst.handlers) {
            el.removeEventListener('sn:editstart', inst.handlers.start);
            el.removeEventListener('sn:editcommit', inst.handlers.commit);
            el.removeEventListener('sn:editcancel', inst.handlers.cancel);
            el.removeEventListener('pointerdown', inst.handlers.pointerDown);
            K7.SeekBar._instances.delete(el);
        }
        K7.SeekBar.clearLocalScrub(el);
    },
    initLocalScrub: function (el) {
        if (!el) return;
        var duration = parseFloat(el.getAttribute('aria-valuemax')) || 0;
        var current = parseFloat(el.getAttribute('aria-valuenow')) || 0;
        if (!isFinite(duration) || duration < 0) duration = 0;
        if (!isFinite(current) || current < 0) current = 0;
        current = Math.min(current, duration);
        K7.SeekBar._scrub = {
            el: el,
            time: current,
            origin: current,
            duration: duration,
            repeatCount: 0,
            decayTimer: null
        };
        el.classList.add('scrubbing');
        el.setAttribute('data-scrub-time', String(current));
        var overlay = el.closest('.video-controls-overlay');
        if (overlay) {
            overlay.classList.add('seekbar-scrubbing');
            overlay.classList.remove('controls-hidden');
            overlay.classList.add('controls-visible');
        }
        // Hide Blazor live-position nodes (do not remove - Blazor owns them).
        K7.SeekBar.hideLivePositionPreviews(el);
        K7.SeekBar.ensurePreview(el);
        K7.SeekBar.applyPreview(el, current, duration);
    },
    clearLocalScrub: function (el) {
        // Always drop the scrub session. Matching on el identity failed when Blazor
        // reused/replaced the node and left _scrub dangling - every Enter then
        // re-entered commitVideoSeekBarScrubIfAny and blocked pause/stop/menu.
        var scrubEl = K7.SeekBar._scrub && K7.SeekBar._scrub.el;
        if (K7.SeekBar._scrub) {
            if (K7.SeekBar._scrub.decayTimer) clearTimeout(K7.SeekBar._scrub.decayTimer);
            K7.SeekBar._scrub = null;
        }
        var targets = [];
        if (el) targets.push(el);
        if (scrubEl && scrubEl !== el) targets.push(scrubEl);
        for (var t = 0; t < targets.length; t++) {
            var node = targets[t];
            // Disposed after Blazor removed it: the ElementReference arrives as a plain object.
            if (!node || typeof node.removeAttribute !== 'function') continue;
            node.removeAttribute('data-scrub-time');
            node.removeAttribute('data-sn-editing');
            node.classList.remove('scrubbing');
            K7.SeekBar.removeScrubPreviewChildren(node);
            K7.SeekBar.restoreLivePositionPreviews(node);
            var overlay = node.closest('.video-controls-overlay');
            if (overlay) overlay.classList.remove('seekbar-scrubbing');
        }
    },
    removeScrubPreviewChildren: function (el) {
        if (!el || !el.children) return;
        el.style.removeProperty('--seek-at');
        for (var i = el.children.length - 1; i >= 0; i--) {
            var child = el.children[i];
            if (!child || !child.classList) continue;
            // Only JS-owned scrub chrome. Never touch Blazor .thumb / .thumbnail.
            if ((child.classList.contains('thumb') || child.classList.contains('thumbnail'))
                && child.hasAttribute('data-scrub-preview'))
                child.remove();
        }
    },
    afterScrubCommit: function () {
        // Always clear edit chrome first - even if a previous call is still in its
        // 100ms busy window. Leaving data-sn-editing blocks every subsequent Enter.
        var remotePanel = document.querySelector('.remote-control-panel');
        var active = document.activeElement;
        var seekbar = (active && active.classList && active.classList.contains('seekbar-container'))
            ? active
            : null;
        if (!seekbar && remotePanel)
            seekbar = remotePanel.querySelector('.seekbar-container');
        if (!seekbar)
            seekbar = document.querySelector('.video-controls-overlay .seekbar-container');

        if (seekbar) {
            seekbar.removeAttribute('data-sn-editing');
            K7.SeekBar.clearLocalScrub(seekbar);
        } else {
            K7.SeekBar.clearLocalScrub(null);
        }
        document.querySelectorAll('.seekbar-container[data-sn-editing], .seekbar-container[data-scrub-time]').forEach(function (el) {
            el.removeAttribute('data-sn-editing');
            el.removeAttribute('data-scrub-time');
            el.classList.remove('scrubbing');
            K7.SeekBar.removeScrubPreviewChildren(el);
        });

        if (window.K7) {
            K7._suppressEnterUntilKeyUp = false;
            K7._swallowNextEnterClick = false;
        }
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);

        // Remote telecommande: stay on the seekbar (non-edit). Do not jump to header
        // close / play - .focusable matches the X button first in document order.
        if (remotePanel) {
            if (window.SpatialNavigation) {
                try { SpatialNavigation.resume(); } catch (exR) { }
                try { SpatialNavigation.makeFocusable(); } catch (exM) { }
            }
            var remoteSeek = seekbar && remotePanel.contains(seekbar)
                ? seekbar
                : remotePanel.querySelector('.seekbar-container');
            if (remoteSeek) {
                try { remoteSeek.focus({ preventScroll: true }); } catch (exF) { }
            }
            return;
        }

        if (K7.SeekBar._afterScrubCommitBusy) {
            if (window.SpatialNavigation) SpatialNavigation.resume();
            return;
        }
        K7.SeekBar._afterScrubCommitBusy = true;
        try {
            var overlay = document.querySelector('.video-controls-overlay');
            var overlaySeek = overlay && overlay.querySelector('.seekbar-container');
            if (overlaySeek) {
                overlaySeek.removeAttribute('data-sn-editing');
                K7.SeekBar.clearLocalScrub(overlaySeek);
            }
            if (window.K7 && K7.hideVideoControlsOverlay)
                K7.hideVideoControlsOverlay();
            else if (overlay) {
                overlay.classList.remove('seekbar-scrubbing', 'controls-visible');
                overlay.classList.add('controls-hidden');
                try { overlay.focus({ preventScroll: true }); } catch (ex) { }
            }
            if (window.SpatialNavigation) SpatialNavigation.resume();
        } finally {
            setTimeout(function () { K7.SeekBar._afterScrubCommitBusy = false; }, 100);
        }
    },
    // Called after pointer seek so edit mode cannot linger and steal Enter.
    forceExitEdit: function (el) {
        K7.SeekBar.clearLocalScrub(el || null);
        document.querySelectorAll('.seekbar-container[data-sn-editing], .seekbar-container[data-scrub-time]').forEach(function (node) {
            node.removeAttribute('data-sn-editing');
            node.removeAttribute('data-scrub-time');
            node.classList.remove('scrubbing');
            K7.SeekBar.removeScrubPreviewChildren(node);
        });
        if (window.K7) {
            K7._suppressEnterUntilKeyUp = false;
            K7._swallowNextEnterClick = false;
        }
        if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);
        if (window.SpatialNavigation) SpatialNavigation.resume();

        var remotePanel = document.querySelector('.remote-control-panel');
        if (remotePanel) {
            var remoteSeek = remotePanel.querySelector('.seekbar-container');
            if (remoteSeek) {
                try { remoteSeek.focus({ preventScroll: true }); } catch (exF) { }
            }
        }
    },
    getScrubTime: function (el) {
        if (K7.SeekBar._scrub && K7.SeekBar._scrub.el === el)
            return K7.SeekBar._scrub.time;
        var attr = el && el.getAttribute('data-scrub-time');
        var parsed = attr ? parseFloat(attr) : NaN;
        if (isFinite(parsed)) return parsed;
        return parseFloat(el && el.getAttribute('aria-valuenow')) || 0;
    },
    getStep: function (repeatCount) {
        if (repeatCount <= 4) return 2;
        if (repeatCount <= 10) return 5;
        if (repeatCount <= 18) return 10;
        if (repeatCount <= 28) return 20;
        if (repeatCount <= 40) return 30;
        return 60;
    },
    formatTime: function (seconds) {
        var s = Math.max(0, Math.floor(seconds || 0));
        var h = Math.floor(s / 3600);
        var m = Math.floor((s % 3600) / 60);
        var sec = s % 60;
        var pad = function (n) { return n < 10 ? '0' + n : String(n); };
        return h > 0 ? h + ':' + pad(m) + ':' + pad(sec) : m + ':' + pad(sec);
    },
    // The preview sits on the bar and only goes up where it would cover the key hint, the
    // poster, the buttons or the time. On a variable: Blazor rewrites the style of the preview it owns at each render.
    placePreview: function (el) {
        var preview = null;
        for (var i = 0; i < el.children.length; i++) {
            var child = el.children[i];
            if (child.classList.contains('thumbnail') && child.offsetWidth > 0) preview = child;
        }
        if (!preview) return;

        var gap = 8;
        var bar = el.getBoundingClientRect();
        var overlay = el.closest('.video-controls-overlay');
        // Centered on the cursor, but never out of the picture.
        var width = preview.offsetWidth;
        var centered = bar.left + preview.offsetLeft - width / 2;
        var area = overlay ? overlay.getBoundingClientRect() : { left: 0, right: window.innerWidth };
        var left = Math.max(area.left + gap, Math.min(centered, area.right - gap - width));
        var right = left + width;
        var bottom = 30;
        var others = [el.querySelector('.seekbar-hint')];
        if (overlay) {
            overlay.querySelectorAll('.controls-poster, .controls-bar-left, .controls-bar-right')
                .forEach(function (node) { others.push(node); });
        }
        others.forEach(function (node) {
            if (!node || !node.offsetWidth) return;
            var other = node.getBoundingClientRect();
            // On the same line as the bar: the preview is above it already, whatever the few pixels
            // the buttons stick out by. Going around them would make it jump at both ends.
            var middle = (other.top + other.bottom) / 2;
            if (middle > bar.top && middle < bar.bottom) return;
            if (right + gap <= other.left || left - gap >= other.right) return;
            bottom = Math.max(bottom, bar.bottom - other.top + gap);
        });
        el.style.setProperty('--seekbar-preview-bottom', bottom + 'px');
        el.style.setProperty('--seekbar-preview-shift', (left - centered) + 'px');
    },
    ensurePreview: function (el) {
        // Never remove Blazor-owned .thumb / .thumbnail - MAUI WebView then throws
        // removeChild on null and freezes the remote UI after the first seek.
        K7.SeekBar.hideLivePositionPreviews(el);

        var thumb = K7.SeekBar.directScrubChild(el, 'thumb');
        if (!thumb) {
            thumb = document.createElement('div');
            thumb.className = 'thumb';
            thumb.setAttribute('data-scrub-preview', 'true');
            el.appendChild(thumb);
        }
        // Its look is in SeekBar.razor.css, like the one Blazor renders.
        thumb.style.display = '';
        thumb.style.visibility = '';

        var thumbnail = K7.SeekBar.directScrubChild(el, 'thumbnail');
        if (!thumbnail) {
            thumbnail = document.createElement('div');
            thumbnail.className = 'thumbnail';
            thumbnail.setAttribute('data-scrub-preview', 'true');
            thumbnail.innerHTML = '<div class="thumbnail-image"></div><div class="thumbnail-time"></div>';
            el.appendChild(thumbnail);
        } else if (!thumbnail.querySelector('.thumbnail-image') && el.getAttribute('data-thumbnails-uri')) {
            var img = document.createElement('div');
            img.className = 'thumbnail-image';
            thumbnail.insertBefore(img, thumbnail.firstChild);
        }
        thumbnail.style.position = 'absolute';
        thumbnail.style.display = 'flex';
        thumbnail.style.flexDirection = 'column';
        thumbnail.style.alignItems = 'center';
        thumbnail.style.pointerEvents = 'none';
        thumbnail.style.zIndex = '100006';
        thumbnail.style.visibility = '';
        // Do not inject .hover into Blazor's .seekbar-track - same removeChild trap.
    },
    applyPreview: function (el, time, duration) {
        var pct = duration > 0 ? Math.max(0, Math.min(100, (time / duration) * 100)) : 0;
        var pctStr = pct.toFixed(4) + '%';
        var thumb = K7.SeekBar.directScrubChild(el, 'thumb');
        var thumbnail = K7.SeekBar.directScrubChild(el, 'thumbnail');
        if (thumb) thumb.style.left = pctStr;
        // Where the bar opens, for the mask of SeekBar.razor.css.
        el.style.setProperty('--seek-at', pctStr);
        if (thumbnail) {
            thumbnail.style.left = pctStr;
            var timeEl = thumbnail.querySelector('.thumbnail-time');
            if (timeEl) {
                var scrub = K7.SeekBar._scrub;
                var delta = scrub && scrub.el === el ? time - scrub.origin : 0;
                timeEl.textContent = K7.SeekBar.formatTime(time)
                    + ' (' + (delta < 0 ? '-' : '+') + K7.SeekBar.formatTime(Math.abs(delta)) + ')';
                timeEl.style.marginTop = '4px';
                timeEl.style.backgroundColor = 'rgba(0,0,0,0.7)';
                timeEl.style.color = '#fff';
                timeEl.style.padding = '2px 6px';
                timeEl.style.borderRadius = '4px';
                timeEl.style.whiteSpace = 'nowrap';
                timeEl.style.fontSize = '12px';
            }
            var img = thumbnail.querySelector('.thumbnail-image');
            var uri = el.getAttribute('data-thumbnails-uri');
            if (img && uri) {
                var interval = parseInt(el.getAttribute('data-thumb-interval') || '30', 10);
                var perRow = parseInt(el.getAttribute('data-thumbs-per-row') || '10', 10);
                var tw = parseInt(el.getAttribute('data-thumb-width') || '320', 10);
                var th = parseInt(el.getAttribute('data-thumb-height') || '180', 10);
                var index = Math.floor(time / interval);
                var col = index % perRow;
                var row = Math.floor(index / perRow);
                img.style.display = 'block';
                img.style.boxSizing = 'border-box';
                img.style.backgroundImage = 'url("' + uri + '")';
                img.style.backgroundPosition = '-' + (col * tw) + 'px -' + (row * th) + 'px';
                img.style.backgroundSize = (perRow * tw) + 'px auto';
                img.style.backgroundRepeat = 'no-repeat';
                img.style.width = tw + 'px';
                img.style.height = th + 'px';
                img.style.overflow = 'hidden';
                img.style.borderRadius = '4px';
                img.style.border = '1px solid #fff';
                img.style.flexShrink = '0';
            }
        }
        var hover = el.querySelector('.seekbar-track .hover');
        if (hover) hover.style.width = pctStr;
        K7.SeekBar.placePreview(el);
    },
    stepLocal: function (el, direction) {
        if (!el) return;
        if (!K7.SeekBar._scrub || K7.SeekBar._scrub.el !== el)
            K7.SeekBar.initLocalScrub(el);

        var s = K7.SeekBar._scrub;
        if (!s) return;

        if (s.decayTimer) clearTimeout(s.decayTimer);
        s.decayTimer = setTimeout(function () {
            if (K7.SeekBar._scrub === s) s.repeatCount = 0;
        }, 400);

        s.repeatCount += 1;
        var step = K7.SeekBar.getStep(s.repeatCount);
        if (direction < 0) s.time = Math.max(0, s.time - step);
        else s.time = Math.min(s.duration, s.time + step);

        el.setAttribute('data-scrub-time', String(s.time));
        // Hide any Blazor live-position pair that re-rendered after our last cleanup.
        K7.SeekBar.hideLivePositionPreviews(el);
        K7.SeekBar.ensurePreview(el);
        K7.SeekBar.applyPreview(el, s.time, s.duration);
    },
    hideLivePositionPreviews: function (el) {
        if (!el || !el.children) return;
        for (var i = 0; i < el.children.length; i++) {
            var child = el.children[i];
            if (!child || !child.classList) continue;
            if ((child.classList.contains('thumb') || child.classList.contains('thumbnail'))
                && !child.hasAttribute('data-scrub-preview')) {
                child.style.display = 'none';
                child.style.visibility = 'hidden';
            }
        }
    },
    restoreLivePositionPreviews: function (el) {
        if (!el || !el.children) return;
        for (var i = 0; i < el.children.length; i++) {
            var child = el.children[i];
            if (!child || !child.classList) continue;
            if ((child.classList.contains('thumb') || child.classList.contains('thumbnail'))
                && !child.hasAttribute('data-scrub-preview')) {
                child.style.display = '';
                child.style.visibility = '';
            }
        }
    },
    // Direct child with data-scrub-preview only (never the Blazor live-position node).
    directScrubChild: function (el, className) {
        if (!el || !el.children) return null;
        for (var i = 0; i < el.children.length; i++) {
            var child = el.children[i];
            if (child && child.classList && child.classList.contains(className)
                && child.hasAttribute('data-scrub-preview'))
                return child;
        }
        return null;
    }
};

K7.hideVideoControlsOverlay = function () {
    if (window.K7 && K7.tvDpadHoldStop) K7.tvDpadHoldStop(false);
    var overlay = document.querySelector('.video-controls-overlay');
    if (!overlay) return;
    overlay.classList.remove('seekbar-scrubbing', 'controls-visible');
    overlay.classList.add('controls-hidden');
    var seekbar = overlay.querySelector('.seekbar-container');
    if (seekbar && window.K7 && K7.SeekBar)
        K7.SeekBar.clearLocalScrub(seekbar);
    try { overlay.focus({ preventScroll: true }); } catch (ex) { }
    if (window.SpatialNavigation) SpatialNavigation.resume();
};

// Synced from VideoPlayerControlsOverlay (SkipBackSeconds / SkipForwardSeconds prefs).
K7.setTvSkipSeconds = function (backSeconds, forwardSeconds) {
    window.K7 = window.K7 || {};
    K7.tvSkipBackSeconds = Math.max(1, parseInt(backSeconds, 10) || 10);
    K7.tvSkipForwardSeconds = Math.max(1, parseInt(forwardSeconds, 10) || 10);
};

K7.getTvSkipDelta = function (dir) {
    var back = (window.K7 && K7.tvSkipBackSeconds) || 10;
    var fwd = (window.K7 && K7.tvSkipForwardSeconds) || 10;
    return dir < 0 ? -back : fwd;
};

K7.resolveSeekBarForScrub = function () {
    var active = document.activeElement;
    if (active && active.classList && active.classList.contains('seekbar-container'))
        return active;
    if (K7.SeekBar && K7.SeekBar._scrub && K7.SeekBar._scrub.el && K7.SeekBar._scrub.el.isConnected)
        return K7.SeekBar._scrub.el;
    var editing = document.querySelector('.seekbar-container[data-sn-editing]');
    if (editing) return editing;
    var remote = document.querySelector('.remote-control-panel .seekbar-container');
    if (remote) return remote;
    var overlay = document.querySelector('.video-controls-overlay');
    return overlay ? overlay.querySelector('.seekbar-container') : null;
};

// After a short skip with the controls hidden: show them with the bar focused.
K7.focusSeekBarAfterSkip = function () {
    var overlay = document.querySelector('.video-controls-overlay');
    var seekbar = overlay && overlay.querySelector('.seekbar-container');
    if (!seekbar || seekbar.hasAttribute('data-sn-editing')) return;
    overlay.classList.remove('controls-hidden');
    overlay.classList.add('controls-visible');
    try { seekbar.focus({ preventScroll: true, focusVisible: true }); } catch (ex) { }
    K7.SeekBar._shownBySkip = true;
};

K7.scrubSeekBar = function (direction) {
    K7.beginSeekBarScrub(direction);
};

K7.beginSeekBarScrub = function (direction) {
    // After Enter-commit, OS/TV key-repeat still delivers Arrow L/R. Starting a new
    // edit session here left SpatialNavigation paused and trapped the remote UI.
    if (K7.SeekBar && K7.SeekBar._commitLock)
        return;

    var seekbar = K7.resolveSeekBarForScrub();
    if (!seekbar) return;

    K7.SeekBar._shownBySkip = false;
    var overlay = seekbar.closest('.video-controls-overlay');
    var starting = !seekbar.hasAttribute('data-sn-editing');

    // Force controls visible immediately (Blazor StateHasChanged is async).
    if (overlay) {
        overlay.classList.add('seekbar-scrubbing');
        overlay.classList.remove('controls-hidden');
        overlay.classList.add('controls-visible');
    }

    try { seekbar.focus({ preventScroll: true }); } catch (ex) { }

    var inst = K7.SeekBar._instances.get(seekbar);

    if (starting) {
        if (window.SpatialNav && window.SpatialNav.startEditing)
            window.SpatialNav.startEditing(seekbar);
        else {
            seekbar.setAttribute('data-sn-editing', 'true');
            if (window.SpatialNavigation) SpatialNavigation.pause();
            seekbar.dispatchEvent(new CustomEvent('sn:editstart', { bubbles: false }));
        }
        // OnEditStart once per scrub session - never on every key repeat (kills Blazor batches).
        try {
            if (inst && inst.dotNetRef) {
                if (inst.dotNetRef.invokeMethodAsync) inst.dotNetRef.invokeMethodAsync('OnEditStart');
                else if (inst.dotNetRef.invokeMethod) inst.dotNetRef.invokeMethod('OnEditStart');
            }
        } catch (ex) { }
    } else if (!K7.SeekBar._scrub || K7.SeekBar._scrub.el !== seekbar) {
        K7.SeekBar.initLocalScrub(seekbar);
    }

    K7.SeekBar.stepLocal(seekbar, direction);
};

document.addEventListener('DOMContentLoaded', function () { SpatialNav.init(); });
if (document.readyState !== 'loading') { SpatialNav.init(); }

window.K7 = window.K7 || {};
window.K7.bindMusicSessionFlush = function (dotNetRef) {
    if (window.K7._musicSessionFlushBound)
        return;
    window.K7._musicSessionFlushBound = true;
    var flush = function () {
        if (!dotNetRef)
            return;
        var call = dotNetRef.invokeMethodAsync
            ? dotNetRef.invokeMethodAsync('FlushMusicSession')
            : null;
        if (call && call.catch)
            call.catch(function () { });
    };
    window.addEventListener('pagehide', flush);
    window.addEventListener('beforeunload', flush);
    document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'hidden')
            flush();
    });
};

// Opt-in D-pad latency (PerfTrace in K7.Clients.Shared, Settings -> About -> Diagnostics).
// Measures arrow keydown to the frame after the focus moved, and reports median / p95 / max
// to .NET after 20 presses or 3 s without a press. No listener exists while it is off.
window.K7 = window.K7 || {};
window.K7.PerfTrace = (function () {
    var enabled = false;
    var pendingStart = null;
    var samples = [];
    var idleTimer = null;
    var arrowKeys = { ArrowUp: true, ArrowDown: true, ArrowLeft: true, ArrowRight: true };

    function onKeyDown(e) {
        if (arrowKeys[e.key])
            pendingStart = performance.now();
    }

    function onFocusIn() {
        if (pendingStart === null)
            return;

        var start = pendingStart;
        var focused = performance.now();
        pendingStart = null;
        requestAnimationFrame(function () {
            var painted = performance.now();
            samples.push({ total: painted - start, move: focused - start, after: painted - focused });
            if (samples.length >= 20) {
                flush();
                return;
            }
            clearTimeout(idleTimer);
            idleTimer = setTimeout(flush, 3000);
        });
    }

    function flush() {
        clearTimeout(idleTimer);
        idleTimer = null;
        if (!samples.length)
            return;

        var batch = samples;
        samples = [];
        var pick = function (key, p) {
            var sorted = batch.map(function (s) { return s[key]; }).sort(function (a, b) { return a - b; });
            return sorted[Math.min(sorted.length - 1, Math.floor(p * sorted.length))];
        };
        // move: keydown to focus change (spatial search). after: focus change to the next frame
        // (work triggered by the focus: Blazor renders, observers, scroll). dom: focusable count.
        var line = 'dpad n=' + batch.length
            + ' median=' + pick('total', 0.5).toFixed(0) + 'ms'
            + ' p95=' + pick('total', 0.95).toFixed(0) + 'ms'
            + ' max=' + pick('total', 1).toFixed(0) + 'ms'
            + ' move=' + pick('move', 0.5).toFixed(0) + 'ms'
            + ' after=' + pick('after', 0.5).toFixed(0) + 'ms'
            + ' dom=' + document.querySelectorAll('button, a[href], input, select, textarea, [tabindex]').length;

        send(line);
    }

    function send(line) {
        if (window.DotNet && typeof DotNet.invokeMethodAsync === 'function') {
            DotNet.invokeMethodAsync('K7.Clients.Shared', 'ReportPerfTrace', line)
                .catch(function () { });
        }
    }

    return {
        // Free-form diagnostic line (TV select path, theme failures). No-op while off.
        report: function (line) {
            if (enabled && line)
                send(String(line));
        },
        describe: function (el) {
            if (!el) return 'null';
            if (el === document.body) return 'body';
            var cls = (typeof el.className === 'string' ? el.className : '').split(' ').filter(Boolean).slice(0, 2).join('.');
            return (el.tagName || '?').toLowerCase() + (cls ? '.' + cls : '') + (el.isConnected === false ? '(detached)' : '');
        },
        setEnabled: function (value) {
            value = !!value;
            if (value === enabled)
                return;

            enabled = value;
            if (enabled) {
                document.addEventListener('keydown', onKeyDown, true);
                document.addEventListener('focusin', onFocusIn, true);
            } else {
                document.removeEventListener('keydown', onKeyDown, true);
                document.removeEventListener('focusin', onFocusIn, true);
                pendingStart = null;
                flush();
            }
        }
    };
})();

/**
 * Where each page of the history was left: its scroll, its carousels and the card that was opened.
 * Going back puts all three back. Hub pages (home, explore, libraries, discover) stay mounted and
 * only need the card; every other page is built again, so its lists are waited for. Any key, click
 * or wheel gives the page to the user at once.
 */
K7.PagePosition = (function () {
    var WAIT_MS = 6000;
    var SWITCH_MS = 2500;
    // Once the content is there, how long the page's own first focus waits for the card.
    var HOLD_FOCUS_MS = 1200;
    // Pages settle their scroll and focus shortly after they render: keep the position that long.
    var SETTLE_MS = 700;
    var NOT_PAGE = '.app-nav, .page-sidebar, .k7-menu-dropdown, .k7-select-dropdown, .k7-search-select-dropdown, .k7-dialog-backdrop, .k7-dialog-paper, [data-sn-layer]';

    var _entries = {};
    var _current = position();
    var _lastFocus = null;
    var _restore = null;

    function position() {
        var state = window.history.state;
        return state && typeof state._index === 'number' ? state._index : null;
    }

    function hubPage() {
        return document.querySelector('.feed-hub-host--active .feed-hub-page--active');
    }

    function routeRoot() {
        return document.querySelector('.page-route');
    }

    // Pages with an index have their own way back (zones).
    function isExcluded(root) {
        return !root || !!root.querySelector('.k7-settings-split, .k7-settings-sidebar');
    }

    function carouselTitle(carousel) {
        if (!carousel) return '';
        var wrapper = carousel.closest('.carousel-wrapper') || carousel;
        var heading = wrapper.querySelector('h1, h2, h3, h4, h5, h6');
        return heading ? heading.textContent.trim() : '';
    }

    function carouselsOf(root) {
        var seen = {};
        return Array.from(root.querySelectorAll('[data-carousel]')).map(function (el) {
            var title = carouselTitle(el);
            seen[title] = (seen[title] || 0) + 1;
            return { el: el, key: title + '#' + seen[title] };
        });
    }

    function carouselKey(root, el) {
        var carousel = el.closest('[data-carousel]');
        if (!carousel) return '';
        var found = carouselsOf(root).filter(function (c) { return c.el === carousel; })[0];
        return found ? found.key : '';
    }

    function scrollersOf(root) {
        var seen = {};
        return [root].concat(Array.from(root.querySelectorAll('*'))).filter(function (el) {
            // scrollTop first: it rules out nearly every element without asking for its style.
            return el.scrollTop > 0 || el.hasAttribute('data-tv-scroll') || el.classList.contains('page-scrollable');
        }).map(function (el) {
            var name = el.tagName + '.' + (el.classList[0] || '');
            seen[name] = (seen[name] || 0) + 1;
            return { el: el, name: name };
        });
    }

    function describe(root, el) {
        var host = el.closest('[id]');
        return {
            tag: el.tagName,
            href: el.getAttribute('href'),
            id: host && root.contains(host) ? host.id : null,
            text: (el.getAttribute('aria-label') || el.textContent || '').trim().slice(0, 80),
            carousel: carouselKey(root, el),
            nth: 0
        };
    }

    function matches(root, key) {
        var all = Array.from(root.querySelectorAll('.focusable, a[href]')).filter(function (el) {
            if (el.tagName !== key.tag) return false;
            if (key.href) return el.getAttribute('href') === key.href;
            var host = el.closest('[id]');
            var text = (el.getAttribute('aria-label') || el.textContent || '').trim().slice(0, 80);
            return text === key.text && (!key.id || (!!host && host.id === key.id));
        });
        var same = all.filter(function (el) { return carouselKey(root, el) === key.carousel; });
        return same.length > 0 || key.carousel ? same : all;
    }

    function capture() {
        var focus = _lastFocus && _lastFocus.isConnected ? _lastFocus : null;
        var hub = hubPage();
        if (hub) {
            if (focus && hub.contains(focus)) hub.__k7LeftFrom = focus;
            return;
        }

        var root = routeRoot();
        if (_current === null || isExcluded(root)) return;

        var key = null;
        if (focus && root.contains(focus)) {
            key = describe(root, focus);
            key.nth = Math.max(0, matches(root, key).indexOf(focus));
        }

        _entries[_current] = {
            focus: key,
            scrollers: scrollersOf(root).filter(function (s) { return s.el.scrollTop > 0; })
                .map(function (s) { return { name: s.name, top: s.el.scrollTop }; }),
            carousels: carouselsOf(root).filter(function (c) { return c.el.__embla && c.el.__embla.selectedScrollSnap() > 0; })
                .map(function (c) { return { key: c.key, snap: c.el.__embla.selectedScrollSnap() }; })
        };
    }

    function stop() {
        _restore = null;
    }

    // Still the page that is being left? Blazor swaps it a moment after the history event, and may
    // keep the same component for two titles of the same kind.
    function isSwitched(run, now) {
        if (now - run.start > SWITCH_MS) return true;
        var gone = run.before.filter(function (el) { return !el.isConnected; }).length;
        return gone * 2 >= run.before.length;
    }

    function placeCarousels(root, entry) {
        var done = true;
        var present = carouselsOf(root);
        entry.carousels.forEach(function (saved) {
            var found = present.filter(function (c) { return c.key === saved.key; })[0];
            var embla = found && found.el.__embla;
            if (!embla || embla.scrollSnapList().length <= saved.snap) {
                done = false;
                return;
            }
            if (embla.selectedScrollSnap() !== saved.snap) embla.scrollTo(saved.snap, true);
        });
        return done;
    }

    function placeScroll(root, entry) {
        var done = true;
        entry.scrollers.forEach(function (saved) {
            var candidates = [root].concat(Array.from(root.querySelectorAll(saved.name.slice(-1) === '.' ? saved.name.slice(0, -1) : saved.name)));
            var el = candidates.filter(function (c) {
                return c.tagName + '.' + (c.classList[0] || '') === saved.name && c.scrollHeight > c.clientHeight;
            })[0];
            if (!el) {
                done = false;
                return;
            }
            if (Math.abs(el.scrollTop - saved.top) <= 1) return;
            if (el.scrollHeight - el.clientHeight < saved.top - 1) done = false;
            if (el.hasAttribute('data-tv-scroll') && K7.TvDetailScroll.hasInstance(el)) K7.TvDetailScroll.restoreBelow(el, saved.top);
            else el.scrollTop = saved.top;
        });
        return done;
    }

    function step() {
        var run = _restore;
        if (!run) return;
        var now = performance.now();
        var root = routeRoot();
        var hub = hubPage();
        // Leaving a hub page (Discover) for the one before it: it is still up for a moment.
        if (hub && !run.switched && now - run.start <= SWITCH_MS) {
            requestAnimationFrame(step);
            return;
        }
        if (now - run.start > WAIT_MS || hub || !root) {
            stop();
            return;
        }

        if (!run.switched) run.switched = isSwitched(run, now);
        if (run.switched && !isExcluded(root)) {
            if (!run.contentAt && root.querySelector('[data-initial-focus], .carousel-wrapper [data-carousel-item] .focusable')) run.contentAt = now;

            var placed = placeCarousels(root, run.entry);
            placed = placeScroll(root, run.entry) && placed;

            var key = run.entry.focus;
            var target = null;
            if (key) {
                var found = matches(root, key);
                target = found[Math.min(key.nth, found.length - 1)] || null;
                if (target && (!target.offsetWidth || (target.closest('[data-carousel]') && !target.closest('[data-carousel]').__embla))) target = null;
            }

            if (target && document.activeElement !== target) {
                if (window.SpatialNav && SpatialNav.focusElement) SpatialNav.focusElement(target);
                else target.focus({ preventScroll: true });
                // Focus moves the carousel and the page its own way: put them back as they were.
                placeCarousels(root, run.entry);
                placeScroll(root, run.entry);
            }

            if (placed && (target || !key)) {
                run.settledAt = run.settledAt || now;
                if (now - run.settledAt > SETTLE_MS) {
                    stop();
                    return;
                }
            } else {
                run.settledAt = 0;
            }
        }

        requestAnimationFrame(step);
    }

    function onPopState() {
        capture();
        _current = position();
        _lastFocus = null;
        stop();
        var entry = _current === null ? null : _entries[_current];
        if (!entry || (!entry.focus && !entry.scrollers.length && !entry.carousels.length)) return;

        var root = routeRoot();
        _restore = {
            entry: entry,
            start: performance.now(),
            // The sidebar stays from one page of the menu to the next.
            before: root ? Array.from(root.querySelectorAll('h1, img, [data-carousel], .focusable'))
                .filter(function (el) { return !el.closest('.page-sidebar'); }).slice(0, 80) : [],
            switched: false,
            contentAt: 0,
            settledAt: 0
        };
        requestAnimationFrame(step);
    }

    function rememberFocus(e) {
        var el = e.target && e.target.closest && e.target.closest('.focusable, a[href]');
        if (!el || el.closest(NOT_PAGE) || !el.closest('.page-viewport')) return;
        _lastFocus = el;
    }

    // Blazor changes the address before it renders the next page: the one being left is still there.
    var pushState = window.history.pushState;
    window.history.pushState = function () {
        capture();
        stop();
        var result = pushState.apply(window.history, arguments);
        _current = position();
        _lastFocus = null;
        Object.keys(_entries).forEach(function (index) {
            if (_current !== null && Number(index) >= _current) delete _entries[index];
        });
        return result;
    };
    var replaceState = window.history.replaceState;
    window.history.replaceState = function () {
        var result = replaceState.apply(window.history, arguments);
        var index = position();
        if (index !== null) _current = index;
        return result;
    };

    window.addEventListener('popstate', onPopState, true);
    document.addEventListener('focusin', rememberFocus, true);
    // A touch does not always move the focus.
    document.addEventListener('click', rememberFocus, true);
    ['keydown', 'pointerdown', 'wheel', 'touchstart'].forEach(function (name) {
        window.addEventListener(name, stop, { capture: true, passive: true });
    });

    return {
        // The card the page was left from is about to take the focus: the page's first control waits.
        holdsFocus: function () {
            var run = _restore;
            return !!(run && run.entry.focus && (!run.contentAt || performance.now() - run.contentAt < HOLD_FOCUS_MS));
        }
    };
})();
