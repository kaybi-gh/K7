// Beyond this, a press that moved is a drag and not a click (a hand is never perfectly still).
var CLICK_DRAG_PX = 8;
var WHEEL_LINE_PX = 40;
// The least space between the last card of a row and the edge of the screen.
var END_SPACE_MIN_PX = 12;
// Under this width a row shows two or three cards: lining up its end would leave half of it empty.
var END_SPACE_MIN_WIDTH_PX = 600;
var WHEEL_DURATION = 12;

function invokeDotNet(dotnetRef, methodName, ...args) {
    if (!dotnetRef)
        return;

    dotnetRef.invokeMethodAsync(methodName, ...args).catch(function (error) {
        var message = error?.message ?? String(error);
        if (message.includes('DotNetObjectReference') || message.includes('tracked object with id'))
            return;
    });
}

function reportVisibleSlides(rootElement, embla, dotNetRef) {
    if (!dotNetRef || !embla)
        return;

    var slides = embla.slideNodes();
    var inView = [];
    try {
        inView = embla.slidesInView();
    } catch (e) {
        inView = [];
    }

    var first = -1;
    var last = -1;
    for (var i = 0; i < inView.length; i++) {
        var idx = inView[i];
        var slide = slides[idx];
        if (!slide || slide.hasAttribute('data-carousel-loop-back'))
            continue;
        if (first < 0)
            first = idx;
        last = idx;
    }

    if (first < 0) {
        try {
            first = last = embla.selectedScrollSnap();
        } catch (e2) {
            return;
        }
    }

    invokeDotNet(dotNetRef, 'OnVisibleSlides', first, last);
}

export async function init(rootElement, dotNetRef) {
    if (!rootElement || rootElement.__embla) return;

    if (globalThis.K7 && typeof K7.ensureEmbla === 'function')
        await K7.ensureEmbla();

    if (typeof globalThis.EmblaCarousel !== 'function')
        return;

    var viewportNode = rootElement.querySelector('[data-carousel-viewport]');
    if (!viewportNode) return;

    var container = viewportNode.querySelector('.carousel-container') || viewportNode.firstElementChild;
    function getPadStart() {
        return container ? parseInt(getComputedStyle(container).paddingInlineStart, 10) || 0 : 0;
    }

    // Cards still to be filled take the width of the first one, so that no snap moves later.
    var ahead = container && container.querySelector('.carousel-item--ahead');
    var firstCard = ahead && container.querySelector('[data-carousel-item]');
    if (firstCard && firstCard !== ahead)
        container.style.setProperty('--carousel-slide-width', firstCard.getBoundingClientRect().width + 'px');

    // Before Embla measures the slides, so that it does so once.
    var loopBackBtn = rootElement.querySelector('[data-carousel-loop-back]');
    updateLoopBack();

    var embla = globalThis.EmblaCarousel(viewportNode, {
        containScroll: 'trimSnaps',
        skipSnaps: true,
        align: function () { return getPadStart(); },
        slidesToScroll: 1
    });

    rootElement.__embla = embla;

    // Embla 8 auto click-guard is unreliable with Blazor <a href> handlers.
    // Block the click in capture when the pointer dragged the carousel. What counts is how far
    // the pointer itself went: a carousel still moving under a still pointer is a plain click.
    var pressX = null;
    var dragged = false;
    viewportNode.addEventListener('pointerdown', function (e) {
        pressX = e.clientX;
        dragged = false;
    }, true);
    viewportNode.addEventListener('pointermove', function (e) {
        if (pressX !== null && e.buttons && Math.abs(e.clientX - pressX) > CLICK_DRAG_PX)
            dragged = true;
    }, true);
    viewportNode.addEventListener('click', function (e) {
        // Enter on a card is a click too, with no pointer behind it (detail 0).
        var wasDrag = e.detail !== 0 && (dragged || (pressX !== null && Math.abs(e.clientX - pressX) > CLICK_DRAG_PX));
        pressX = null;
        dragged = false;
        if (!wasDrag)
            return;

        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();
        if (globalThis.K7 && K7.PerfTrace && K7.PerfTrace.report)
            K7.PerfTrace.report('carousel click suppressed after drag');
    }, true);

    // Horizontal wheel (tilt wheel, touchpad) and Shift + wheel. A vertical wheel stays with the page.
    viewportNode.addEventListener('wheel', function (e) {
        var delta = Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.shiftKey ? e.deltaY : 0;
        if (!delta || e.ctrlKey || !(embla.canScrollPrev() || embla.canScrollNext()))
            return;

        // At the ends too: a touchpad swipe there would go back in the browser history.
        e.preventDefault();
        if (e.deltaMode === 1) delta *= WHEEL_LINE_PX;
        else if (e.deltaMode === 2) delta *= viewportNode.offsetWidth;

        var engine = embla.internalEngine();
        var from = engine.target.get();
        var distance = engine.limit.constrain(from - delta) - from;
        if (!distance)
            return;

        engine.scrollBody.useBaseFriction().useDuration(WHEEL_DURATION);
        engine.scrollTo.distance(distance, false);
    }, { passive: false });

    var prevBtn = rootElement.querySelector('[data-carousel-prev]');
    var nextBtn = rootElement.querySelector('[data-carousel-next]');

    if (prevBtn) prevBtn.addEventListener('click', function () { embla.scrollPrev(); });
    if (nextBtn) nextBtn.addEventListener('click', function () { embla.scrollNext(); });

    if (loopBackBtn) {
        var loopBackAction = loopBackBtn.querySelector('.carousel-loop-back__image') || loopBackBtn;

        function focusFirstCarouselItem() {
            // Ensure snap 0 is applied before focusing so the first card is on-screen.
            try { embla.scrollTo(0); } catch (e) { /* ignore */ }
            var firstItem = rootElement.querySelector('[data-carousel-item]:not([data-carousel-loop-back])');
            if (!firstItem) return;
            var target = firstItem.querySelector('.focusable') || firstItem;
            if (window.SpatialNav && window.SpatialNav.focusElement) {
                window.SpatialNav.focusElement(target);
            } else {
                target.focus({ preventScroll: true });
            }
        }

        function doLoopBack(fromKeyboard) {
            embla.scrollTo(0);

            // TV remotes often omit keyup; always focus first item with a fallback.
            // Defer past Embla settle so focus does not land on an off-screen slide.
            var delay = fromKeyboard ? 40 : 50;
            if (fromKeyboard && window.K7 && window.K7.suppressEnterUntilKeyUp) {
                var focused = false;
                var focusOnce = function () {
                    if (focused) return;
                    focused = true;
                    focusFirstCarouselItem();
                };
                window.K7.suppressEnterUntilKeyUp(focusOnce);
                setTimeout(focusOnce, 80);
                return;
            }

            setTimeout(focusFirstCarouselItem, delay);
        }

        loopBackAction.addEventListener('click', function (e) {
            doLoopBack(e.detail === 0);
        });
    }

    // Runs on every Embla scroll frame: no layout reads, and no DOM writes unless a value changed.
    // It used to measure every slide here (offsetWidth, getComputedStyle) right after Embla moved
    // the track: a forced style + layout per frame, ~20 ms each on a 32-bit TV box (30 fps or worse).
    var lastCanPrev = null;
    var lastCanNext = null;
    function updateArrows() {
        var canPrev = embla.canScrollPrev();
        var canNext = embla.canScrollNext();
        if (canPrev === lastCanPrev && canNext === lastCanNext)
            return;

        lastCanPrev = canPrev;
        lastCanNext = canNext;
        var hasOverflow = canPrev || canNext;

        if (prevBtn) {
            prevBtn.style.display = hasOverflow ? '' : 'none';
            prevBtn.disabled = !canPrev;
        }
        if (nextBtn) {
            nextBtn.style.display = hasOverflow ? '' : 'none';
            nextBtn.disabled = !canNext;
        }
    }

    // The loop-back card depends on the slide widths, not on the scroll position:
    // init / reInit only (Embla re-inits on resize and on slide changes).
    function updateLoopBack() {
        if (!loopBackBtn)
            return;

        var realSlides = container ? container.querySelectorAll('[data-carousel-item]:not([data-carousel-loop-back])') : [];
        var totalWidth = 0;
        var gap = container ? parseInt(getComputedStyle(container).gap) || 0 : 0;
        for (var i = 0; i < realSlides.length; i++) {
            totalWidth += realSlides[i].offsetWidth;
            if (i > 0) totalWidth += gap;
        }
        totalWidth += getPadStart() + (parseInt(getComputedStyle(container).paddingInlineEnd, 10) || 0);
        var needsLoopBack = totalWidth > viewportNode.offsetWidth;
        loopBackBtn.classList.toggle('visible', needsLoopBack);
        // Keep out of browser tab order until the control is actually shown (TV focus restore).
        var loopAction = loopBackBtn.querySelector('.carousel-loop-back__image');
        if (loopAction) loopAction.tabIndex = needsLoopBack ? 0 : -1;
        return needsLoopBack && updateEndSpace(realSlides);
    }

    // The row stops with a card on the start margin, so that its cards stay under those of the
    // other rows: the space after the loop-back card is what is missing to get there.
    function updateEndSpace(realSlides) {
        var start = realSlides[0].offsetLeft;
        var style = getComputedStyle(loopBackBtn);
        var end = loopBackBtn.offsetLeft - start + loopBackBtn.offsetWidth - (parseFloat(style.paddingInlineEnd) || 0);
        var room = viewportNode.offsetWidth - getPadStart();
        var space = null;
        for (var i = 0; viewportNode.offsetWidth >= END_SPACE_MIN_WIDTH_PX && i < realSlides.length && space === null; i++) {
            var after = realSlides[i].offsetLeft - start + room - end;
            if (after >= END_SPACE_MIN_PX) space = after;
        }

        var value = space === null ? '' : space + 'px';
        if (loopBackBtn.style.getPropertyValue('--carousel-end-space') === value)
            return false;

        loopBackBtn.style.setProperty('--carousel-end-space', value);
        return true;
    }

    function scrollToInitialFocus() {
        var initial = rootElement.querySelector('[data-initial-focus]');
        if (!initial) return;
        var item = initial.hasAttribute('data-carousel-item')
            ? initial
            : initial.closest('[data-carousel-item]');
        if (!item) return;
        var slides = embla.slideNodes();
        for (var i = 0; i < slides.length; i++) {
            if (slides[i] === item || slides[i].contains(initial)) {
                try { embla.scrollTo(i, true); } catch (e) { /* ignore */ }
                return;
            }
        }
    }

    embla.on('init', function () {
        updateArrows();
        updateLoopBack();
        scrollToInitialFocus();
        reportVisibleSlides(rootElement, embla, dotNetRef);
    });
    embla.on('reInit', function () {
        updateArrows();
        // Embla does not see a padding change by itself. The next pass finds the same value and stops.
        if (updateLoopBack()) {
            embla.reInit();
            return;
        }
        reportVisibleSlides(rootElement, embla, dotNetRef);
    });
    embla.on('select', function () {
        updateArrows();
        reportVisibleSlides(rootElement, embla, dotNetRef);
    });
    embla.on('scroll', updateArrows);
    if (typeof embla.on === 'function') {
        try { embla.on('slidesInView', function () { reportVisibleSlides(rootElement, embla, dotNetRef); }); } catch (e) { /* older Embla */ }
    }
    // Embla 8 emits 'init' from its constructor, before the listeners above exist.
    updateArrows();
    updateLoopBack();
    scrollToInitialFocus();
    reportVisibleSlides(rootElement, embla, dotNetRef);

    // Native video hides the WebView (0-width snaps). Remember the last real
    // selected slide so close can reInit without jumping to the last card.
    var restoringSnap = false;
    function saveSnap() {
        if (restoringSnap)
            return;
        var vp = rootElement.querySelector('[data-carousel-viewport]');
        if (!vp || vp.offsetWidth < 8)
            return;
        if (document.documentElement.classList.contains('native-player-active'))
            return;

        var idx = 0;
        try { idx = embla.selectedScrollSnap(); } catch (e) { return; }
        var slides = embla.slideNodes();
        var slide = slides[idx];
        if (slide && slide.hasAttribute('data-carousel-loop-back')) {
            if (rootElement.__k7Snap)
                return;
            idx = Math.max(0, idx - 1);
            slide = slides[idx];
        }
        rootElement.__k7Snap = {
            index: idx,
            id: slide && slide.id ? slide.id : null
        };
    }

    function restoreSnap() {
        var snap = rootElement.__k7Snap;
        restoringSnap = true;
        try {
            embla.reInit();

            var target = snap && typeof snap.index === 'number' ? snap.index : 0;
            if (snap && snap.id) {
                var nextSlides = embla.slideNodes();
                for (var i = 0; i < nextSlides.length; i++) {
                    if (nextSlides[i].id === snap.id) {
                        target = i;
                        break;
                    }
                }
            }

            embla.scrollTo(target, true);
        } catch (e) {
        } finally {
            restoringSnap = false;
        }
    }

    rootElement.__k7RestoreCarousel = restoreSnap;
    embla.on('select', saveSnap);
    embla.on('settle', saveSnap);
    saveSnap();
}

export function scrollToIndex(rootElement, index) {
    if (rootElement && rootElement.__embla) {
        rootElement.__embla.scrollTo(index, true);
    }
}

export function reInit(rootElement) {
    if (!rootElement || !rootElement.__embla) return;

    var embla = rootElement.__embla;
    var slides = embla.slideNodes();
    var selectedIndex = embla.selectedScrollSnap();
    var atStart = selectedIndex <= 0;

    // User is browsing mid-carousel: keep the same media card in view after inserts.
    // User is at the start: stay on snap 0 so newly prepended cards (FIFO) become visible.
    var anchorId = null;
    if (!atStart) {
        for (var i = selectedIndex; i >= 0; i--) {
            var slide = slides[i];
            if (slide && !slide.hasAttribute('data-carousel-loop-back') && slide.id) {
                anchorId = slide.id;
                break;
            }
        }
    }

    embla.reInit();

    if (atStart) {
        embla.scrollTo(0, true);
        return;
    }

    if (!anchorId) return;

    var nextSlides = embla.slideNodes();
    for (var j = 0; j < nextSlides.length; j++) {
        if (nextSlides[j].id === anchorId) {
            embla.scrollTo(j, true);
            return;
        }
    }
}

/*
 * Grid mode (lists of media pages): shows the first `rows` lines of the grid and hides the cards
 * after them; 0 shows everything. Marks the root with data-grid-overflow when cards are hidden,
 * which is what shows the "show more" button. Follows the width: fewer columns, fewer cards.
 */
export function limitGrid(rootElement, rows) {
    if (!rootElement) return;

    var container = rootElement.querySelector('.carousel-container');
    if (!container) return;

    rootElement.__k7GridRows = rows > 0 ? rows : 0;

    function apply() {
        var limit = rootElement.__k7GridRows || 0;
        var items = container.querySelectorAll(':scope > [data-carousel-item]:not([data-carousel-loop-back])');
        var template = getComputedStyle(container).gridTemplateColumns;
        var columns = template && template !== 'none' ? template.split(' ').filter(Boolean).length : 0;
        // Not laid out yet (hidden tab): hide nothing, the observer comes back when it shows.
        var visible = limit > 0 && columns > 0 ? limit * columns : items.length;

        for (var i = 0; i < items.length; i++)
            items[i].toggleAttribute('data-grid-hidden', i >= visible);

        rootElement.toggleAttribute('data-grid-overflow', items.length > visible);
    }

    if (!rootElement.__k7GridObserver && typeof ResizeObserver === 'function') {
        rootElement.__k7GridObserver = new ResizeObserver(apply);
        rootElement.__k7GridObserver.observe(container);
    }

    apply();

    if (rootElement.__k7GridRows === 0 && rootElement.__k7GridObserver) {
        rootElement.__k7GridObserver.disconnect();
        delete rootElement.__k7GridObserver;
    }
}

export function destroy(rootElement) {
    if (rootElement && rootElement.__k7GridObserver) {
        rootElement.__k7GridObserver.disconnect();
        delete rootElement.__k7GridObserver;
    }

    if (rootElement && rootElement.__embla) {
        rootElement.__embla.destroy();
        delete rootElement.__embla;
        delete rootElement.__k7RestoreCarousel;
        delete rootElement.__k7Snap;
    }
}
