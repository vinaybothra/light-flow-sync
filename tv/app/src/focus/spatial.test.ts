import { beforeEach, describe, expect, it, vi } from 'vitest';
import { FOCUS_EVENT, focusDefault, focused, moveFocus } from './spatial';

/** A button at a fixed place on the 1920×1080 stage. */
function button(id: string, left: number, top: number, width = 200, height = 80, extra: Record<string, string> = {}) {
  const el = document.createElement('button');
  el.dataset.focusable = '';
  el.dataset.focusId = id;
  for (const [k, v] of Object.entries(extra)) el.setAttribute(k, v);
  el.getBoundingClientRect = () => DOMRect.fromRect({ x: left, y: top, width, height });
  document.body.append(el);
  return el;
}

const at = () => focused(document)?.dataset.focusId;

beforeEach(() => {
  document.body.innerHTML = '';
});

describe('focusDefault', () => {
  it('prefers the asked-for control, then data-autofocus, then the first', () => {
    button('a', 0, 0);
    button('b', 300, 0, 200, 80, { 'data-autofocus': '' });
    button('c', 600, 0);
    focusDefault(document, 'c');
    expect(at()).toBe('c');
    focusDefault(document, 'missing');
    expect(at()).toBe('b');
    document.querySelector('[data-autofocus]')?.removeAttribute('data-autofocus');
    focusDefault(document);
    expect(at()).toBe('a');
    expect(document.querySelectorAll('[data-focus]')).toHaveLength(1);
  });

  it('skips disabled controls', () => {
    button('a', 0, 0, 200, 80, { disabled: '' });
    button('b', 300, 0);
    focusDefault(document, 'a');
    expect(at()).toBe('b');
  });

  it('tells listeners once, bubbling, when the focus moves', () => {
    button('a', 0, 0);
    const heard = vi.fn();
    document.body.addEventListener(FOCUS_EVENT, heard);
    focusDefault(document, 'a');
    focusDefault(document, 'a');
    expect(heard).toHaveBeenCalledTimes(1);
  });
});

describe('moveFocus', () => {
  // A row of three, under it one wide button, and one far off to the right.
  beforeEach(() => {
    button('left', 100, 100);
    button('middle', 400, 100);
    button('right', 700, 100);
    button('wide', 100, 300, 800);
    button('far', 1500, 600);
  });

  it('moves along a row and stops at the end', () => {
    focusDefault(document, 'left');
    expect(moveFocus(document, 'right')).toBe(true);
    expect(at()).toBe('middle');
    moveFocus(document, 'right');
    expect(at()).toBe('right');
    expect(moveFocus(document, 'up')).toBe(false);
    expect(at()).toBe('right');
  });

  it('goes to what is straight below', () => {
    focusDefault(document, 'middle');
    moveFocus(document, 'down');
    expect(at()).toBe('wide');
  });

  it('comes back up to the control above the centre of a wide one', () => {
    focusDefault(document, 'wide');
    moveFocus(document, 'up');
    expect(at()).toBe('middle');
  });

  it('reaches a control that lines up with nothing', () => {
    focusDefault(document, 'wide');
    moveFocus(document, 'down');
    expect(at()).toBe('far');
    moveFocus(document, 'left');
    expect(at()).toBe('wide');
  });

  it('starts from the default when nothing has the focus', () => {
    expect(moveFocus(document, 'down')).toBe(true);
    expect(at()).toBe('left');
  });
});
