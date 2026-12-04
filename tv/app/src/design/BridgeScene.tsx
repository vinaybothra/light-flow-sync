import type { CSSProperties } from 'react';
import './bridge-scene.css';

export type BridgePhase = 'idle' | 'ready' | 'waiting';
export type BridgeModel = 'v2' | 'pro';

// BSB003 is the Pro; every other or missing id gets the common square bridge.
export function bridgeModel(modelId?: string): BridgeModel {
  return modelId?.trim().toUpperCase() === 'BSB003' ? 'pro' : 'v2';
}

// Light on a wall facing plane angle phi (degrees, y down), lit from the front left.
const light = (phi: number) => ((1 + Math.cos(((phi - 186) * Math.PI) / 180)) / 2).toFixed(3);
// Each facet blends from the light at its left edge to its right edge, so
// neighbours meet at the same shade and the seams disappear.
const shade = (phi: number, half: number) => ({ '--k1': light(phi + half), '--k2': light(phi - half) });

type Wall = { sx: number; sy: number; phi: number; edge?: boolean };

// Corners are arcs of flat facets, and the button's side is a ring of them. The step
// is the angle each facet covers. Every facet is a 3D layer, and on a TV each one costs
// frames even when nothing moves (22.5°: 59 fps, 11.25°: 52, 7.5°: 40), so the facets
// stay coarse and a rounded base underneath (.bs-base) gives the outline its true curve.
export const DETAIL = { corner: 22.5, button: 24 };
const rad = (deg: number) => (deg * Math.PI) / 180;
// Width and distance from the arc's centre of a facet inscribed in it, per unit radius.
const facet = (half: number) => ({ '--chord': (2 * Math.sin(rad(half))).toFixed(4), '--apothem': Math.cos(rad(half)).toFixed(4) });

// Facet centres across one corner arc, kept to the part the camera can see.
const arc = (step: number, from: number, to: number, lo: number, hi: number) => {
  const out: number[] = [];
  for (let phi = from + step / 2; phi < to; phi += step) if (phi > lo && phi < hi) out.push(phi);
  return out;
};

// Only the walls the camera can see (normals from about 22° to 225°), so the
// body is solid without drawing the back half.
const walls = (step: number): Wall[] => [
  ...arc(step, 0, 90, 22, 90).map((phi) => ({ sx: 1, sy: 1, phi })),
  { sx: 0, sy: 1, phi: 90, edge: true },
  ...arc(step, 90, 180, 90, 180).map((phi) => ({ sx: -1, sy: 1, phi })),
  { sx: -1, sy: 0, phi: 180, edge: true },
  ...arc(step, 180, 270, 180, 226).map((phi) => ({ sx: -1, sy: -1, phi })),
];

// Button side: facets covering the visible half and a bit, from 32° to 224°.
const buttonSide = (step: number) => Array.from({ length: Math.ceil(192 / step) }, (_, i) => 32 + step / 2 + i * step);

const vars = (v: Record<string, string | number>) => v as CSSProperties;

// A bridge drawn with CSS 3D: faceted walls give the body and the button real
// sides, the button sinks into the body, and a pad comes down to press it.
export function BridgeScene({ phase, model = 'v2', detail = DETAIL }: { phase: BridgePhase; model?: BridgeModel; detail?: typeof DETAIL }) {
  const cornerHalf = detail.corner / 2;
  const buttonHalf = detail.button / 2;
  const cornerFacet = facet(cornerHalf);
  const buttonFacet = facet(buttonHalf);
  return (
    <div className={`bs bs-${phase} bs-${model}`} aria-hidden>
      <i className="bs-glow" />
      <i className="bs-floor" />
      <div className="bs-float">
        <div className="bs-tilt">
          <i className="bs-base" />
          {walls(detail.corner).map((w) => (
            <i
              key={w.phi}
              className={'bs-wall' + (w.edge ? ' bs-wall-edge' : '')}
              style={vars({ '--sx': w.sx, '--sy': w.sy, '--a': `${w.phi - 90}deg`, ...shade(w.phi, w.edge ? 0 : cornerHalf), ...(w.edge ? {} : cornerFacet) })}
            />
          ))}
          <i className="bs-top" />
          <i className="bs-halo" />
          <i className="bs-ring" />
          <i className="bs-ripple" />
          <i className="bs-ripple bs-ripple-2" />
          <i className="bs-led bs-led-1" />
          <i className="bs-led bs-led-2" />
          <i className="bs-led bs-led-3" />
          <div className="bs-btn">
            {buttonSide(detail.button).map((phi) => (
              <i key={phi} className="bs-btn-side" style={vars({ '--a': `${phi - 90}deg`, ...shade(phi, buttonHalf), ...buttonFacet })} />
            ))}
            <i className="bs-btn-cap" />
          </div>
          <i className="bs-pad" />
        </div>
      </div>
    </div>
  );
}
