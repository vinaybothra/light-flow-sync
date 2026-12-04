import { useEffect, useState } from 'react';
import { KEY } from '../platform';
import type { ServiceClient } from '../service/client';
import { reportExtra } from './report';

// Development builds only (VITE_REPORT_URL set). Draws test pictures over the whole
// screen and lets the lights follow them: while this screen is open the launcher does
// not hold the lights, so the engine reads these pictures like any other. Left and
// Right change the picture; Up and Down move the engine's wall clock an hour (to try
// the schedule); OK sets it back. What the lights show reaches the Mac in the report.

export const PATTERNS = ['scene', 'four_three', 'cinema', 'dark', 'flash', 'grey'] as const;
type Pattern = (typeof PATTERNS)[number];

/** Edges in four colours, so each light's colour says which part of the picture it reads. */
const SCENE = 'linear-gradient(90deg, rgba(255,140,0,1) 0%, rgba(255,140,0,0) 30%, rgba(0,200,120,0) 70%, rgba(0,200,120,1) 100%), linear-gradient(180deg, #e0207a 0%, #6a3cff 50%, #1e8fff 100%)';

export function PatternScreen({ client }: { client: ServiceClient }) {
  const [index, setIndex] = useState(0);
  const [offset, setOffset] = useState(0);
  const [lit, setLit] = useState(false);
  const pattern: Pattern = PATTERNS[index] ?? 'scene';

  useEffect(() => {
    client.setHolding(false);
    return () => {
      client.setHolding(true);
      client.command({ clock_offset_minutes: '0' });
      reportExtra({ pattern: '', clockOffset: 0 });
    };
  }, [client]);

  useEffect(() => {
    reportExtra({ pattern, clockOffset: offset });
  }, [pattern, offset]);

  // The flash: 1.2 s dark, then 0.8 s white, every 2 s.
  useEffect(() => {
    if (pattern !== 'flash') return;
    let on = false;
    const tick = () => {
      on = !on;
      setLit(on);
      reportExtra({ flash: on });
      id = window.setTimeout(tick, on ? 800 : 1200);
    };
    let id = window.setTimeout(tick, 1200);
    return () => window.clearTimeout(id);
  }, [pattern]);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const step = e.keyCode === KEY.right ? 1 : e.keyCode === KEY.left ? -1 : 0;
      const hours = e.keyCode === KEY.up ? 1 : e.keyCode === KEY.down ? -1 : 0;
      if (step) setIndex((i) => (i + step + PATTERNS.length) % PATTERNS.length);
      else if (hours) setOffset((o) => { const next = o + hours * 60; client.command({ clock_offset_minutes: String(next) }); return next; });
      else if (e.keyCode === KEY.ok) { setOffset(0); client.command({ clock_offset_minutes: '0' }); }
      else return;
      e.preventDefault();
      e.stopImmediatePropagation();
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [client]);

  const picture = pattern === 'dark' ? 'rgb(6, 6, 8)' : pattern === 'grey' ? 'rgb(128, 128, 128)'
    : pattern === 'flash' ? (lit ? '#ffffff' : 'rgb(24, 24, 28)') : SCENE;
  const bars = pattern === 'four_three' ? { left: '12.5%', right: '12.5%', top: 0, bottom: 0 }
    : pattern === 'cinema' ? { left: 0, right: 0, top: '17.8%', bottom: '17.8%' } : { left: 0, right: 0, top: 0, bottom: 0 };
  // The same pictures as videos from the Mac, for a TV whose colour sampler reads only
  // the video plane. They cover the drawn ones when they play.
  const video = (import.meta.env.VITE_REPORT_URL || '').replace(/\/report$/, '/patterns/') + pattern + '.mp4';
  return (
    <div style={{ position: 'absolute', inset: 0, background: '#000', zIndex: 10 }}>
      <div style={{ position: 'absolute', ...bars, background: picture }} />
      <video key={pattern} src={video} autoPlay loop muted playsInline style={{ position: 'absolute', inset: 0, width: '100%', height: '100%', objectFit: 'fill' }}
        onPlaying={() => reportExtra({ video: pattern })} onError={() => reportExtra({ video: 'error ' + pattern })} />
      <div style={{ position: 'absolute', left: '50%', top: '50%', transform: 'translate(-50%, -50%)', font: '600 22px/1.3 sans-serif',
        color: '#fff', background: 'rgba(0,0,0,0.55)', padding: '8px 16px', borderRadius: 12, textAlign: 'center' }}>
        {pattern} · clock {offset >= 0 ? '+' : ''}{offset / 60} h
      </div>
    </div>
  );
}
