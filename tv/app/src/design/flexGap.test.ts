import { describe, expect, it } from 'vitest';
import { withFlexGapFallback } from './flexGap';

const added = (css: string) => withFlexGapFallback(css).slice(css.length);

describe('flex gap fallback', () => {
  it('spaces each child but the last (and a lone icon before text in a row): on its right in a row, below it in a column', () => {
    expect(added('.a{display:flex;gap:12px}')).toBe('html.no-flex-gap .a>*:not(:last-child),html.no-flex-gap .a>i:only-child,html.no-flex-gap .a>svg:only-child,html.no-flex-gap .a>img:only-child{margin-right:12px}');
    expect(added('.b{gap:var(--s-3);flex-direction:column;display:flex}')).toBe(
      'html.no-flex-gap .b>*:not(:last-child){margin-bottom:var(--s-3)}',
    );
  });

  it('takes the column gap for a row and the row gap for a column', () => {
    expect(added('.a{display:inline-flex;gap:4px 8px}')).toBe('html.no-flex-gap .a>*:not(:last-child),html.no-flex-gap .a>i:only-child,html.no-flex-gap .a>svg:only-child,html.no-flex-gap .a>img:only-child{margin-right:8px}');
    expect(added('.b{display:flex;flex-direction:column;gap:4px 8px}')).toBe('html.no-flex-gap .b>*:not(:last-child){margin-bottom:4px}');
    expect(added('.c{display:flex;column-gap:6px}')).toBe('html.no-flex-gap .c>*:not(:last-child),html.no-flex-gap .c>i:only-child,html.no-flex-gap .c>svg:only-child,html.no-flex-gap .c>img:only-child{margin-right:6px}');
  });

  it('handles reversed directions, wrapping and selector lists', () => {
    expect(added('.a{display:flex;flex-direction:row-reverse;gap:2px}')).toBe('html.no-flex-gap .a>*:not(:last-child),html.no-flex-gap .a>i:only-child,html.no-flex-gap .a>svg:only-child,html.no-flex-gap .a>img:only-child{margin-left:2px}');
    expect(added('.w{display:flex;flex-wrap:wrap;gap:3px}')).toBe(
      'html.no-flex-gap .w>*:not(:last-child),html.no-flex-gap .w>i:only-child,html.no-flex-gap .w>svg:only-child,html.no-flex-gap .w>img:only-child{margin-right:3px}html.no-flex-gap .w>*{margin-bottom:3px}',
    );
    expect(added('.x,.y:not(.p,.q){display:flex;gap:1px}')).toBe(
      'html.no-flex-gap .x>*:not(:last-child),html.no-flex-gap .x>i:only-child,html.no-flex-gap .x>svg:only-child,html.no-flex-gap .x>img:only-child,html.no-flex-gap .y:not(.p,.q)>*:not(:last-child),html.no-flex-gap .y:not(.p,.q)>i:only-child,html.no-flex-gap .y:not(.p,.q)>svg:only-child,html.no-flex-gap .y:not(.p,.q)>img:only-child{margin-right:1px}',
    );
  });

  it('names the grid gap the old way, and leaves other rules alone', () => {
    expect(added('.g{display:grid;gap:8px 16px}')).toBe('html.no-flex-gap .g{grid-gap:8px 16px}');
    expect(added('.n{display:flex}.m{gap:4px}.z{display:flex;gap:0}.b{display:block;gap:5px}')).toBe('');
  });

  it('leaves rules inside media queries and keyframes as they are', () => {
    const css = '@media (min-width:1px){.a{display:flex;gap:9px}}@keyframes k{0%{opacity:0}to{opacity:1}}.c{display:flex;gap:2px}';
    expect(added(css)).toBe('html.no-flex-gap .c>*:not(:last-child),html.no-flex-gap .c>i:only-child,html.no-flex-gap .c>svg:only-child,html.no-flex-gap .c>img:only-child{margin-right:2px}');
  });
});
