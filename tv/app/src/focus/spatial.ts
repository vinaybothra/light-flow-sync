// Remote navigation. Focusable things are real buttons carrying data-focusable; the
// arrows move DOM focus to the nearest one in that direction, judged by position on
// screen. No per-screen tables to keep in step with the layout.

export type Direction = 'left' | 'right' | 'up' | 'down';

/** Sent, bubbling, from the control the remote moves to. A list scrolls it into view; the
 *  app remembers it, so focus can come back to it. */
export const FOCUS_EVENT = 'remotefocus';

const SELECTOR = '[data-focusable]:not([disabled])';

export function focusables(root: ParentNode): HTMLElement[] {
  return Array.from(root.querySelectorAll<HTMLElement>(SELECTOR));
}

/** The control the remote is on. Kept in data-focus, because :focus is dropped whenever
 *  the window is not the active one, and the highlight must never disappear. */
export function focused(root: ParentNode): HTMLElement | null {
  return root.querySelector<HTMLElement>('[data-focus]:not([disabled])');
}

function setFocus(root: ParentNode, target: HTMLElement): void {
  root.querySelectorAll('[data-focus]').forEach((el) => el !== target && el.removeAttribute('data-focus'));
  const changed = !target.hasAttribute('data-focus');
  target.setAttribute('data-focus', '');
  // Never scroll: the stage is a fixed canvas, and a list keeps its own rows in view.
  target.focus({ preventScroll: true });
  if (changed) target.dispatchEvent(new CustomEvent(FOCUS_EVENT, { bubbles: true }));
}

/** Focuses the control with preferId, else the one marked data-autofocus, else the first. */
export function focusDefault(root: ParentNode, preferId?: string): void {
  const all = focusables(root);
  const target =
    (preferId && all.find((el) => el.dataset.focusId === preferId)) || all.find((el) => el.dataset.autofocus !== undefined) || all[0];
  if (target) setFocus(root, target);
}

export function moveFocus(root: ParentNode, direction: Direction): boolean {
  const all = focusables(root);
  const current = focused(root);
  if (!current || !all.includes(current)) {
    focusDefault(root);
    return true;
  }
  const from = current.getBoundingClientRect();
  const horizontal = direction === 'left' || direction === 'right';
  const sign = direction === 'right' || direction === 'down' ? 1 : -1;
  let best: HTMLElement | null = null;
  let bestScore = Infinity;
  for (const el of all) {
    if (el === current) continue;
    const to = el.getBoundingClientRect();
    // Distance along the direction of travel, edge to edge. Must be ahead of us.
    const ahead = horizontal
      ? sign > 0 ? to.left - from.right : from.left - to.right
      : sign > 0 ? to.top - from.bottom : from.top - to.bottom;
    if (ahead < -1) continue;
    // Sideways gap: zero when the two overlap on the other axis.
    const gap = horizontal
      ? Math.max(0, to.top - from.bottom, from.top - to.bottom)
      : Math.max(0, to.left - from.right, from.left - to.right);
    const centre = horizontal
      ? Math.abs(to.top + to.height / 2 - (from.top + from.height / 2))
      : Math.abs(to.left + to.width / 2 - (from.left + from.width / 2));
    const score = Math.max(0, ahead) + gap * 3 + centre * 0.25;
    if (score < bestScore) {
      bestScore = score;
      best = el;
    }
  }
  if (!best) return false;
  setFocus(root, best);
  return true;
}
