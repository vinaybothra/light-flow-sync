import { frameRate, subscribeFrameRate } from '../design/frameRate';

// Development only: find out what costs frames on a real TV. Each variant switches one
// thing off with a style rule, runs for a few seconds and reports the frame rate it
// measured. Started by a build made with VITE_PROBE=1 (see tv/packaging/build.sh).

const VARIANTS: [name: string, css: string][] = [
  ['base', ''],
  ['all-still', '*,*::before,*::after{animation:none!important;transition:none!important}'],
  ['moving-layer', '.ambient{inset:-280px;will-change:transform;animation:probe-drift 9s ease-in-out infinite alternate}@keyframes probe-drift{to{transform:translate3d(220px,150px,0)}}'],
  ['no-scene', '.bs-scene,.pv{display:none}'],
  ['no-ring-halo', '.room-ring .halo{display:none}'],
  ['no-ring', '.room-ring{display:none}'],
  ['no-lamp-glow', '.lamp b{display:none}'],
  ['still-glows', '.lamp b,.light i{animation:none!important}'],
  ['no-poll', ''],
  ['base-again', ''],
];

const SETTLE_MS = 1500;
const SAMPLES = 5;

/** Time between frames, in whole milliseconds, as "17,17,33,…". Shows whether slow
 *  frames come at a steady beat (the display's own rate) or at random (real load). */
function frameGaps(count: number): Promise<string> {
  return new Promise((resolve) => {
    const gaps: number[] = [];
    let last = 0;
    const tick = (now: number) => {
      if (last) gaps.push(Math.round(now - last));
      last = now;
      if (gaps.length < count) requestAnimationFrame(tick);
      else resolve(gaps.join(','));
    };
    requestAnimationFrame(tick);
  });
}

export interface Pausable {
  start(): void;
  stop(): void;
}

export async function runProbe(post: (event: string, extra: Record<string, unknown>) => Promise<unknown>, client: Pausable, delayMs = 6000) {
  const style = document.createElement('style');
  document.head.appendChild(style);
  const wait = (ms: number) => new Promise<void>((resolve) => window.setTimeout(resolve, ms));
  await wait(delayMs);
  for (const [name, css] of VARIANTS) {
    style.textContent = css;
    if (name === 'no-poll') client.stop();
    await wait(SETTLE_MS);
    const fps: number[] = [];
    const worst: number[] = [];
    await new Promise<void>((resolve) => {
      const off = subscribeFrameRate(() => {
        fps.push(frameRate().fps);
        worst.push(frameRate().worstMs);
        if (fps.length >= SAMPLES) {
          off();
          resolve();
        }
      });
    });
    const gaps = await frameGaps(240);
    if (name === 'no-poll') client.start();
    await post('probe', { name, fps, worst, gaps });
  }
  style.remove();
  await post('probe-done', {});
}
