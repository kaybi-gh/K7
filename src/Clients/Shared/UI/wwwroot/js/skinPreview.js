// The sketch of a page stands for a screen: the row whose setting just changed scrolls into it,
// and it goes back to the top for the header.
export function showRow(root) {
    if (!root)
        return;

    const row = root.querySelector('.sp-row-title--picked');
    const top = row ? Math.max(0, row.offsetTop - root.clientHeight * 0.3) : 0;
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    root.scrollTo({ top, behavior: still ? 'auto' : 'smooth' });
}
