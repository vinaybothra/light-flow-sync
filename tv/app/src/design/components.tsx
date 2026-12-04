import { createContext, useContext, useId, useLayoutEffect, useRef, type ButtonHTMLAttributes, type ReactNode } from 'react';
import { FOCUS_EVENT, focused } from '../focus/spatial';
import type { Area } from '../service/protocol';
import logoUrl from './logo.png';
import { TV_BOX, edgePath, ringSpans, shapesOf } from './fixtures';

type FocusProps = ButtonHTMLAttributes<HTMLButtonElement> & { focusId?: string; autoFocusHere?: boolean; onRemoteFocus?: () => void };

/** Every focusable thing in the launcher is one of these: a real button. A button that
 *  cannot act now stays focusable with aria-disabled, so the remote never loses its place. */
export function Focusable({ focusId, autoFocusHere, onRemoteFocus, className = '', children, onClick, ...rest }: FocusProps) {
  const ref = useRef<HTMLButtonElement>(null);
  const handler = useRef(onRemoteFocus);
  useLayoutEffect(() => {
    handler.current = onRemoteFocus;
  });
  // A layout effect, so it listens before the screen's first focus lands: App sets that
  // in its own layout effect, which runs after its children's.
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) return;
    const listener = (e: Event) => e.target === node && handler.current?.();
    node.addEventListener(FOCUS_EVENT, listener);
    return () => node.removeEventListener(FOCUS_EVENT, listener);
  }, []);
  const inert = rest['aria-disabled'] === true || rest['aria-disabled'] === 'true';
  return (
    <button
      ref={ref}
      type="button"
      data-focusable=""
      data-focus-id={focusId}
      {...(autoFocusHere ? { 'data-autofocus': '' } : {})}
      className={'focusable ' + className}
      onClick={inert ? undefined : onClick}
      {...rest}
    >
      {children}
    </button>
  );
}

/** Ids that tie a screen's heading and lead to its controls, for assistive technology. */
export function useScreenIds() {
  const id = useId();
  return { title: id + 'title', lead: id + 'lead' };
}

/** Where Back goes from the screen on show, for its hint: the screen it came from. */
export const BackTo = createContext('Back');

export function Hints({ back }: { back?: string }) {
  const to = useContext(BackTo);
  const label = back ?? to;
  return (
    <footer className="hints">
      <span aria-hidden><b>◀ ▲ ▼ ▶</b>Move</span>
      <span aria-hidden><b>OK</b>Select</span>
      <span aria-hidden><b>Back</b>{label}</span>
      <span className="sr-only">Back: {label}</span>
    </footer>
  );
}

// The focused option stays this far inside a list that scrolls, so its ring, its glow
// and the neighbour beyond it show. The fade at a cut edge is as tall.
const LIST_EDGE = 64;

/**
 * A column of options. When they fit it is a plain column, as it always was. When they
 * do not, the column slides under a fixed window, so the heading and the key hints stay
 * put and the focused option is always whole, and a soft fade marks the edge that hides
 * more. It slides with transform only.
 */
export function Options({ children, className = '', labelledBy, describedBy }: {
  children: ReactNode; className?: string; labelledBy?: string; describedBy?: string;
}) {
  const port = useRef<HTMLDivElement>(null);
  const list = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const viewport = port.current;
    const inner = list.current;
    if (!viewport || !inner) return;
    let offset = 0;
    const place = (target: HTMLElement | null) => {
      const height = viewport.clientHeight;
      const total = inner.offsetHeight;
      const overflow = total > height + 1;
      const max = Math.max(0, total - height);
      if (!overflow) offset = 0;
      else if (target && inner.contains(target)) {
        const top = target.offsetTop;
        const bottom = top + target.offsetHeight;
        if (top - offset < LIST_EDGE) offset = top - LIST_EDGE;
        else if (bottom - offset > height - LIST_EDGE) offset = bottom - height + LIST_EDGE;
      }
      offset = Math.round(Math.max(0, Math.min(offset, max)));
      inner.style.transform = offset ? `translate3d(0, ${-offset}px, 0)` : '';
      viewport.classList.toggle('scrolls', overflow);
      viewport.classList.toggle('cut-top', overflow && offset > 0);
      viewport.classList.toggle('cut-bottom', overflow && offset < max);
    };
    const onFocus = (e: Event) => place(e.target as HTMLElement);
    const refit = () => place(focused(inner));
    viewport.addEventListener(FOCUS_EVENT, onFocus);
    refit();
    // Slide only once the first position is set, so a screen opens on its focused row.
    const ready = window.requestAnimationFrame(() => inner.setAttribute('data-ready', ''));
    const resize = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(refit);
    resize?.observe(inner);
    resize?.observe(viewport);
    return () => {
      viewport.removeEventListener(FOCUS_EVENT, onFocus);
      window.cancelAnimationFrame(ready);
      resize?.disconnect();
    };
  }, []);
  return (
    <div ref={port} className="list-port">
      <div ref={list} className={'options ' + className} role="group" aria-labelledby={labelledBy} aria-describedby={describedBy}>
        {children}
      </div>
    </div>
  );
}

export function Logo() {
  return <img className="logo" src={logoUrl} alt="" />;
}

const ICONS: Record<string, ReactNode> = {
  room: <path d="M4 20V9l8-5 8 5v11M9 20v-6h6v6" />,
  colour: <><circle cx="12" cy="12" r="8.5" /><path d="M12 3.5v17M3.5 12h17" /></>,
  response: <path d="M3 16c3 0 3-8 6-8s3 8 6 8 3-8 6-8" />,
  brightness: <><circle cx="12" cy="12" r="4" /><path d="M12 2.5v2.5M12 19v2.5M2.5 12H5M19 12h2.5M5.3 5.3l1.8 1.8M16.9 16.9l1.8 1.8M5.3 18.7l1.8-1.8M16.9 7.1l1.8-1.8" /></>,
  help: <><circle cx="12" cy="12" r="8.5" /><path d="M9.6 9.4a2.5 2.5 0 1 1 3.6 2.3c-.8.5-1.2 1-1.2 2M12 16.8v.2" /></>,
  play: <path d="M8 5.5v13l11-6.5z" fill="currentColor" stroke="none" />,
  stop: <rect x="6.5" y="6.5" width="11" height="11" rx="2" fill="currentColor" stroke="none" />,
  check: <path d="M5 12.5l4.5 4.5L19 7.5" />,
  chevron: <path d="M9 5l7 7-7 7" />,
  cycle: <path d="M19 8.5A7.5 7.5 0 0 0 5.6 7M5 15.5A7.5 7.5 0 0 0 18.4 17M5 3.5V7h3.5M19 20.5V17h-3.5" />,
};

export function Icon({ name, className }: { name: keyof typeof ICONS; className?: string }) {
  return (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" className={className} aria-hidden>
      {ICONS[name]}
    </svg>
  );
}

/** The lights as you see them from the sofa: the TV in the middle of the wall and each
 *  light where the Hue app placed it. When the service says which segments belong to
 *  which light, each light is drawn whole: a strip around the TV, a lamp with its zones
 *  from floor to top, or a single bulb. Otherwise each colour zone is a dot. Without
 *  heights it falls back to the room seen from above.
 *  focus: the light (by fixture index) being found; the others step back. lost: lights that do not answer, drawn dashed. */
export function RoomMap({ area, colours = [], small = false, caption, focus, lost = [] }: {
  area?: Area; colours?: string[]; small?: boolean; caption?: ReactNode; focus?: number; lost?: number[];
}) {
  const layout = area?.layout || [];
  const live = colours.length === layout.length && layout.length > 0;
  const wall = layout.length === 0 || layout.every((p) => p.length === 3);
  const shapes = shapesOf(area, wall);
  const colour = (channel: number | undefined) => (live && channel !== undefined ? colours[channel] ?? IDLE : IDLE);
  const left = (x: number) => `${50 + x * 42}%`;
  const top = (h: number) => `${50 - h * 38}%`;
  const mark = (n: number) => (lost.includes(n) ? ' lost' : '') + (focus === n ? ' found' : '');
  return (
    <div className={'room' + (small ? ' small' : '') + (wall ? ' wall' : '') + (live ? ' live' : '') + (focus !== undefined && shapes ? ' finding' : '')}>
      {shapes?.some((s) => s.kind === 'ring') && (
        <svg className="room-ring" viewBox={`0 0 ${TV_BOX.w} ${TV_BOX.h}`} aria-hidden>
          {shapes.map((s, n) =>
            s.kind !== 'ring' ? null : ringSpans(s.points).map(([a, b], i) => (
              <g key={`${n}-${i}`} className={'fixture' + mark(n)} style={{ ['--c' as string]: colour(s.zones[i]?.channel) }}>
                <path className="halo wide" d={edgePath(a, b)} />
                <path className="halo" d={edgePath(a, b)} />
                <path className="line" d={edgePath(a + 1.5, b - 1.5)} />
              </g>
            )),
          )}
        </svg>
      )}
      <div className="room-tv" />
      {!small && <div className="room-label tv">TV</div>}
      {!wall && <div className="room-sofa" />}
      {shapes
        ? shapes.map((s, n) => {
            if (s.kind === 'ring') return null;
            if (s.kind === 'column') {
              const total = s.zones.reduce((sum, z) => sum + z.weight, 0);
              let from = s.bottom;
              return (
                <div key={n} className={'lamp fixture' + mark(n)} style={{ left: left(s.x), top: top(s.top), height: `${(s.top - s.bottom) * 38}%` }}>
                  {s.zones.map((z, i) => {
                    const span = ((s.top - s.bottom) * z.weight) / total;
                    const middle = from + span / 2;
                    from += span;
                    return <b key={i} style={{ top: `${((s.top - middle) / (s.top - s.bottom)) * 100}%`, ['--c' as string]: colour(z.channel), ['--delay' as string]: `${(i % 5) * -0.8}s` }} />;
                  })}
                  {[...s.zones].reverse().map((z, i) => <i key={i} style={{ flexGrow: z.weight, ['--c' as string]: colour(z.channel) }} />)}
                </div>
              );
            }
            return <Dot key={n} x={left(s.x)} y={top(s.y)} c={colour(s.zones[0]?.channel)} live={live} i={n} extra={'fixture' + mark(n)} />;
          })
        : layout.map(([x, y, z], i) => <Dot key={i} x={left(x)} y={top(wall ? z ?? 0 : y)} c={colour(i)} live={live} i={i} />)}
      {caption && <div className="room-caption">{caption}</div>}
    </div>
  );
}

const IDLE = '#8f9bc0';

function Dot({ x, y, c, live, i, extra = '' }: { x: string; y: string; c: string; live: boolean; i: number; extra?: string }) {
  return (
    <div className={'light' + (live ? '' : ' idle') + (extra ? ' ' + extra : '')} style={{ left: x, top: y, ['--c' as string]: c, ['--delay' as string]: `${(i % 5) * -0.8}s` }}>
      <i />
      <b />
    </div>
  );
}

export function Level({ value, of = 5 }: { value: number; of?: number }) {
  return (
    <div className="level" aria-hidden>
      {Array.from({ length: of }, (_, i) => (
        <i key={i} className={i < value ? 'on' : ''} style={{ height: `${40 + i * 15}%` }} />
      ))}
    </div>
  );
}
