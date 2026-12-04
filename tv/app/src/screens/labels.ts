import type { Area } from '../service/protocol';

// Words for the engine's setting values. One place, so screens agree.

export const COLOUR: Record<string, { title: string; desc: string }> = {
  average: { title: 'Average', desc: 'A calm blend of each part of the picture.' },
  dominant: { title: 'Dominant', desc: 'The strongest colour in each part of the picture.' },
};

export const RESPONSE: Record<string, { title: string; desc: string; tag?: string }> = {
  'output-clocked': { title: 'Smooth', desc: 'Eases into each new colour, 25 times a second.', tag: 'Default' },
  fast: { title: 'Fast', desc: 'Quicker fades. Dark scenes may flicker more.', tag: 'Experimental' },
  direct: { title: 'Direct', desc: 'No smoothing. Each reading goes straight to the lights.' },
  current: { title: 'Classic', desc: 'The earlier default, smoothed at the capture rate.' },
};
export const RESPONSE_ORDER = ['output-clocked', 'fast', 'direct', 'current'];

export const BRIGHTNESS: Record<string, { title: string; desc: string }> = {
  dim: { title: 'Dim', desc: 'Softer than the picture. For a dark room.' },
  standard: { title: 'Standard', desc: 'The measured colour, unchanged.' },
  bright: { title: 'Bright', desc: 'Lifts dark scenes a little.' },
  brighter: { title: 'Brighter', desc: 'Lifts dark scenes more.' },
  brightest: { title: 'Brightest', desc: 'The strongest lift. Bright scenes stay as they are.' },
};

export const TV_OFF: Record<string, { title: string; desc: string; short: string }> = {
  restore: { title: 'Restore my lights', desc: 'They go back to how they were before sync started.', short: 'Restore' },
  off: { title: 'Turn lights off', desc: 'The lights in this area switch off with the TV.', short: 'Lights off' },
  sunset: { title: 'Sunset', desc: 'They go back to how they were, then fade out slowly over 30 minutes.', short: 'Sunset' },
  scene: { title: 'A scene', desc: 'Recall one of your scenes. A scene sets its whole room.', short: 'Scene' },
};

export const STILL: Record<string, { title: string; desc: string; short: string }> = {
  keep: { title: 'Keep the colours', desc: 'The lights hold the last picture, as they do today.', short: 'Keep' },
  candle: { title: 'Candle', desc: 'A soft, warm flicker.', short: 'Candle' },
  fire: { title: 'Fireplace', desc: 'Deeper reds and oranges that dance.', short: 'Fireplace' },
  underwater: { title: 'Underwater', desc: 'Slow, shifting blues.', short: 'Underwater' },
  cosmos: { title: 'Cosmos', desc: 'Drifting purples and blues.', short: 'Cosmos' },
  enchant: { title: 'Enchant', desc: 'A gentle shimmer of soft colour.', short: 'Enchant' },
};

export const LINK: Record<string, { label: string; tone: '' | 'warn' | 'bad' }> = {
  ok: { label: 'Connected', tone: '' },
  weak: { label: 'Weak signal', tone: 'warn' },
  lost: { label: 'Not responding', tone: 'bad' },
};

/** "1 light not responding", or '' when every light answers. */
export function healthLine(lights: { link: string }[]): string {
  const lost = lights.filter((l) => l.link === 'lost').length;
  const weak = lights.filter((l) => l.link === 'weak').length;
  if (lost) return `${lost} light${lost === 1 ? '' : 's'} not responding`;
  if (weak) return `${weak} light${weak === 1 ? ' has' : 's have'} a weak signal`;
  return '';
}

const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;

/** "3 lights · 7 colour zones". A gradient strip or lamp is one light with several zones. */
export function areaLine(area: Area): string {
  const zones = area.layout?.length ?? 0;
  if (!area.lights) return count(zones, 'colour zone');
  return zones > area.lights ? `${count(area.lights, 'light')} · ${count(zones, 'colour zone')}` : count(area.lights, 'light');
}
