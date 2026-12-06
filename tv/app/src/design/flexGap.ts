// Chromium before 84 (Tizen 6.0 and older TVs) lays out flex boxes without `gap`, so
// their children would touch. The build adds, for each top-level flex rule with a gap,
// a rule under html.no-flex-gap that spaces the children with margins instead, and the
// launcher sets that class only on an engine that needs it. A child's own margin on the
// same side gives way to the gap there.

export const NO_FLEX_GAP = 'no-flex-gap';
const ICONS = ['i', 'svg', 'img'];

/** Splits at top-level separators, leaving those inside parentheses alone. */
function splitTop(text: string, separator: RegExp): string[] {
  const parts: string[] = [];
  let depth = 0;
  let from = 0;
  for (let i = 0; i < text.length; i++) {
    const ch = text.charAt(i);
    if (ch === '(') depth++;
    else if (ch === ')') depth--;
    else if (depth === 0 && separator.test(ch)) {
      parts.push(text.slice(from, i));
      from = i + 1;
    }
  }
  parts.push(text.slice(from));
  return parts.map((p) => p.trim()).filter((p) => p.length > 0);
}

const isZero = (value: string | undefined) => !value || /^0(px|rem|em|%)?$/.test(value);

/** The fallback rules for one rule, or nothing when it is not a flex box with a gap. */
function fallbackFor(selector: string, body: string): string {
  const decls = new Map<string, string>();
  for (const decl of splitTop(body, /;/)) {
    const colon = decl.indexOf(':');
    if (colon > 0) decls.set(decl.slice(0, colon).trim(), decl.slice(colon + 1).replace(/!important/, '').trim());
  }
  const display = decls.get('display');
  const gap = splitTop(decls.get('gap') ?? '', /\s/);
  const scoped = splitTop(selector, /,/).map((s) => `html.${NO_FLEX_GAP} ${s}`);
  // Chromium 63 (Tizen 5.0) spaces grids only by the older grid-gap name.
  if (display === 'grid' && gap.length > 0) return `${scoped.join(',')}{grid-gap:${gap.join(' ')}}`;
  if (display !== 'flex' && display !== 'inline-flex') return '';
  const rowGap = decls.get('row-gap') ?? gap[0];
  const columnGap = decls.get('column-gap') ?? gap[1] ?? gap[0];
  const direction = decls.get('flex-direction') ?? 'row';
  const wraps = (decls.get('flex-wrap') ?? '').startsWith('wrap');
  const column = direction.startsWith('column');
  const reverse = direction.endsWith('reverse');
  const rules: string[] = [];
  const each = (suffixes: string | string[], declaration: string) => {
    const list = typeof suffixes === 'string' ? [suffixes] : suffixes;
    rules.push(`${scoped.map((s) => list.map((x) => s + x).join(',')).join(',')}{${declaration}}`);
  };
  // The space goes after each child but the last. In a row, a lone icon (i, svg or img) is
  // taken to sit before its text, which CSS cannot see, so it is spaced too.
  if (column) {
    if (!isZero(rowGap)) each('>*:not(:last-child)', `${reverse ? 'margin-top' : 'margin-bottom'}:${rowGap}`);
  } else {
    if (!isZero(columnGap))
      each(['>*:not(:last-child)', ...ICONS.map((tag) => `>${tag}:only-child`)], `${reverse ? 'margin-left' : 'margin-right'}:${columnGap}`);
    if (wraps && !isZero(rowGap)) each('>*', `margin-bottom:${rowGap}`);
  }
  return rules.join('');
}

/** The stylesheet with the fallback rules added at its end. Rules inside at-rules are left as they are. */
export function withFlexGapFallback(css: string): string {
  const added: string[] = [];
  let depth = 0;
  let start = 0;
  let open = -1;
  let nested = false;
  for (let i = 0; i < css.length; i++) {
    const ch = css.charAt(i);
    if (ch === '{') {
      if (depth === 0) open = i;
      else nested = true;
      depth++;
    } else if (ch === '}') {
      depth--;
      if (depth === 0) {
        if (!nested) {
          const selector = css.slice(start, open).trim();
          if (!selector.startsWith('@')) added.push(fallbackFor(selector, css.slice(open + 1, i)));
        }
        start = i + 1;
        nested = false;
      }
    } else if (ch === ';' && depth === 0) {
      // A statement such as @charset or @import.
      start = i + 1;
    }
  }
  return css + added.join('');
}

/** Whether this engine spaces flex items by `gap`. */
export function supportsFlexGap(doc: Document = document): boolean {
  const box = doc.createElement('div');
  box.style.cssText = 'display:flex;flex-direction:column;row-gap:1px;position:absolute;visibility:hidden';
  box.appendChild(doc.createElement('div'));
  box.appendChild(doc.createElement('div'));
  doc.body.appendChild(box);
  const spaced = box.scrollHeight === 1;
  doc.body.removeChild(box);
  return spaced;
}
