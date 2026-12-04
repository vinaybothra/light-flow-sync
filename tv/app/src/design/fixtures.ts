import type { Area } from '../service/protocol';

// Turns an area's lights into shapes for the room map. Each light lists, per segment,
// the channel that colours it. Neighbouring segments on the same channel form one zone.

export type Zone = { channel: number; weight: number };
/** ring: a strip around the TV. column: a lamp with zones from floor to top. spot: one point. */
export type Shape =
  | { kind: 'ring'; zones: Zone[]; points: number[] }
  | { kind: 'column'; zones: Zone[]; x: number; bottom: number; top: number }
  | { kind: 'spot'; zones: Zone[]; x: number; y: number };

const W = 160;
const H = 90;
export const TV_BOX = { w: W, h: H };
const PERIMETER = 2 * (W + H);

function zonesOf(segments: number[]): Zone[] {
  const zones: Zone[] = [];
  for (const channel of segments) {
    const last = zones[zones.length - 1];
    if (last && last.channel === channel) last.weight++;
    else zones.push({ channel, weight: 1 });
  }
  return zones;
}

/** Where a direction from the TV's centre meets its edge, as a distance clockwise from the top-left corner. */
function edgePoint(x: number, z: number): number {
  const dx = x / (W / 2);
  const dz = z / (H / 2);
  const t = 1 / Math.max(Math.abs(dx), Math.abs(dz), 1e-6);
  const px = (dx * t * W) / 2 + W / 2;
  const py = H / 2 - (dz * t * H) / 2;
  if (py <= 0.001) return px;
  if (px >= W - 0.001) return W + py;
  if (py >= H - 0.001) return W + H + (W - px);
  return 2 * W + H + (H - py);
}

/** A point on the TV's edge, at distance s clockwise from the top-left corner. */
export function pointAt(s: number): [number, number] {
  const p = ((s % PERIMETER) + PERIMETER) % PERIMETER;
  if (p < W) return [p, 0];
  if (p < W + H) return [W, p - W];
  if (p < 2 * W + H) return [W - (p - W - H), H];
  return [0, H - (p - 2 * W - H)];
}

/** The SVG path along the TV's edge from a to b (a < b), passing through the corners. */
export function edgePath(a: number, b: number): string {
  const corners = [0, W, W + H, 2 * W + H].flatMap((c) => [c - PERIMETER, c, c + PERIMETER]);
  const stops = [a, ...corners.filter((c) => c > a && c < b).sort((m, n) => m - n), b];
  return stops.map((s, i) => `${i ? 'L' : 'M'}${pointAt(s).map((v) => v.toFixed(1)).join(' ')}`).join(' ');
}

/** The stretch of edge each zone of a ring covers: halfway to its neighbours, and as far again past the ends. */
export function ringSpans(points: number[]): [number, number][] {
  if (points.length === 1) return [[points[0] - 20, points[0] + 20]];
  return points.map((p, i) => {
    // The ends stop just past the last zone, so a strip that leaves the bottom edge
    // open is drawn open too.
    const end = (d: number) => Math.sign(d) * Math.min(Math.abs(d) / 2, 8);
    const before = i > 0 ? (points[i - 1] + p) / 2 : p - end(points[1] - p);
    const after = i < points.length - 1 ? (p + points[i + 1]) / 2 : p + end(p - points[i - 1]);
    return [Math.min(before, after), Math.max(before, after)];
  });
}

export function shapesOf(area: Area | undefined, wall: boolean): Shape[] | null {
  const layout = area?.layout;
  const fixtures = area?.fixtures;
  if (!layout?.length || !fixtures?.length) return null;
  return fixtures.map((segments): Shape => {
    const zones = zonesOf(segments);
    const xs = zones.map((z) => layout[z.channel][0]);
    const heights = zones.map((z) => (wall ? layout[z.channel][2] ?? 0 : layout[z.channel][1]));
    const mean = (v: number[]) => v.reduce((a, b) => a + b, 0) / v.length;
    // Lights on both sides of the TV are mounted on it, like a strip behind the screen.
    if (wall && zones.length > 1 && Math.min(...xs) < -0.1 && Math.max(...xs) > 0.1) {
      const raw = zones.map((z) => edgePoint(layout[z.channel][0], layout[z.channel][2] ?? 0));
      // Unwrap, so the zones run one way round the TV without jumping across the corner.
      const points = [raw[0]];
      for (let i = 1; i < raw.length; i++) {
        let d = raw[i] - raw[i - 1];
        d -= Math.round(d / PERIMETER) * PERIMETER;
        points.push(points[i - 1] + d);
      }
      return { kind: 'ring', zones, points };
    }
    if (wall && zones.length > 1 && Math.max(...heights) - Math.min(...heights) > 0.1) {
      const order = zones.map((z, i) => ({ z, h: heights[i] })).sort((a, b) => a.h - b.h);
      const step = (order[order.length - 1].h - order[0].h) / Math.max(1, order.length - 1);
      return { kind: 'column', zones: order.map((o) => o.z), x: mean(xs), bottom: order[0].h - step / 2, top: order[order.length - 1].h + step / 2 };
    }
    return { kind: 'spot', zones, x: mean(xs), y: mean(heights) };
  });
}
