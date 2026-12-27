var MAX_DOT_SLOTS = 7;

function invokeDotNet(dotnetRef, methodName, ...args) {
    if (!dotnetRef)
        return;

    dotnetRef.invokeMethodAsync(methodName, ...args).catch(function (error) {
        var message = error?.message ?? String(error);
        if (message.includes('DotNetObjectReference') || message.includes('tracked object with id'))
            return;
    });
}

export function init(rootElement, dotNetRef) {
    if (!rootElement || rootElement.__vcarousel) return;

    var viewportNode = rootElement.querySelector('[data-vcarousel-viewport]');
    if (!viewportNode) return;

    var containerNode = viewportNode.firstElementChild;
    if (!containerNode) return;

    var paginationNode = rootElement.querySelector('[data-vcarousel-pagination]');
    var dotsNode = rootElement.querySelector('[data-vcarousel-dots]');
    var chevronUpNode = rootElement.querySelector('[data-vcarousel-chevron-up]');
    var chevronDownNode = rootElement.querySelector('[data-vcarousel-chevron-down]');
    var initialAttr = parseInt(rootElement.getAttribute('data-vcarousel-initial'), 10);
    var currentIndex = Number.isFinite(initialAttr) && initialAttr > 0 ? initialAttr : 0;
    var currentSlideEl = null;
    var userMoved = false;
    var hadFocusInside = false;
    var restoreFocusAfterLayout = false;
    var pendingForceRelayout = false;
    var scrollAnim = null;
    var lastFocusedPerSlide = {};
    var resizeObserver = null;
    var mutationObserver = null;
    var relayoutTimer = null;
    var knownSlides = Array.prototype.slice.call(containerNode.children);

    function easeOutCubic(t) {
        return 1 - Math.pow(1 - t, 3);
    }

    function smoothScrollTo(targetY, duration) {
        if (scrollAnim) cancelAnimationFrame(scrollAnim);
        var startY = viewportNode.scrollTop;
        var diff = targetY - startY;
        if (Math.abs(diff) < 1) {
            scrollAnim = null;
            return;
        }
        var startTime = null;
        duration = duration || 280;

        function step(timestamp) {
            if (!startTime) startTime = timestamp;
            var elapsed = timestamp - startTime;
            var progress = Math.min(elapsed / duration, 1);
            viewportNode.scrollTop = startY + diff * easeOutCubic(progress);
            if (progress < 1) {
                scrollAnim = requestAnimationFrame(step);
            } else {
                scrollAnim = null;
                viewportNode.scrollTop = targetY;
            }
        }
        scrollAnim = requestAnimationFrame(step);
    }

    function clearSlideStyles(slide) {
        slide.style.maskImage = '';
        slide.style.webkitMaskImage = '';
        slide.style.opacity = '';
    }

    function setReady(isReady) {
        if (isReady) {
            rootElement.setAttribute('data-vcarousel-ready', '');
        } else {
            rootElement.removeAttribute('data-vcarousel-ready');
        }
    }

    // Middle of the picture of a row (poster, cover, still), from the top of the row. The text
    // under the picture does not count. -1 when the row has no card yet.
    function visualCenter(slide) {
        var item = slide.querySelector('[data-carousel-item]:not([data-carousel-loop-back])');
        if (!item) return -1;

        var visual = item.querySelector('.media-card-container, .music-radio-presets__container') || item;
        var rect = visual.getBoundingClientRect();
        var height = rect.height;
        // A placeholder keeps the room of the text in its bottom padding.
        if (visual === item) height -= parseFloat(getComputedStyle(item).paddingBottom) || 0;
        if (height <= 0) return -1;

        return rect.top - slide.getBoundingClientRect().top + height / 2;
    }

    // Rows hold pictures of different heights (posters, square covers, wide stills). They all
    // sit on one line, the middle of the tallest picture, and the pagination sits on that line
    // too: shorter rows are pushed down by a top padding.
    function alignVisuals(slides) {
        var centers = [];
        var line = -1;
        for (var i = 0; i < slides.length; i++) {
            centers[i] = visualCenter(slides[i]);
            line = Math.max(line, centers[i]);
        }

        for (var j = 0; j < slides.length; j++) {
            var shift = centers[j] >= 0 ? line - centers[j] : 0;
            if (shift < 0.5) continue;
            var own = parseFloat(getComputedStyle(slides[j]).paddingTop) || 0;
            slides[j].style.paddingTop = (own + shift) + 'px';
        }

        if (paginationNode)
            paginationNode.style.top = line >= 0 ? Math.round(viewportNode.offsetTop + line) + 'px' : '';
    }

    function normalizeSlideHeights() {
        var slides = containerNode.children;
        if (resizeObserver) {
            resizeObserver.disconnect();
        }

        for (var i = 0; i < slides.length; i++) {
            slides[i].style.minHeight = '';
            slides[i].style.paddingTop = '';
        }

        alignVisuals(slides);

        var maxH = 0;
        for (var j = 0; j < slides.length; j++) {
            maxH = Math.max(maxH, slides[j].offsetHeight);
        }

        for (var k = 0; k < slides.length; k++) {
            slides[k].style.minHeight = maxH > 0 ? maxH + 'px' : '';
        }

        // A zero measure (row mid-removal) must not drop the viewport to auto height.
        // Auto height makes scrollHeight match the client and D-pad scroll becomes a no-op.
        viewportNode.style.height = maxH > 0 ? maxH + 'px' : viewportNode.style.height;

        requestAnimationFrame(function () {
            if (resizeObserver && rootElement.__vcarousel) {
                resizeObserver.observe(containerNode);
            }
        });

        return maxH;
    }

    function buildDotModel(count, activeIdx) {
        if (count <= 1) return [];

        if (count <= MAX_DOT_SLOTS) {
            var all = [];
            for (var i = 0; i < count; i++) {
                all.push({ type: 'dot', index: i, active: i === activeIdx });
            }
            return all;
        }

        var topOverflow = false;
        var bottomOverflow = false;
        var start;
        var end;

        var bothBarsSize = MAX_DOT_SLOTS - 2;
        start = activeIdx - Math.floor(bothBarsSize / 2);
        end = start + bothBarsSize - 1;

        if (start < 0) {
            start = 0;
            end = bothBarsSize - 1;
        }
        if (end >= count) {
            end = count - 1;
            start = count - bothBarsSize;
        }

        topOverflow = start > 0;
        bottomOverflow = end < count - 1;

        if (!topOverflow && bottomOverflow) {
            var oneBarSize = MAX_DOT_SLOTS - 1;
            start = 0;
            end = Math.min(count - 1, oneBarSize - 1);
            bottomOverflow = end < count - 1;
        } else if (topOverflow && !bottomOverflow) {
            var oneBarSizeEnd = MAX_DOT_SLOTS - 1;
            end = count - 1;
            start = Math.max(0, count - oneBarSizeEnd);
            topOverflow = start > 0;
        }

        var model = [];
        if (topOverflow) {
            model.push({ type: 'overflow' });
        }
        for (var j = start; j <= end; j++) {
            model.push({ type: 'dot', index: j, active: j === activeIdx });
        }
        if (bottomOverflow) {
            model.push({ type: 'overflow' });
        }
        return model;
    }

    function updatePagination(activeIdx) {
        if (!paginationNode || !dotsNode) return;

        var count = containerNode.children.length;
        var model = buildDotModel(count, activeIdx);

        if (model.length === 0) {
            paginationNode.hidden = true;
            dotsNode.replaceChildren();
            if (chevronUpNode) chevronUpNode.hidden = true;
            if (chevronDownNode) chevronDownNode.hidden = true;
            return;
        }

        paginationNode.hidden = false;

        if (chevronUpNode) {
            chevronUpNode.hidden = activeIdx <= 0;
        }
        if (chevronDownNode) {
            chevronDownNode.hidden = activeIdx >= count - 1;
        }

        var existing = dotsNode.children;
        var needRebuild = existing.length !== model.length;
        if (!needRebuild) {
            for (var i = 0; i < model.length; i++) {
                var isOverflow = existing[i].classList.contains('vertical-carousel__dot--overflow');
                if ((model[i].type === 'overflow') !== isOverflow) {
                    needRebuild = true;
                    break;
                }
            }
        }

        if (needRebuild) {
            var frag = document.createDocumentFragment();
            for (var k = 0; k < model.length; k++) {
                var el = document.createElement('span');
                el.className = 'vertical-carousel__dot';
                if (model[k].type === 'overflow') {
                    el.classList.add('vertical-carousel__dot--overflow');
                } else if (model[k].active) {
                    el.classList.add('vertical-carousel__dot--active');
                }
                frag.appendChild(el);
            }
            dotsNode.replaceChildren(frag);
            return;
        }

        for (var n = 0; n < model.length; n++) {
            existing[n].classList.toggle(
                'vertical-carousel__dot--active',
                model[n].type === 'dot' && model[n].active);
        }
    }

    function readInitialIndex() {
        var raw = parseInt(rootElement.getAttribute('data-vcarousel-initial'), 10);
        return Number.isFinite(raw) && raw > 0 ? raw : 0;
    }

    function notifyActiveRow(activeIdx, fromUser) {
        if (currentIndex === activeIdx)
            return;
        currentIndex = activeIdx;
        if (!fromUser)
            return;
        userMoved = true;
        invokeDotNet(dotNetRef, 'OnActiveRowChanged', activeIdx);
    }

    function updateSlides(activeIdx, fromUser) {
        var slides = containerNode.children;
        for (var i = 0; i < slides.length; i++) {
            clearSlideStyles(slides[i]);
        }
        notifyActiveRow(activeIdx, fromUser);
        updatePagination(activeIdx);
    }

    function scrollToSlide(idx, instant, fromUser) {
        var slides = containerNode.children;
        if (idx < 0 || idx >= slides.length) return;
        var slide = slides[idx];
        currentSlideEl = slide;
        var targetY = slide.offsetTop;
        if (instant) {
            if (scrollAnim) cancelAnimationFrame(scrollAnim);
            scrollAnim = null;
            viewportNode.scrollTop = targetY;
        } else {
            smoothScrollTo(targetY, 280);
        }
        updateSlides(idx, fromUser);
    }

    function getSlideIndex(target) {
        if (!containerNode) return -1;
        var node = target;
        while (node && node !== containerNode && node !== rootElement) {
            if (node.parentElement === containerNode) {
                var children = containerNode.children;
                for (var i = 0; i < children.length; i++) {
                    if (children[i] === node) return i;
                }
                return -1;
            }
            node = node.parentElement;
        }
        return -1;
    }

    function onFocusIn(e) {
        var idx = getSlideIndex(e.target);
        if (idx >= 0) {
            hadFocusInside = true;
            lastFocusedPerSlide[idx] = e.target;
            currentSlideEl = containerNode.children[idx] || currentSlideEl;
            if (idx !== currentIndex) {
                scrollToSlide(idx, false, true);
            }
        }
    }

    function onFocusOut(e) {
        var next = e.relatedTarget;
        if (next && !rootElement.contains(next))
            hadFocusInside = false;
    }

    function focusableInSlide(slide, idx) {
        var remembered = lastFocusedPerSlide[idx];
        if (remembered && remembered.isConnected && slide.contains(remembered))
            return remembered;
        return slide.querySelector('.focusable');
    }

    function onKeyDown(e) {
        if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;

        var idx = getSlideIndex(e.target);
        if (idx < 0) return;

        var step = e.key === 'ArrowUp' ? -1 : 1;
        var slides = containerNode.children;
        var targetIdx = idx + step;
        while (targetIdx >= 0 && targetIdx < slides.length && !focusableInSlide(slides[targetIdx], targetIdx))
            targetIdx += step;

        if (targetIdx < 0)
            return;

        if (targetIdx >= slides.length) {
            e.preventDefault();
            e.stopPropagation();
            return;
        }

        e.preventDefault();
        e.stopPropagation();

        var target = focusableInSlide(slides[targetIdx], targetIdx);
        if (target)
            target.focus({ preventScroll: true });
    }

    rootElement.addEventListener('focusin', onFocusIn, true);
    rootElement.addEventListener('focusout', onFocusOut, true);
    rootElement.addEventListener('keydown', onKeyDown, true);

    function shouldRestoreFeedFocus(detachedSlide) {
        if (!hadFocusInside) return false;
        if (document.querySelector('.k7-menu-dropdown--open, .k7-dialog-backdrop'))
            return false;
        var active = document.activeElement;
        if (!active || !active.isConnected || active === document.body || active === document.documentElement)
            return true;
        return !!(detachedSlide && detachedSlide.contains(active));
    }

    function remapFocusMemory() {
        var slides = containerNode.children;
        var remapped = {};
        var keys = Object.keys(lastFocusedPerSlide);
        for (var s = 0; s < slides.length; s++) {
            for (var k = 0; k < keys.length; k++) {
                var el = lastFocusedPerSlide[keys[k]];
                if (el && el.isConnected && slides[s].contains(el)) {
                    remapped[s] = el;
                    break;
                }
            }
        }
        lastFocusedPerSlide = remapped;
    }

    function focusNearestVisibleSlide(preferredIdx) {
        var slides = containerNode.children;
        if (slides.length === 0) return -1;

        var start = Math.min(Math.max(preferredIdx, 0), slides.length - 1);
        var order = [start];
        for (var d = 1; d < slides.length; d++) {
            if (start + d < slides.length) order.push(start + d);
            if (start - d >= 0) order.push(start - d);
        }

        for (var i = 0; i < order.length; i++) {
            var slideIdx = order[i];
            var target = focusableInSlide(slides[slideIdx], slideIdx);
            if (!target) continue;
            currentIndex = slideIdx;
            currentSlideEl = slides[slideIdx];
            target.focus({ preventScroll: true });
            return slideIdx;
        }

        return -1;
    }

    function noteStructureChange() {
        var slides = containerNode.children;
        var detached = currentSlideEl;
        var removedCurrent = !!(detached && detached.parentElement !== containerNode);

        if (!removedCurrent && detached) {
            for (var i = 0; i < slides.length; i++) {
                if (slides[i] === detached) {
                    currentIndex = i;
                    break;
                }
            }
        } else {
            if (slides.length === 0)
                currentIndex = 0;
            else if (currentIndex > slides.length - 1)
                currentIndex = slides.length - 1;
            else if (currentIndex < 0)
                currentIndex = 0;

            currentSlideEl = slides.length > 0 ? slides[currentIndex] : null;
            if (removedCurrent && shouldRestoreFeedFocus(detached))
                restoreFocusAfterLayout = true;
        }

        remapFocusMemory();

        // Placeholders replaced by the real rows: measure now, before the browser paints them
        // at the height of the placeholders. Other changes wait for the debounced pass.
        var swapped = slides.length > 0 && !knownSlides.some(function (slide) {
            return slide.parentElement === containerNode;
        });
        knownSlides = Array.prototype.slice.call(slides);
        if (swapped)
            relayoutViewport(true, true);

        scheduleRelayout(true, true);
    }

    function relayoutViewport(instant, force) {
        if (scrollAnim && !force) {
            if (instant) return;
        }
        if (force && scrollAnim) {
            cancelAnimationFrame(scrollAnim);
            scrollAnim = null;
        }

        containerNode.style.paddingTop = '';
        containerNode.style.paddingBottom = '';
        var slides = containerNode.children;
        if (slides.length === 0) {
            viewportNode.style.height = '';
            updatePagination(0);
            setReady(false);
            currentSlideEl = null;
            restoreFocusAfterLayout = false;
            return;
        }

        // Size the viewport before revealing siblings to avoid a multi-row flash.
        var needsReveal = !rootElement.hasAttribute('data-vcarousel-ready');
        normalizeSlideHeights();
        if (needsReveal) {
            setReady(true);
            normalizeSlideHeights();
        }

        if (!userMoved) {
            var initialIdx = readInitialIndex();
            if (initialIdx > currentIndex)
                currentIndex = initialIdx;
        }

        var idx = Math.min(Math.max(currentIndex, 0), slides.length - 1);
        var restore = restoreFocusAfterLayout;
        restoreFocusAfterLayout = false;
        scrollToSlide(idx, !!(instant || force));
        if (!restore) return;

        var focusedIdx = focusNearestVisibleSlide(idx);
        if (focusedIdx >= 0)
            scrollToSlide(focusedIdx, true);
    }

    function layoutSlides() {
        relayoutViewport(false);
    }

    function scheduleRelayout(instant, force) {
        if (relayoutTimer) {
            clearTimeout(relayoutTimer);
            relayoutTimer = null;
        }

        if (force)
            pendingForceRelayout = true;

        // Child carousels remount skeleton->content without changing slide count;
        // debounce so Blazor multi-pass renders coalesce into one measure.
        relayoutTimer = setTimeout(function () {
            relayoutTimer = null;
            var useForce = pendingForceRelayout;
            pendingForceRelayout = false;
            if (scrollAnim && instant && !useForce) return;
            relayoutViewport(!!instant, useForce);
        }, 50);
    }

    function onWindowResize() {
        if (scrollAnim) return;
        relayoutViewport(true);
    }

    window.addEventListener('resize', onWindowResize);

    resizeObserver = typeof ResizeObserver !== 'undefined'
        ? new ResizeObserver(function () {
            if (scrollAnim) return;
            scheduleRelayout(true);
        })
        : null;

    if (resizeObserver) {
        resizeObserver.observe(containerNode);
    }

    mutationObserver = typeof MutationObserver !== 'undefined'
        ? new MutationObserver(function () {
            noteStructureChange();
        })
        : null;

    if (mutationObserver) {
        mutationObserver.observe(containerNode, { childList: true });
    }

    requestAnimationFrame(function () {
        requestAnimationFrame(layoutSlides);
    });

    rootElement.__vcarousel = {
        currentIndex: function () { return currentIndex; },
        scrollTo: scrollToSlide,
        refresh: layoutSlides,
        scheduleRefresh: function () { scheduleRelayout(true); },
        cleanup: function () {
            rootElement.removeEventListener('focusin', onFocusIn, true);
            rootElement.removeEventListener('focusout', onFocusOut, true);
            rootElement.removeEventListener('keydown', onKeyDown, true);
            window.removeEventListener('resize', onWindowResize);
            if (relayoutTimer) clearTimeout(relayoutTimer);
            if (scrollAnim) cancelAnimationFrame(scrollAnim);
            if (resizeObserver) resizeObserver.disconnect();
            if (mutationObserver) mutationObserver.disconnect();
        }
    };
}

export function scrollNext(rootElement) {
    if (!rootElement || !rootElement.__vcarousel) return;
    var containerNode = rootElement.querySelector('[data-vcarousel-viewport]').firstElementChild;
    var idx = Math.min(rootElement.__vcarousel.currentIndex() + 1, containerNode.children.length - 1);
    rootElement.__vcarousel.scrollTo(idx, false);
}

export function scrollPrev(rootElement) {
    if (!rootElement || !rootElement.__vcarousel) return;
    var idx = Math.max(rootElement.__vcarousel.currentIndex() - 1, 0);
    rootElement.__vcarousel.scrollTo(idx, false);
}

export function scrollTo(rootElement, index) {
    if (!rootElement || !rootElement.__vcarousel) return;
    rootElement.__vcarousel.scrollTo(index, true);
}

export function reInit(rootElement) {
    destroy(rootElement);
    init(rootElement);
}

export function refresh(rootElement) {
    if (rootElement?.__vcarousel?.scheduleRefresh) {
        rootElement.__vcarousel.scheduleRefresh();
        return;
    }

    if (rootElement?.__vcarousel?.refresh) {
        rootElement.__vcarousel.refresh();
    }
}

export function getSlideCount(rootElement) {
    if (!rootElement) return 0;
    var viewportNode = rootElement.querySelector('[data-vcarousel-viewport]');
    if (!viewportNode?.firstElementChild) return 0;
    return viewportNode.firstElementChild.children.length;
}

export function destroy(rootElement) {
    if (rootElement && rootElement.__vcarousel) {
        rootElement.__vcarousel.cleanup();
        delete rootElement.__vcarousel;
        rootElement.removeAttribute('data-vcarousel-ready');
    }
}
