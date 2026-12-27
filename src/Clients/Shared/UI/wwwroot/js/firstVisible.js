const observers = new WeakMap();

// On TV the arrows go through the index of a split and draw each sub-page on the way: what is slow
// to draw waits for the focus to go into the page.
function isPassingBy() {
    return document.documentElement.classList.contains('platform-tv')
        && !!document.activeElement?.closest('.k7-settings-split__index');
}

// Calls OnVisible once, when the element is in sight. What only shows behind the action bar at the
// bottom is not.
export function observe(element, component) {
    if (!element)
        return;

    let inSight = false;
    const check = () => {
        if (!inSight || isPassingBy())
            return;

        unobserve(element);
        component.invokeMethodAsync('OnVisible').catch(() => { });
    };

    const observer = new IntersectionObserver(entries => {
        inSight = entries[entries.length - 1].isIntersecting;
        check();
    }, { rootMargin: '0px 0px -100px 0px' });

    observers.set(element, {
        disconnect() {
            observer.disconnect();
            document.removeEventListener('focusin', check);
        }
    });
    observer.observe(element);
    document.addEventListener('focusin', check);
}

export function unobserve(element) {
    if (!element)
        return;

    observers.get(element)?.disconnect();
    observers.delete(element);
}
