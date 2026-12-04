import { useEffect, useState } from 'react';
import './preview.css';

// A small TV on a wall, lit the way the highlighted option would light it. It follows
// the option under the focus, so the choices can be compared before one is saved.

const STRENGTH: Record<string, number> = { dim: 0.32, standard: 0.54, bright: 0.68, brighter: 0.84, brightest: 1 };
const GLOWS = ['a-average', 'a-dominant', 'b-average', 'b-dominant'];
const CUT_MS = 1700;

interface Props {
  colour: string;
  brightness: string;
  /** Set to show the picture cutting between two scenes and the light catching up. */
  response?: string;
}

export function SettingPreview({ colour, brightness, response }: Props) {
  // Which picture shows, for the response it belongs to: a new response starts on the first.
  const [cut, setCut] = useState({ response, second: false });
  const second = cut.response === response && cut.second;
  useEffect(() => {
    if (!response) return;
    // Stands still while the launcher is hidden or motion is reduced.
    const id = window.setInterval(() => {
      if (!document.hidden && !document.querySelector('.calm')) setCut((c) => ({ response, second: c.response === response ? !c.second : true }));
    }, CUT_MS);
    return () => window.clearInterval(id);
  }, [response]);

  const scene = response && second ? 'b' : 'a';
  const shown = scene + '-' + (colour === 'dominant' ? 'dominant' : 'average');
  return (
    <div className="pv" data-response={response} aria-hidden>
      <div className="pv-glows" style={{ opacity: STRENGTH[brightness] ?? STRENGTH.standard }}>
        {GLOWS.map((glow) => (
          <i key={glow} className={'pv-glow ' + glow + (glow === shown ? ' on' : '')} />
        ))}
      </div>
      <div className="pv-tv">
        <i className="pv-picture a" />
        <i className={'pv-picture b' + (scene === 'b' ? ' on' : '')} />
      </div>
      {response && <ResponseGraph key={response} response={response} />}
    </div>
  );
}

// Two cuts of the picture and how the light follows each, over the same two cuts the
// TV above shows. A playhead runs along it in step with the picture.
const GW = 560;
const GH = 64;

function lightAt(response: string, t: number): number {
  // t is seconds since the last cut; 0 is the old colour, 1 the new one.
  const ease = (x: number) => (x >= 1 ? 1 : x <= 0 ? 0 : x < 0.5 ? 2 * x * x : 1 - (-2 * x + 2) ** 2 / 2);
  if (response === 'direct') return t < 0.04 ? 0 : 1 + 0.07 * Math.sin(t * 38) * Math.exp(-t * 2.2);
  if (response === 'fast') return ease(t / 0.3);
  if (response === 'current') return Math.floor(ease(t / 0.9) * 5) / 5;
  return ease(t / 0.9);
}

function graphPath(level: (seconds: number, half: 0 | 1) => number): string {
  const half = CUT_MS / 1000;
  const points: string[] = [];
  for (let i = 0; i <= 140; i++) {
    const seconds = (i / 140) * 2 * half;
    const second: 0 | 1 = seconds < half ? 0 : 1;
    const v = level(seconds - second * half, second);
    points.push(`${((seconds / (2 * half)) * GW).toFixed(1)} ${(GH - 6 - v * (GH - 12)).toFixed(1)}`);
  }
  return 'M' + points.join(' L');
}

function ResponseGraph({ response }: { response: string }) {
  // The first cut goes to the second scene (up), the next back to the first (down).
  const light = graphPath((t, second) => (second ? 1 - lightAt(response, t) : lightAt(response, t)));
  const picture = graphPath((t, second) => (second ? (t < 0.001 ? 1 : 0) : t < 0.001 ? 0 : 1));
  return (
    <div className="pv-graph">
      <span className="pv-key"><span><i className="cut" />Picture</span><span><i className="follow" />Light</span></span>
      <svg viewBox={`0 0 ${GW} ${GH}`}>
        <path className="cut" d={picture} />
        <path className="follow" d={light} />
      </svg>
      <i className="pv-head" style={{ animationDuration: `${(2 * CUT_MS) / 1000}s` }} />
    </div>
  );
}
