import { describe, expect, it } from 'vitest';
import type { Area, Point } from '../service/protocol';
import { mix } from './BridgeScene';
import { pointAt, ringSpans, shapesOf } from './fixtures';

const area = (layout: Point[], fixtures: number[][]): Area => ({ id: 'a', name: 'Den', lights: fixtures.length, layout, fixtures });

describe('shapesOf', () => {
  it('has nothing to draw without a layout', () => {
    expect(shapesOf(undefined, true)).toBeNull();
    expect(shapesOf(area([], [[0]]), true)).toBeNull();
    expect(shapesOf(area([[0, 0, 0]], []), true)).toBeNull();
  });

  it('draws a strip on both sides of the TV as a ring, its zones in order', () => {
    const [shape] = shapesOf(area([[-1, 0, 0], [0, 0, 1], [1, 0, 0]], [[0, 0, 1, 2]]), true)!;
    expect(shape?.kind).toBe('ring');
    if (shape?.kind !== 'ring') return;
    expect(shape.zones).toEqual([{ channel: 0, weight: 2 }, { channel: 1, weight: 1 }, { channel: 2, weight: 1 }]);
    // Left edge, top middle, right edge: one way round, with no jump across a corner.
    const [left, top, right] = shape.points;
    expect(top! - left!).toBeGreaterThan(0);
    expect(right! - top!).toBeGreaterThan(0);
    expect(pointAt(top!)).toEqual([80, 0]);
  });

  it('draws a lamp with zones at different heights as a column, floor first', () => {
    const [shape] = shapesOf(area([[0.5, 0, 0.8], [0.5, 0, -0.8]], [[0, 1]]), true)!;
    expect(shape).toMatchObject({ kind: 'column', x: 0.5 });
    if (shape?.kind !== 'column') return;
    expect(shape.zones.map((z) => z.channel)).toEqual([1, 0]);
    expect(shape.bottom).toBeCloseTo(-1.6);
    expect(shape.top).toBeCloseTo(1.6);
  });

  it('draws a single light as a spot, placed by depth on the floor plan', () => {
    expect(shapesOf(area([[0.2, 0.6, 0.4]], [[0]]), false)).toEqual([
      { kind: 'spot', zones: [{ channel: 0, weight: 1 }], x: 0.2, y: 0.6 },
    ]);
    expect(shapesOf(area([[0.2, 0.6, 0.4]], [[0]]), true)?.[0]).toMatchObject({ kind: 'spot', y: 0.4 });
  });

  it('puts a channel outside the layout in the middle instead of failing', () => {
    expect(shapesOf(area([[0.5, 0.5, 0.5]], [[3]]), true)?.[0]).toMatchObject({ kind: 'spot', x: 0, y: 0 });
  });
});

describe('ringSpans', () => {
  it('covers each zone halfway to its neighbours and a little past the ends', () => {
    expect(ringSpans([])).toEqual([]);
    expect(ringSpans([100])).toEqual([[80, 120]]);
    expect(ringSpans([0, 40, 80])).toEqual([[-8, 20], [20, 60], [60, 88]]);
  });

  it('works the same when the points run the other way', () => {
    expect(ringSpans([80, 40, 0])).toEqual([[60, 88], [20, 60], [-8, 20]]);
  });

  it('keeps short ends short', () => {
    expect(ringSpans([0, 6])).toEqual([[-3, 3], [3, 9]]);
  });
});

describe('mix', () => {
  it('blends two colours like color-mix in sRGB', () => {
    expect(mix('#ffffff', '#000000', 1)).toBe('#ffffff');
    expect(mix('#ffffff', '#000000', 0)).toBe('#000000');
    expect(mix('#ff0000', '#0000ff', 0.5)).toBe('#800080');
  });
});
