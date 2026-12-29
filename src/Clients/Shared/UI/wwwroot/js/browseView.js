let _observers = new Map();
let _sentinelObserver = null;
let _sentinelPending = false;
let _gridKeyHandlers = new Map();
let _viewportObservers = new Map();

function invokeDotNet(dotnetRef, methodName, ...args) {
    if (!dotnetRef) {
        return Promise.resolve();
    }

    return dotnetRef.invokeMethodAsync(methodName, ...args).catch(error => {
        const message = error?.message ?? String(error);
        if (message.includes("DotNetObjectReference") || message.includes("tracked object with id")) {
            return;
        }

        throw error;
    });
}

export function isMobileViewport() {
    return window.innerWidth < 600;
}

export function observeViewport(dotnetRef) {
    if (_viewportObservers.has(dotnetRef)) {
        return isMobileViewport();
    }

    const handler = () => {
        invokeDotNet(dotnetRef, "OnViewportChanged", isMobileViewport());
    };

    window.addEventListener("resize", handler);
    _viewportObservers.set(dotnetRef, handler);

    return isMobileViewport();
}

export function disposeViewport(dotnetRef) {
    if (!dotnetRef) {
        return;
    }

    const handler = _viewportObservers.get(dotnetRef);
    if (handler) {
        window.removeEventListener("resize", handler);
        _viewportObservers.delete(dotnetRef);
    }
}

export function getSettings(key) {
    try {
        const raw = localStorage.getItem("browseView." + key);
        return raw ? JSON.parse(raw) : null;
    } catch {
        return null;
    }
}

export function saveSettings(key, settings) {
    try {
        localStorage.setItem("browseView." + key, JSON.stringify(settings));
    } catch {
    }
}

const ReducedBarPx = 72;

// The height tells a short screen, which gets smaller tiles. Under the header of a collection the
// grid is short on any screen, and grows once the header is reduced: count the height it has then,
// so the tiles have the size of the library and the columns do not change while scrolling.
function gridHeight(element, height) {
    const shell = element.closest(".list-page-shell");
    return Math.floor(shell ? Math.max(height, shell.clientHeight - ReducedBarPx) : height);
}

export function observeContainerWidth(element, dotnetRef) {
    if (!(element instanceof Element) || _observers.has(element)) return 0;

    const observer = new ResizeObserver(entries => {
        for (const entry of entries) {
            const width = Math.floor(entry.contentRect.width);
            const height = gridHeight(element, entry.contentRect.height);
            invokeDotNet(dotnetRef, "OnContainerWidthChanged", width, height);
        }
    });

    observer.observe(element);

    let nearEndPending = false;
    const onScroll = () => {
        const threshold = Math.max(element.clientHeight * 0.6, 480);
        if (element.scrollHeight - element.scrollTop - element.clientHeight > threshold)
            return;
        if (nearEndPending)
            return;
        nearEndPending = true;
        invokeDotNet(dotnetRef, "OnVirtualScrollNearEnd").finally(() => {
            nearEndPending = false;
        });
    };
    element.addEventListener('scroll', onScroll, { passive: true });
    _observers.set(element, { resize: observer, onScroll });

    const style = getComputedStyle(element);
    return Math.floor(element.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight));
}

export function dispose(element) {
    const entry = _observers.get(element);
    if (!entry)
        return;

    if (typeof entry.disconnect === 'function') {
        entry.disconnect();
    } else {
        if (entry.resize)
            entry.resize.disconnect();
        if (entry.onScroll)
            element.removeEventListener('scroll', entry.onScroll);
    }
    _observers.delete(element);
}

export function scrollTo(element, scrollTop) {
    if (!(element instanceof Element)) return;
    element.scrollTo({ top: scrollTop, behavior: 'instant' });
}

export function observeSentinel(element, dotnetRef) {
    if (!(element instanceof Element)) return;

    // Disconnect previous sentinel observer if any
    if (_sentinelObserver) {
        _sentinelObserver.disconnect();
        _sentinelObserver = null;
    }

    _sentinelPending = false;
    _sentinelObserver = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (entry.isIntersecting && !_sentinelPending) {
                _sentinelPending = true;
                invokeDotNet(dotnetRef, "OnSentinelVisible").finally(() => {
                    _sentinelPending = false;
                });
            }
        }
    }, { rootMargin: "200px" });

    _sentinelObserver.observe(element);
}

export function disposeSentinel() {
    if (_sentinelObserver) {
        _sentinelObserver.disconnect();
        _sentinelObserver = null;
    }
}

const VIRTUAL_ROW_SELECTOR = [
    '.k7-virtual-grid-row',
    '.k7-virtual-list-item',
    '.k7-virtual-list-placeholder',
    'tr.k7-data-table-row',
    'tr.k7-data-table-placeholder',
    'tr.browse-view-table-row',
    'tr.k7-table-row'
].join(', ');

const VIRTUAL_PLACEHOLDER_FOCUS_SELECTOR = [
    '.k7-virtual-grid-placeholder-focus',
    '.k7-virtual-list-placeholder-focus',
    'tr.k7-data-table-placeholder'
].join(', ');

// A row that never mounts (network) must not lock the grid: presses move again after this.
const PENDING_ROW_HOLD_MS = 700;
// A held key counts as released when no repeat came for this long.
const GLIDE_SETTLE_MS = 250;
// Share of the remaining distance the glide covers per frame (eases into each new row).
const GLIDE_EASE = 0.3;
// Titles asked of .NET at most this often while gliding (it also fetches those pages).
const GLIDE_LABELS_MS = 200;
// Glide speed ramps with the hold, like the seekbar: Android repeats about 20 times a
// second. Until GLIDE_SLOW_MS one row every other repeat (aim at a near letter), then one
// row per repeat, and after GLIDE_FAST_MS two rows per repeat (long libraries).
const GLIDE_SLOW_MS = 1000;
const GLIDE_FAST_MS = 3000;
// The grid behind the glide gets this long to mount and focus the row reached.
const GLIDE_REVEAL_TIMEOUT_MS = 2000;
// Time left to a row that is already mounted to take the focus by itself.
const GLIDE_MOUNTED_MS = 200;
// A page whose header folds on scroll (collections, playlists) hides the jump index until it
// has folded, and the grid does not scroll during a glide: the held key first moves row by
// row until the index shows, for this long at most.
const GLIDE_INDEX_WAIT_MS = 800;
const VIRTUAL_BROWSE_ROOT_SELECTOR = '.k7-virtual-grid, .k7-virtual-list, .k7-data-table-scroll, .browse-view-table, .k7-table-wrap';

function isTransientFocus(el) {
    return !el || !el.isConnected
        || el === document.body
        || el === document.documentElement;
}

function isInVirtualBrowse(el) {
    return !!(el && el.closest && el.closest(VIRTUAL_BROWSE_ROOT_SELECTOR));
}

// Parked hub pages and inactive browse surfaces stay in the DOM. Their key
// handlers must not swallow Up/Down while focus is on the navbar or filters.
function isGridKeyNavEligible(scrollRoot) {
    if (!(scrollRoot instanceof Element) || !scrollRoot.isConnected)
        return false;
    if (scrollRoot.closest('[inert]'))
        return false;
    const page = scrollRoot.closest('.feed-hub-page');
    if (page && !page.classList.contains('feed-hub-page--active'))
        return false;
    if (scrollRoot.closest('.browse-view-surface.is-inactive'))
        return false;
    return true;
}

function getGridColumnCount(scrollRoot, fallback) {
    const row = scrollRoot.querySelector('.k7-virtual-grid-row');
    if (!row) return fallback || 1;
    const focusables = row.querySelectorAll('.focusable');
    if (focusables.length > 0) return focusables.length;
    return row.querySelectorAll(':scope > *').length || fallback || 1;
}

/**
 * Keyboard scrubbing for virtualized grids/lists/tables:
 * - own ArrowUp/Down so spatial nav cannot escape to the navbar / jump-index
 * - D-pad Up/Down walks the logical catalog (row index), not only DOM neighbors
 * - Virtualize mounts a window around that index; unloaded slots are empty tiles
 * - never steal focus to the last loaded row when a later window mounts
 * - leave the grid on Up only when scrollTop is already at the top
 * - do not capture Up/Down while focus is on the navbar or filter bar
 * - recover focus when Virtualize replaces a focused node
 * - ArrowRight still reaches jump-index via spatial nav
 */
export function initVirtualKeyNav(scrollRoot, itemHeight, options = {}) {
    if (!(scrollRoot instanceof Element) || _gridKeyHandlers.has(scrollRoot)) return;

    const getColumns = typeof options.getColumns === 'function'
        ? options.getColumns
        : () => 1;
    const focusableSelector = options.focusableSelector || '.focusable';
    // A table: lines instead of tiles, under a header that stays at the top of the scroller.
    const lines = options.lines === true;
    const headHeight = () => {
        const head = lines ? scrollRoot.querySelector('thead') : null;
        return head ? head.offsetHeight : 0;
    };

    let itemHeightPx = itemHeight;
    let _colCount = 0;
    let _lastCol = 0;
    let _logicalRow = 0;
    let _totalRows = 0;
    let _recovering = false;
    let _waitingForRow = false;
    // When the current wait began: a held or spammed key does not move again before the
    // pending row has taken focus (see handleVerticalArrow).
    let _waitingSince = 0;
    let _stepFramePending = false;
    let _pendingDir = 'down';
    let _leaveGridOnPurpose = false;
    let _lastFocusTop = 0;
    let _pendingSlotTop = 0;
    let _userScrollTop = 0;

    function getRows() {
        return Array.from(scrollRoot.querySelectorAll(VIRTUAL_ROW_SELECTOR));
    }

    function getRowFocusables(row) {
        if (!row) return [];
        const nested = Array.from(row.querySelectorAll(focusableSelector));
        if (row.matches && row.matches(focusableSelector))
            return [row, ...nested];
        return nested;
    }

    function isPlaceholder(el) {
        return !!(el && el.matches && el.matches(VIRTUAL_PLACEHOLDER_FOCUS_SELECTOR));
    }

    function isGridAtTop() {
        return scrollRoot.scrollTop <= 2;
    }

    function isRowVisible(row) {
        if (!row) return false;
        const rootRect = scrollRoot.getBoundingClientRect();
        const rect = row.getBoundingClientRect();
        return rect.bottom > rootRect.top + 8 && rect.top < rootRect.bottom - 8;
    }

    function clampSlotTop(top) {
        const rootRect = scrollRoot.getBoundingClientRect();
        const minTop = rootRect.top + 8;
        const maxTop = rootRect.bottom - Math.min(itemHeightPx, rootRect.height) - 8;
        if (maxTop <= minTop)
            return (rootRect.top + rootRect.bottom - itemHeightPx) / 2;
        return Math.max(minTop, Math.min(top, maxTop));
    }

    function capturePendingSlot(direction, fromRow) {
        const rootRect = scrollRoot.getBoundingClientRect();
        if (fromRow && isRowVisible(fromRow)) {
            const top = fromRow.getBoundingClientRect().top;
            _pendingSlotTop = direction === 'down'
                ? top + itemHeightPx
                : top - itemHeightPx;
            return;
        }

        if (direction === 'down')
            _pendingSlotTop = rootRect.bottom - itemHeightPx - 8;
        else
            _pendingSlotTop = rootRect.top + 8;
        _pendingSlotTop = clampSlotTop(_pendingSlotTop);
    }

    function focusElement(el) {
        if (!el) return false;
        _recovering = true;
        el.focus({ preventScroll: true });
        _recovering = false;
        if (document.activeElement !== el)
            return false;
        _lastFocusTop = el.getBoundingClientRect().top;
        return true;
    }

    function rowNearestFocus(rows) {
        if (rows.length === 0) return null;
        let best = rows[0];
        let bestDist = Infinity;
        for (let i = 0; i < rows.length; i++) {
            const dist = Math.abs(rows[i].getBoundingClientRect().top - _lastFocusTop);
            if (dist < bestDist) {
                bestDist = dist;
                best = rows[i];
            }
        }
        return best;
    }

    function rememberUserScroll() {
        _userScrollTop = scrollRoot.scrollTop;
    }

    function restoreUserScroll() {
        if (Math.abs(scrollRoot.scrollTop - _userScrollTop) > 2)
            scrollRoot.scrollTop = _userScrollTop;
    }

    function focusColInRow(row, col) {
        const cells = getRowFocusables(row);
        if (cells.length === 0) return false;
        const idx = Math.max(0, Math.min(col, cells.length - 1));
        _lastCol = idx;
        return focusElement(cells[idx]);
    }

    function scrollRowIntoView(row, direction) {
        if (!row) return;
        const rowRect = row.getBoundingClientRect();
        const rootRect = scrollRoot.getBoundingClientRect();
        const inView = rowRect.top >= rootRect.top - 2 && rowRect.bottom <= rootRect.bottom + 2;
        if (inView)
            return;

        if (scrollRoot.scrollHeight <= scrollRoot.clientHeight + 2) {
            row.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            return;
        }

        if (direction === 'down') {
            const bottomEdge = rowRect.bottom - rootRect.top + scrollRoot.scrollTop;
            const targetScroll = bottomEdge - scrollRoot.clientHeight + 8;
            if (targetScroll > scrollRoot.scrollTop) {
                scrollRoot.scrollTop = targetScroll;
                rememberUserScroll();
            }
        } else {
            const topEdge = rowRect.top - rootRect.top + scrollRoot.scrollTop;
            const targetScroll = topEdge - 8;
            if (targetScroll < scrollRoot.scrollTop) {
                scrollRoot.scrollTop = Math.max(0, targetScroll);
                rememberUserScroll();
            }
        }
    }

    function nudgeScroll(direction) {
        const maxScroll = Math.max(0, scrollRoot.scrollHeight - scrollRoot.clientHeight);
        const delta = Math.max(itemHeightPx, 24);
        if (direction === 'down') {
            scrollRoot.scrollTop = Math.min(maxScroll, scrollRoot.scrollTop + delta);
        } else {
            scrollRoot.scrollTop = Math.max(0, scrollRoot.scrollTop - delta);
        }
        rememberUserScroll();
    }

    function requestAdjacentRow(direction, col, fromRow) {
        _waitingForRow = true;
        _waitingSince = performance.now();
        _pendingDir = direction;
        _lastCol = col;
        capturePendingSlot(direction, fromRow);
        if (tryFulfillPendingFocus())
            return;

        if (direction === 'down')
            nudgeScroll('down');
        else
            nudgeScroll('up');
        requestAnimationFrame(() => tryFulfillPendingFocus());
    }

    function isEligiblePendingRow(row, activeRow) {
        if (!isRowVisible(row))
            return false;
        if (!activeRow)
            return true;
        const rowTop = row.getBoundingClientRect().top;
        const activeTop = activeRow.getBoundingClientRect().top;
        if (_pendingDir === 'down')
            return rowTop > activeTop + 8;
        return rowTop < activeTop - 8;
    }

    function hasLogicalRows() {
        return !!scrollRoot.querySelector('[data-grid-row]');
    }

    function readLogicalRow(row) {
        if (!row) return _logicalRow;
        const raw = row.getAttribute('data-grid-row');
        const n = raw == null ? NaN : parseInt(raw, 10);
        return Number.isFinite(n) ? n : _logicalRow;
    }

    function findRowByLogical(index) {
        return scrollRoot.querySelector('[data-grid-row="' + index + '"]');
    }

    function scrollToLogicalRow(index, direction) {
        const rowTop = Math.max(0, index * itemHeightPx);
        const viewH = scrollRoot.clientHeight - headHeight();
        const maxScroll = Math.max(0, scrollRoot.scrollHeight - viewH);
        let scrollTop = scrollRoot.scrollTop;
        const mounted = !!findRowByLogical(index);
        const goingDown = direction === 'down';

        if (!mounted) {
            // Bottom spacer can already occupy this Y while the row is not mounted.
            // Virtualize only remounts after scrollTop changes.
            const delta = Math.max(itemHeightPx, 24);
            if (goingDown) {
                const nextTop = Math.min(maxScroll, Math.max(scrollTop + delta, rowTop + itemHeightPx - viewH + 8));
                scrollTop = nextTop > scrollTop ? nextTop : Math.min(maxScroll, scrollTop + delta);
            } else if (rowTop < scrollTop) {
                scrollTop = rowTop;
            } else {
                scrollTop = Math.max(0, scrollTop - delta);
            }
        } else if (rowTop < scrollTop + 8) {
            scrollTop = rowTop;
        } else if (rowTop + itemHeightPx > scrollTop + viewH - 8) {
            scrollTop = rowTop + itemHeightPx - viewH + 8;
        }

        scrollRoot.scrollTop = Math.min(maxScroll, Math.max(0, scrollTop));
        rememberUserScroll();
    }

    function focusLogicalRow(index, col) {
        const row = findRowByLogical(index);
        if (!row) return false;
        return focusColInRow(row, col);
    }

    function isGridAtBottom() {
        const maxScroll = Math.max(0, scrollRoot.scrollHeight - scrollRoot.clientHeight);
        return scrollRoot.scrollTop >= maxScroll - 4;
    }

    function moveLogicalRow(direction, col) {
        const delta = direction === 'down' ? 1 : -1;
        const next = _logicalRow + delta;
        if (next < 0) {
            _waitingForRow = false;
            if (isGridAtTop()) {
                _leaveGridOnPurpose = true;
                return false;
            }
            return true;
        }

        if (_totalRows > 0 && next >= _totalRows) {
            if (!isGridAtBottom()) {
                _waitingForRow = true;
                _waitingSince = performance.now();
                _pendingDir = direction;
                nudgeScroll(direction);
                requestAnimationFrame(() => tryFulfillPendingFocus());
            }
            return true;
        }

        _logicalRow = next;
        _lastCol = col;
        _waitingForRow = true;
        _waitingSince = performance.now();
        _pendingDir = direction;
        scrollToLogicalRow(next, direction);
        if (focusLogicalRow(next, col)) {
            const row = findRowByLogical(next);
            scrollRowIntoView(row, direction);
            _waitingForRow = false;
            return true;
        }

        requestAnimationFrame(() => {
            if (focusLogicalRow(_logicalRow, _lastCol))
                _waitingForRow = false;
        });
        return true;
    }

    function tryFulfillPendingFocus() {
        if (!_waitingForRow) return false;

        if (hasLogicalRows()) {
            if (focusLogicalRow(_logicalRow, _lastCol)) {
                _waitingForRow = false;
                return true;
            }
            return false;
        }

        const rows = getRows();
        if (rows.length === 0)
            return false;

        const targetTop = _pendingSlotTop;
        const active = document.activeElement;
        const activeRow = active && scrollRoot.contains(active)
            ? active.closest(VIRTUAL_ROW_SELECTOR)
            : null;

        let best = null;
        let bestDist = Infinity;
        for (let i = 0; i < rows.length; i++) {
            const row = rows[i];
            if (!isEligiblePendingRow(row, activeRow))
                continue;
            const dist = Math.abs(row.getBoundingClientRect().top - targetTop);
            if (dist < bestDist) {
                bestDist = dist;
                best = row;
            }
        }

        if (!best || bestDist > itemHeightPx * 1.25)
            return false;

        if (focusColInRow(best, _lastCol)) {
            _waitingForRow = false;
            return true;
        }
        return false;
    }

    function recoverFocus() {
        if (_waitingForRow) {
            tryFulfillPendingFocus();
            return;
        }

        if (hasLogicalRows() && focusLogicalRow(_logicalRow, _lastCol))
            return;

        const rows = getRows();
        const row = rowNearestFocus(rows);
        if (!row) return;
        const dist = Math.abs(row.getBoundingClientRect().top - _lastFocusTop);
        if (dist <= itemHeightPx * 1.25) {
            focusColInRow(row, _lastCol);
            return;
        }

        _waitingForRow = true;
        _waitingSince = performance.now();
        capturePendingSlot(_pendingDir, null);
        tryFulfillPendingFocus();
    }

    // Glide: a held key moves a drawn stand-in of the grid (tiles, titles, focus ring)
    // instead of the grid. Mounting a row of MediaCards takes about 300 ms on a TV box, so a
    // held key that moved real focus stopped at every new row. The stand-in only moves
    // transforms; the grid moves once, to the row reached, when the key is released, and
    // the stand-in stays until that row has focus.
    const glideEnabled = options.glide === true;
    let _glide = null;
    let _glideWaitSince = 0;
    // Sorted by title: the stand-in shows the initial of the focused row.
    let _glideLetters = false;

    function jumpIndexElement() {
        const view = scrollRoot.closest('.browse-view');
        return view ? view.querySelector('.k7-jump-index') : null;
    }

    // Lights the jump index letter of the focused title, held or not. Set from JS (an
    // attribute Blazor does not render), so following focus costs no .NET render.
    let _jumpLetter = '';
    let _jumpLetterEl = null;
    function markJumpLetter(letter) {
        if (!_glideLetters) letter = '';
        if (letter === _jumpLetter && (!_jumpLetterEl || _jumpLetterEl.isConnected)) return;
        _jumpLetter = letter;
        if (_jumpLetterEl) _jumpLetterEl.removeAttribute('aria-current');
        _jumpLetterEl = null;
        if (!letter) return;
        const index = jumpIndexElement();
        if (!index) return;
        for (const item of index.children) {
            if (item.textContent.trim() === letter) {
                item.setAttribute('aria-current', 'true');
                _jumpLetterEl = item;
                // An index too short for every letter follows the focused title. While the index
                // itself is in use, it keeps its place.
                if (index.scrollHeight > index.clientHeight && !index.matches(':active, :focus-within'))
                    index.scrollTop = item.offsetTop - (index.clientHeight - item.offsetHeight) / 2;
                break;
            }
        }
    }

    // Lines of a table: one cell as wide as the table, the title where the table has it.
    function readLineGeometry() {
        const row = scrollRoot.querySelector('tr.k7-data-table-row[data-grid-row]');
        if (!row) return null;
        const root = scrollRoot.getBoundingClientRect();
        const head = headHeight();
        const rect = { left: root.left, top: root.top + head, width: root.width, height: root.height - head };
        const line = row.getBoundingClientRect();
        const cell = row.firstElementChild.getBoundingClientRect();
        const content = row.querySelector('.library-table-title__content');
        const jump = jumpIndexElement();
        const jumpRect = jump ? jump.getBoundingClientRect() : null;
        const scrollbar = Math.max(6, scrollRoot.offsetWidth - scrollRoot.clientWidth);
        // Up to the jump index: the lines stop short of it, and the ring of the real one, still
        // there underneath, would show past a narrower stand-in.
        const paneWidth = jumpRect && jumpRect.width > 0
            ? Math.max(0, jumpRect.left - rect.left)
            : rect.width - scrollbar;
        const left = Math.max(0, line.left - rect.left);
        return {
            rect,
            paneWidth,
            scrollbar,
            cols: 1,
            cellWidth: Math.min(line.width, paneWidth - left),
            cellLeft: () => left,
            titleLeft: (content ? content.getBoundingClientRect().left : cell.left + 12) - line.left,
            hasThumb: !!content,
            origin: line.top - rect.top + scrollRoot.scrollTop - readLogicalRow(row) * itemHeightPx,
            ratio: '1'
        };
    }

    function readGlideGeometry() {
        if (lines) return readLineGeometry();
        const rows = getRows().filter(row => row.hasAttribute('data-grid-row'));
        if (rows.length === 0) return null;
        const full = rows.reduce((best, row) =>
            row.children.length > best.children.length ? row : best, rows[0]);
        const cells = Array.from(full.children).map(cell => cell.getBoundingClientRect());
        if (cells.length === 0) return null;
        const rootRect = scrollRoot.getBoundingClientRect();
        const cols = Math.max(cells.length, getColumns(_colCount) || 1);
        const pitch = cells.length > 1 ? cells[1].left - cells[0].left : cells[0].width;
        const left0 = cells[0].left - rootRect.left;
        const fullRect = full.getBoundingClientRect();
        // The stand-in leaves the jump index uncovered: it shows the current letter.
        const jump = jumpIndexElement();
        const jumpRect = jump ? jump.getBoundingClientRect() : null;
        const scrollbar = Math.max(6, scrollRoot.offsetWidth - scrollRoot.clientWidth);
        const paneWidth = jumpRect && jumpRect.width > 0
            ? Math.max(0, jumpRect.left - rootRect.left - 8)
            : rootRect.width - scrollbar;
        return {
            rect: rootRect,
            paneWidth,
            scrollbar,
            cols,
            cellWidth: cells[0].width,
            cellLeft: (col) => left0 + col * pitch,
            // Content Y of row 0, so row n sits at origin + n * row height.
            origin: fullRect.top - rootRect.top + scrollRoot.scrollTop - readLogicalRow(full) * itemHeightPx,
            ratio: getComputedStyle(scrollRoot).getPropertyValue('--item-ratio').trim() || '2 / 3'
        };
    }

    // The stand-in lives in a shadow root, styled from app.css through ::part(). Its text
    // changes on every row: in the document, each change re-ran the page's :has() rules
    // (842 elements, 110 ms a frame on a TV box). The document's :has() never looks into it.
    function glidePart(tag, part) {
        const el = document.createElement(tag);
        el.setAttribute('part', part);
        return el;
    }

    function buildGlideLayer(geometry) {
        const layer = document.createElement('div');
        layer.className = lines ? 'k7-grid-glide k7-grid-glide--lines' : 'k7-grid-glide';
        layer.setAttribute('aria-hidden', 'true');
        const shadow = layer.attachShadow({ mode: 'open' });
        const rect = geometry.rect;
        layer.style.left = rect.left + 'px';
        layer.style.top = rect.top + 'px';
        layer.style.width = rect.width + 'px';
        layer.style.height = rect.height + 'px';
        layer.style.setProperty('--item-ratio', geometry.ratio);

        const pane = glidePart('div', 'pane');
        pane.style.width = geometry.paneWidth + 'px';
        shadow.appendChild(pane);

        const count = Math.ceil(rect.height / itemHeightPx) + 2;
        const rows = [];
        for (let r = 0; r < count; r++) {
            const rowEl = glidePart('div', 'row');
            rowEl.style.height = itemHeightPx + 'px';
            const cells = [];
            for (let c = 0; c < geometry.cols; c++) {
                const cell = glidePart('div', 'cell');
                cell.style.left = geometry.cellLeft(c) + 'px';
                cell.style.width = geometry.cellWidth + 'px';
                const tile = glidePart('div', 'tile');
                const title = glidePart('div', 'title');
                if (lines) {
                    title.style.paddingInlineStart = geometry.titleLeft + 'px';
                    if (geometry.hasThumb) {
                        const thumb = glidePart('div', 'line-thumb');
                        thumb.style.width = Math.max(0, geometry.titleLeft - 24) + 'px';
                        cell.append(thumb);
                    }
                }
                cell.append(tile, title);
                rowEl.appendChild(cell);
                cells.push({ tile, title, text: '', focused: false });
            }
            pane.appendChild(rowEl);
            rows.push({ el: rowEl, index: -1, hidden: false, cells });
        }

        // Drawn over the grid's own scrollbar, which does not move while the key is held.
        const track = glidePart('div', 'track');
        track.style.width = geometry.scrollbar + 'px';
        const thumb = glidePart('div', 'thumb');
        track.appendChild(thumb);
        shadow.appendChild(track);
        document.body.appendChild(layer);
        return { layer, rows, thumb, thumbY: -1 };
    }

    function glideTargetScroll(g) {
        const maxScroll = Math.max(0, scrollRoot.scrollHeight - scrollRoot.clientHeight);
        const target = g.geometry.origin + g.row * itemHeightPx - g.slot;
        return Math.min(maxScroll, Math.max(0, target));
    }

    function glideLabel(g, index) {
        const tile = g.labels.get(index);
        return (tile && tile.title) || '';
    }

    function glideInitial(g, index) {
        const tile = g.labels.get(index);
        return (tile && tile.initial) || '';
    }

    function drawGlide(g) {
        const target = glideTargetScroll(g);
        const diff = target - g.scroll;
        g.scroll = Math.abs(diff) < 0.5 ? target : g.scroll + diff * GLIDE_EASE;
        // At full speed the eased scroll trails the focused row by more than a screen on a
        // TV box (20 to 30 frames a second): keep that row inside the stand-in.
        const rowTop = g.geometry.origin + g.row * itemHeightPx;
        const room = g.geometry.rect.height - itemHeightPx;
        if (room > 0)
            g.scroll = Math.min(rowTop, Math.max(rowTop - room, g.scroll));

        const cols = g.geometry.cols;
        const first = Math.max(0, Math.floor((g.scroll - g.geometry.origin) / itemHeightPx) - 1);
        // Ring of row slots: a row keeps its slot (and its laid-out titles) while it is on
        // screen, so stepping one row rewrites one slot, not all of them.
        for (let k = 0; k < g.rows.length; k++) {
            const index = first + k;
            const slot = g.rows[index % g.rows.length];
            const y = g.geometry.origin + index * itemHeightPx - g.scroll;
            slot.el.style.transform = 'translate3d(0,' + y + 'px,0)';
            const hidden = _totalRows > 0 && index >= _totalRows;
            if (slot.hidden !== hidden) {
                slot.hidden = hidden;
                slot.el.part.toggle('row-hidden', hidden);
            }
            if (slot.index !== index || g.labelsChanged) {
                slot.index = index;
                for (let c = 0; c < slot.cells.length; c++) {
                    const cell = slot.cells[c];
                    const text = glideLabel(g, index * cols + c);
                    if (cell.text !== text) {
                        cell.text = text;
                        cell.title.textContent = text;
                    }
                }
            }
            for (let c = 0; c < slot.cells.length; c++) {
                const cell = slot.cells[c];
                const focused = index === g.row && c === g.col;
                if (cell.focused !== focused) {
                    cell.focused = focused;
                    cell.tile.part.toggle('tile-focus', focused);
                    cell.title.part.toggle('title-focus', focused);
                }
            }
        }
        g.labelsChanged = false;

        drawGlideThumb(g);

        // The initial of the sort title (from .NET, same letters as the jump index): the
        // displayed title of "Le ..." starts with L while the list sorts it elsewhere. A row
        // whose title is not loaded yet keeps the last letter: clearing it there made it blink
        // while the glide ran ahead of the pages.
        const initial = glideInitial(g, g.row * cols + g.col) || glideInitial(g, g.row * cols);
        if (initial)
            markJumpLetter(initial);
        return Math.abs(target - g.scroll) < 0.5;
    }

    // Same size and place as the grid's scrollbar thumb at that scroll position, so the
    // real one takes over where this one stops when the grid lands.
    function drawGlideThumb(g) {
        const height = g.geometry.rect.height;
        const content = _totalRows > 0
            ? Math.max(scrollRoot.scrollHeight, g.geometry.origin + _totalRows * itemHeightPx)
            : scrollRoot.scrollHeight;
        const maxScroll = Math.max(1, content - height);
        const thumbHeight = Math.max(24, Math.round(height * height / Math.max(height, content)));
        const y = Math.round(Math.min(1, Math.max(0, g.scroll / maxScroll)) * (height - thumbHeight));
        if (g.thumbHeight !== thumbHeight) {
            g.thumbHeight = thumbHeight;
            g.thumb.style.height = thumbHeight + 'px';
        }
        if (g.thumbY !== y) {
            g.thumbY = y;
            g.thumb.style.transform = 'translate3d(0,' + y + 'px,0)';
        }
    }

    function runGlideFrame() {
        const g = _glide;
        if (!g) return;
        drawGlide(g);
        g.frame = requestAnimationFrame(runGlideFrame);
    }

    function requestGlideLabels(g, force) {
        if (typeof options.onGlide !== 'function') return;
        const now = performance.now();
        if (!force && now - g.labelsAt < GLIDE_LABELS_MS) return;
        g.labelsAt = now;
        const cols = g.geometry.cols;
        // Reaches ahead in the direction of the glide: going up, the rows asked for must
        // be above, or the letter stayed on the last one known all the way to the top.
        const rowCount = g.rows.length + 6;
        const firstRow = Math.max(0, g.direction < 0 ? g.row - rowCount + 4 : g.row - 2);
        Promise.resolve(options.onGlide(firstRow * cols, rowCount * cols)).then(labels => {
            if (_glide !== g || !Array.isArray(labels)) return;
            for (let i = 0; i < labels.length; i++) {
                if (labels[i] && labels[i].title)
                    g.labels.set(firstRow * cols + i, labels[i]);
            }
            g.labelsChanged = true;
        }).catch(() => { });
    }

    function startGlide(focused) {
        // Everything is on screen already: the real rows take each step.
        if (scrollRoot.scrollHeight <= scrollRoot.clientHeight + 1) return false;
        const jump = jumpIndexElement();
        if (_glideLetters && jump && jump.getBoundingClientRect().width === 0) {
            const now = performance.now();
            if (!_glideWaitSince) _glideWaitSince = now;
            if (now - _glideWaitSince < GLIDE_INDEX_WAIT_MS) return false;
        }
        _glideWaitSince = 0;
        const geometry = readGlideGeometry();
        const row = focused.closest(VIRTUAL_ROW_SELECTOR);
        if (!geometry || !row) return false;
        const cells = getRowFocusables(row);
        const col = Math.max(0, cells.indexOf(focused));
        _logicalRow = readLogicalRow(row);
        _lastCol = col;
        _waitingForRow = false;
        const built = buildGlideLayer(geometry);
        _glide = {
            ...built,
            geometry,
            row: _logicalRow,
            col: Math.min(col, geometry.cols - 1),
            // The menu button of a line stays the one in hand once landed.
            landCol: lines ? col : Math.min(col, geometry.cols - 1),
            scroll: scrollRoot.scrollTop,
            // Screen offset of the focused row: the glide keeps it there.
            slot: geometry.origin + _logicalRow * itemHeightPx - scrollRoot.scrollTop,
            labels: new Map(),
            labelsChanged: false,
            labelsAt: 0,
            thumbHeight: 0,
            direction: 1,
            startedAt: performance.now(),
            repeats: 0,
            landing: false,
            settleTimer: 0,
            frame: 0
        };
        requestGlideLabels(_glide, true);
        _glide.frame = requestAnimationFrame(runGlideFrame);
        return true;
    }

    function glideRowsPerRepeat(g) {
        const held = performance.now() - g.startedAt;
        g.repeats++;
        if (held < GLIDE_SLOW_MS)
            return g.repeats % 2 === 1 ? 1 : 0;
        return held < GLIDE_FAST_MS ? 1 : 2;
    }

    function stepGlide(direction) {
        const g = _glide;
        g.landing = false;
        g.direction = direction;
        const last = _totalRows > 0 ? _totalRows - 1 : Number.MAX_SAFE_INTEGER;
        g.row = Math.min(last, Math.max(0, g.row + direction * glideRowsPerRepeat(g)));
        requestGlideLabels(g, false);
        clearTimeout(g.settleTimer);
        g.settleTimer = setTimeout(() => landGlide(g), GLIDE_SETTLE_MS);
    }

    // Key released: put the grid where the glide shows the row, then wait for that row to
    // mount and take focus before the stand-in goes.
    function landGlide(g) {
        if (_glide !== g) return;
        g.landing = true;
        const settle = () => {
            if (_glide !== g || !g.landing) return;
            if (Math.abs(glideTargetScroll(g) - g.scroll) >= 0.5) {
                requestAnimationFrame(settle);
                return;
            }
            _logicalRow = g.row;
            _lastCol = g.landCol;
            _pendingDir = 'down';
            _waitingForRow = true;
            _waitingSince = performance.now();
            scrollRoot.scrollTop = g.scroll;
            rememberUserScroll();
            requestGlideLabels(g, true);
            g.landedAt = performance.now();
            requestAnimationFrame(revealWhenReady);
        };
        const revealWhenReady = () => {
            if (_glide !== g || !g.landing) return;
            const row = findRowByLogical(g.row);
            const active = document.activeElement;
            let ready = row && active && row.contains(active);
            // The row was already there: no mount will come to give it the focus.
            if (row && !ready && performance.now() - g.landedAt > GLIDE_MOUNTED_MS) {
                const cells = getRowFocusables(row);
                const cell = cells[Math.min(g.landCol, cells.length - 1)];
                if (cell) {
                    _waitingForRow = false;
                    cell.focus({ preventScroll: true });
                    ready = row.contains(document.activeElement);
                }
            }
            if (!ready && performance.now() - g.landedAt < GLIDE_REVEAL_TIMEOUT_MS) {
                requestAnimationFrame(revealWhenReady);
                return;
            }
            endGlide();
        };
        settle();
    }

    function endGlide() {
        const g = _glide;
        if (!g) return;
        _glide = null;
        clearTimeout(g.settleTimer);
        cancelAnimationFrame(g.frame);
        g.layer.classList.add('k7-grid-glide--leaving');
        setTimeout(() => g.layer.remove(), 160);
    }

    function handleVerticalArrow(arrowKey, focused, isRepeat) {
        const isDown = arrowKey === 'ArrowDown';
        const isUp = arrowKey === 'ArrowUp';
        if (!isDown && !isUp) return false;
        if (!isRepeat) _glideWaitSince = 0;

        const focusedInGrid = !!(focused && scrollRoot.contains(focused)
            && focused.matches && focused.matches(focusableSelector));

        // A press while the stand-in is shown (held key, or landing) moves the stand-in.
        if (_glide) {
            // A new press (landing) moves one row and starts the speed ramp again.
            if (!isRepeat) {
                _glide.startedAt = performance.now();
                _glide.repeats = 0;
            }
            stepGlide(isDown ? 1 : -1);
            return true;
        }
        if (glideEnabled && isRepeat && focusedInGrid && hasLogicalRows() && startGlide(focused)) {
            stepGlide(isDown ? 1 : -1);
            return true;
        }

        if (focusedInGrid) {
            // The next row is still mounting and focus is still on the previous card.
            // Every extra press used to scroll one more row from there, so the grid ran
            // ahead of the focus and jumped back when the row finally took focus.
            if (_waitingForRow && performance.now() - _waitingSince < PENDING_ROW_HOLD_MS)
                return true;
            // Held key: one row per painted frame. Repeats queued behind a busy frame
            // (slow TV box) are dropped instead of replayed long after release.
            if (isRepeat && _stepFramePending)
                return true;
            if (isRepeat) {
                _stepFramePending = true;
                requestAnimationFrame(() => { _stepFramePending = false; });
            }
        }
        if (!focusedInGrid) {
            // Focus on the navbar, filter bar, or any other real control must
            // keep moving. A pending row only continues while focus was dropped
            // on body by Virtualize replacing the focused node.
            const transient = isTransientFocus(focused) || focused === scrollRoot;
            if (!transient) {
                _waitingForRow = false;
                return false;
            }
            if (!_waitingForRow)
                return false;
            if (hasLogicalRows())
                return moveLogicalRow(isDown ? 'down' : 'up', _lastCol);
            requestAdjacentRow(isDown ? 'down' : 'up', _lastCol, null);
            return true;
        }

        const row = focused.closest(VIRTUAL_ROW_SELECTOR);
        if (!row) {
            requestAdjacentRow(isDown ? 'down' : 'up', _lastCol, null);
            return true;
        }

        _colCount = getColumns(_colCount) || 1;
        const cells = getRowFocusables(row);
        let col = cells.indexOf(focused);
        if (col < 0) col = _lastCol;
        _lastCol = col;

        if (hasLogicalRows()) {
            _logicalRow = readLogicalRow(row);
            return moveLogicalRow(isDown ? 'down' : 'up', col);
        }

        const rows = getRows();
        const rowIndex = rows.indexOf(row);
        const direction = isDown ? 'down' : 'up';

        if (isUp && rowIndex <= 0 && isGridAtTop()) {
            _waitingForRow = false;
            _leaveGridOnPurpose = true;
            return false;
        }

        if (!isRowVisible(row)) {
            requestAdjacentRow(direction, col, row);
            return true;
        }

        const adjacent = isDown ? rows[rowIndex + 1] : rows[rowIndex - 1];
        if (!adjacent) {
            requestAdjacentRow(direction, col, row);
            return true;
        }

        focusColInRow(adjacent, col);
        scrollRowIntoView(adjacent, direction);

        if (!scrollRoot.contains(document.activeElement)) {
            requestAdjacentRow(direction, col, row);
            return true;
        }

        _waitingForRow = false;
        return true;
    }

    const onFocusIn = (e) => {
        // Before the _recovering check: D-pad row moves focus through focusElement, which
        // sets it, and the letter has to follow those moves too.
        const cell = e.target && e.target.closest ? e.target.closest('[data-initial]') : null;
        if (cell && !_glide && scrollRoot.contains(cell))
            markJumpLetter(cell.getAttribute('data-initial'));
        if (_recovering) return;
        if (e.target && e.target.matches && e.target.matches(focusableSelector)
            && scrollRoot.contains(e.target)) {
            _colCount = getColumns(_colCount) || 1;
            const row = e.target.closest(VIRTUAL_ROW_SELECTOR);
            const cells = getRowFocusables(row);
            const col = cells.indexOf(e.target);
            if (col >= 0)
                _lastCol = col;
            if (_waitingForRow && hasLogicalRows()) {
                const incoming = readLogicalRow(row);
                if (incoming !== _logicalRow)
                    return;
            }
            if (row)
                _logicalRow = readLogicalRow(row);
            _lastFocusTop = e.target.getBoundingClientRect().top;
            _waitingForRow = false;
        }
    };

    const onFocusOut = () => {
        if (_recovering) return;
        if (!isGridKeyNavEligible(scrollRoot)) return;
        setTimeout(() => {
            if (_recovering) return;
            if (!isGridKeyNavEligible(scrollRoot)) return;
            const active = document.activeElement;
            if (active && active.isConnected && scrollRoot.contains(active))
                return;

            if (_leaveGridOnPurpose) {
                _leaveGridOnPurpose = false;
                return;
            }

            const lostToBody = !active || !active.isConnected
                || active === document.body || active === document.documentElement;
            const lostToNav = !!(active && active.closest && active.closest('.app-nav'));

            if (_waitingForRow)
                tryFulfillPendingFocus();

            if (scrollRoot.contains(document.activeElement))
                return;

            if (lostToBody || (lostToNav && (!isGridAtTop() || _waitingForRow)))
                recoverFocus();
        }, 0);
    };

    const onKeyDown = (e) => {
        const focused = document.activeElement;
        if (!focused || !scrollRoot.contains(focused)) return;

        if ((e.key === 'Enter' || e.key === ' ')
            && focused.matches(VIRTUAL_PLACEHOLDER_FOCUS_SELECTOR)) {
            e.preventDefault();
            e.stopPropagation();
            return;
        }

        if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
        if (handleVerticalArrow(e.key, focused, !!e.repeat)) {
            e.preventDefault();
            e.stopPropagation();
        }
    };

    // One check per frame: Blazor applies several batches per mounted row, and each
    // check reads layout and may focus. Run per batch, it forced style and layout in the
    // middle of every batch (1 s of a held-key trace on a TV box).
    let _mutationFrame = 0;
    const onGridMutated = () => {
        _mutationFrame = 0;
        if (!isGridKeyNavEligible(scrollRoot)) return;
        if (_leaveGridOnPurpose) return;
        if (_waitingForRow) {
            tryFulfillPendingFocus();
            return;
        }

        const active = document.activeElement;
        if (!active || !active.isConnected || active === document.body)
            recoverFocus();
    };
    const mutationObserver = typeof MutationObserver !== 'undefined'
        ? new MutationObserver(() => {
            if (_mutationFrame) return;
            _mutationFrame = requestAnimationFrame(onGridMutated);
        })
        : null;

    if (mutationObserver) {
        mutationObserver.observe(scrollRoot, { childList: true, subtree: true });
    }

    scrollRoot.addEventListener('keydown', onKeyDown, true);
    scrollRoot.addEventListener('focusin', onFocusIn);
    scrollRoot.addEventListener('focusout', onFocusOut);
    // A jump keeps focus on the index, so no cell focusin follows: light the chosen letter.
    const jumpRoot = scrollRoot.closest('.browse-view');
    const onJumpClick = (e) => {
        const item = e.target && e.target.closest ? e.target.closest('.k7-jump-index-item') : null;
        if (item) markJumpLetter(item.textContent.trim());
    };
    if (jumpRoot) jumpRoot.addEventListener('click', onJumpClick);
    const onScroll = () => {
        if (_waitingForRow)
            tryFulfillPendingFocus();
        // Back at the top from elsewhere (toolbar, bar of the app): no title is in focus any more.
        if (_jumpLetter && scrollRoot.scrollTop <= 0) {
            const active = document.activeElement;
            const index = jumpIndexElement();
            if (!scrollRoot.contains(active) && !(index && index.contains(active))) markJumpLetter('');
        }
    };
    scrollRoot.addEventListener('scroll', onScroll, { passive: true });
    _gridKeyHandlers.set(scrollRoot, {
        endGlide,
        onKeyDown,
        onFocusIn,
        onFocusOut,
        onScroll,
        jumpRoot,
        onJumpClick,
        mutationObserver,
        handleVerticalArrow,
        isWaiting: () => _waitingForRow,
        cancelWait: () => {
            _waitingForRow = false;
        },
        setItemHeight: (height) => {
            if (typeof height === 'number' && height > 0)
                itemHeightPx = height;
        },
        setExtent: (height, totalRows, glideLetters) => {
            if (typeof glideLetters === 'boolean') {
                _glideLetters = glideLetters;
                if (!glideLetters)
                    markJumpLetter('');
            }
            if (typeof height === 'number' && height > 0)
                itemHeightPx = height;
            if (typeof totalRows === 'number' && totalRows >= 0)
                _totalRows = totalRows;
        }
    });
}

export function setVirtualKeyNavItemHeight(scrollRoot, rowHeight) {
    const handlers = _gridKeyHandlers.get(scrollRoot);
    if (handlers && typeof handlers.setItemHeight === 'function')
        handlers.setItemHeight(rowHeight);
}

export function setVirtualKeyNavExtent(scrollRoot, rowHeight, totalRows, glideLetters) {
    const handlers = _gridKeyHandlers.get(scrollRoot);
    if (handlers && typeof handlers.setExtent === 'function')
        handlers.setExtent(rowHeight, totalRows, glideLetters);
}

export function initGridKeyNav(gridElement, rowHeight, dotnetRef) {
    initVirtualKeyNav(gridElement, rowHeight, {
        getColumns: (fallback) => getGridColumnCount(gridElement, fallback),
        glide: true,
        // Title and sort initial of the items in range (null where not loaded); .NET also
        // fetches their pages.
        onGlide: dotnetRef
            ? (firstIndex, count) => invokeDotNet(dotnetRef, "OnGlideRangeAsync", firstIndex, count)
            : null
    });
}

export function initListKeyNav(listElement, itemHeight) {
    initVirtualKeyNav(listElement, itemHeight);
}

export function initTableKeyNav(scrollElement, rowHeight, dotnetRef) {
    initVirtualKeyNav(scrollElement, rowHeight, {
        focusableSelector: 'tbody .focusable',
        lines: true,
        glide: !!dotnetRef,
        onGlide: dotnetRef
            ? (firstIndex, count) => invokeDotNet(dotnetRef, "OnGlideRangeAsync", firstIndex, count)
            : null
    });
}

export function disposeVirtualKeyNav(scrollRoot) {
    const handlers = _gridKeyHandlers.get(scrollRoot);
    if (handlers) {
        if (handlers.endGlide)
            handlers.endGlide();
        scrollRoot.removeEventListener('keydown', handlers.onKeyDown, true);
        scrollRoot.removeEventListener('focusin', handlers.onFocusIn);
        scrollRoot.removeEventListener('focusout', handlers.onFocusOut);
        if (handlers.onScroll)
            scrollRoot.removeEventListener('scroll', handlers.onScroll);
        if (handlers.jumpRoot)
            handlers.jumpRoot.removeEventListener('click', handlers.onJumpClick);
        if (handlers.mutationObserver) {
            handlers.mutationObserver.disconnect();
        }
        _gridKeyHandlers.delete(scrollRoot);
    }
}

export function disposeGridKeyNav(gridElement) {
    disposeVirtualKeyNav(gridElement);
}

export function disposeListKeyNav(listElement) {
    disposeVirtualKeyNav(listElement);
}

export function disposeTableKeyNav(scrollElement) {
    disposeVirtualKeyNav(scrollElement);
}

/** Called from navigation.js (document capture) before SpatialNavigation can steal Down to jump-index. */
export function handleVirtualBrowseArrow(arrowKey, focusedEl, isRepeat) {
    if (arrowKey !== 'ArrowDown' && arrowKey !== 'ArrowUp') return false;
    if (focusedEl && focusedEl.closest && focusedEl.closest('.k7-jump-index')) return false;

    // Navbar and filter bar are outside the grid. Swallowing Up/Down here left
    // focus stuck on that chrome after a pending row never mounted.
    if (!isTransientFocus(focusedEl) && !isInVirtualBrowse(focusedEl)) {
        for (const [, handlers] of _gridKeyHandlers) {
            if (handlers && typeof handlers.cancelWait === 'function')
                handlers.cancelWait();
        }
        return false;
    }

    let root = focusedEl && focusedEl.closest
        ? focusedEl.closest(VIRTUAL_BROWSE_ROOT_SELECTOR)
        : null;
    if (root && !isGridKeyNavEligible(root))
        root = null;

    if (!root) {
        for (const [el, handlers] of _gridKeyHandlers) {
            if (!isGridKeyNavEligible(el))
                continue;
            if (handlers && typeof handlers.isWaiting === 'function' && handlers.isWaiting()) {
                root = el;
                break;
            }
        }
    }

    if (!root) return false;

    const handlers = _gridKeyHandlers.get(root);
    if (!handlers || typeof handlers.handleVerticalArrow !== 'function') return false;
    try {
        return handlers.handleVerticalArrow(arrowKey, focusedEl, !!isRepeat);
    } catch {
        return false;
    }
}

if (typeof window !== 'undefined') {
    window.K7 = window.K7 || {};
    window.K7.handleVirtualBrowseArrow = handleVirtualBrowseArrow;
}
