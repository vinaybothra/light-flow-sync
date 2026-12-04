import { frameRate, subscribeFrameRate } from '../design/frameRate';
import { engineVersion } from '../platform';
import { runProbe, type Pausable } from './probe';

// Development only. A build made with VITE_REPORT_URL posts what the launcher measures
// (screen, focus, frame rate, service state) to that address, so a TV can be checked
// from the desk. Release builds leave the variable unset and contain no address.

const URL: string = import.meta.env.VITE_REPORT_URL || '';

let context: () => Record<string, unknown> = () => ({});
let extra: Record<string, unknown> = {};

/** Adds to what the next reports carry, for the test patterns. */
export function reportExtra(values: Record<string, unknown>) {
  extra = { ...extra, ...values };
}

export function reportContext(read: () => Record<string, unknown>) {
  context = read;
}

export function startReport(client: Pausable) {
  if (!URL) return;
  const post = (event: string, more: Record<string, unknown> = {}) =>
    fetch(URL, { method: 'POST', mode: 'no-cors', body: JSON.stringify({ stage: event, payload: { ...context(), ...extra, ...more } }) }).catch(() => undefined);
  void post('boot', { engine: engineVersion(), ua: navigator.userAgent, viewport: `${window.innerWidth}x${window.innerHeight}` });
  subscribeFrameRate(() => void post('tick', { ...frameRate() }));
  window.addEventListener('keydown', (e) => window.setTimeout(() => void post('key', { key: e.keyCode }), 400));
  window.addEventListener('error', (e) => void post('error', { message: String(e.message) }));
  if (import.meta.env.VITE_PROBE) void runProbe(post, client);
}
