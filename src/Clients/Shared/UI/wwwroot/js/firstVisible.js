const observers = new WeakMap();

// Calls OnVisible once, when the element comes on screen or close under it.
export function observe(element, component) {
    if (!element)
        return;

    const observer = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting))
            return;

        unobserve(element);
        component.invokeMethodAsync('OnVisible').catch(() => { });
    }, { rootMargin: '200px 0px' });

    observers.set(element, observer);
    observer.observe(element);
}

export function unobserve(element) {
    if (!element)
        return;

    observers.get(element)?.disconnect();
    observers.delete(element);
}
