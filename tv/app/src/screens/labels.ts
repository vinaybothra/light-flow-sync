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
};

const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;

/** "3 lights · 7 colour zones". A gradient strip or lamp is one light with several zones. */
export function areaLine(area: Area): string {
  const zones = area.layout?.length ?? 0;
  if (!area.lights) return count(zones, 'colour zone');
  return zones > area.lights ? `${count(area.lights, 'light')} · ${count(zones, 'colour zone')}` : count(area.lights, 'light');
}
