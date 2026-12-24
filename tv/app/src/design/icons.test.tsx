import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { Icon, Keys } from './icons';

describe('Icon', () => {
  it('draws on the 24 unit grid, hidden from assistive technology, at the size asked for', () => {
    const html = renderToStaticMarkup(<Icon name="check" size="s" className="chevron" />);
    expect(html).toContain('viewBox="0 0 24 24"');
    expect(html).toContain('aria-hidden="true"');
    expect(html).toContain('class="icon s chevron"');
    expect(html).toContain('<path d="M20 6 9 17l-5-5"');
  });

  it('is medium and outlined unless told otherwise', () => {
    expect(renderToStaticMarkup(<Icon name="play" />)).toContain('class="icon m"');
    expect(renderToStaticMarkup(<Icon name="play" size="l" solid />)).toContain('class="icon l solid"');
  });
});

describe('Keys', () => {
  it('draws the arrow keys and says them in words', () => {
    const html = renderToStaticMarkup(<Keys of={['up', 'down']} />);
    expect(html.match(/<svg/g)).toHaveLength(2);
    expect(html).toContain('<span class="sr-only">Up and down</span>');
  });
});
