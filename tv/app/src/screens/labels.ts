import type {
  ActiveFrom, Area, Brightness, ColourMode, DarkScenes, DetectedShape, FlashLimit, LinkState, NightFrom, PictureShape, ResponseMode,
  StillAction, TvOffAction,
} from '../service/protocol';

// Words for the engine's setting values. One place, so screens agree.

type Label = { title: string; desc: string };
type Short = Label & { short: string };

export const COLOUR: Record<ColourMode, Label> = {
  average: { title: 'Average', desc: 'A calm blend of each part of the picture.' },
  dominant: { title: 'Dominant', desc: 'The strongest colour in each part of the picture.' },
};

export const RESPONSE: Record<ResponseMode, Label & { tag?: string }> = {
  'output-clocked': { title: 'Smooth', desc: 'Eases into each new colour, 25 times a second.', tag: 'Default' },
  fast: { title: 'Fast', desc: 'Quicker fades. Dark scenes may flicker more.', tag: 'Experimental' },
  direct: { title: 'Direct', desc: 'No smoothing. Each reading goes straight to the lights.' },
  current: { title: 'Classic', desc: 'The earlier default, smoothed at the capture rate.' },
};

export const BRIGHTNESS: Record<Brightness, Label> = {
  dim: { title: 'Dim', desc: 'Softer than the picture. For a dark room.' },
  standard: { title: 'Standard', desc: 'The measured colour, unchanged.' },
  bright: { title: 'Bright', desc: 'Lifts dark scenes a little.' },
  brighter: { title: 'Brighter', desc: 'Lifts dark scenes more.' },
  brightest: { title: 'Brightest', desc: 'The strongest lift. Bright scenes stay as they are.' },
};

export const TV_OFF: Record<TvOffAction, Short> = {
  restore: { title: 'Restore my lights', desc: 'They go back to how they were before sync started.', short: 'Restore' },
  off: { title: 'Turn lights off', desc: 'The lights in this area switch off with the TV.', short: 'Lights off' },
  sunset: { title: 'Sunset', desc: 'They go back to how they were, then fade out slowly over 30 minutes.', short: 'Sunset' },
  scene: { title: 'A scene', desc: 'Recall one of your scenes. A scene sets its whole room.', short: 'Scene' },
};

export const STILL: Record<StillAction, Short> = {
  keep: { title: 'Keep the colours', desc: 'The lights hold the colours of the last picture.', short: 'Keep' },
  candle: { title: 'Candle', desc: 'A soft, warm flicker.', short: 'Candle' },
  fire: { title: 'Fireplace', desc: 'Deeper reds and oranges that dance.', short: 'Fireplace' },
  underwater: { title: 'Underwater', desc: 'Slow, shifting blues.', short: 'Underwater' },
  cosmos: { title: 'Cosmos', desc: 'Drifting purples and blues.', short: 'Cosmos' },
  enchant: { title: 'Enchant', desc: 'A gentle shimmer of soft colour.', short: 'Enchant' },
};

export const LINK: Record<LinkState, { label: string; tone: '' | 'warn' | 'bad' }> = {
  ok: { label: 'Connected', tone: '' },
  weak: { label: 'Weak signal', tone: 'warn' },
  lost: { label: 'Not responding', tone: 'bad' },
};

/** "1 light not responding", or '' when every light answers. */
export function healthLine(lights: { link: LinkState }[]): string {
  const lost = lights.filter((l) => l.link === 'lost').length;
  const weak = lights.filter((l) => l.link === 'weak').length;
  if (lost) return `${lost} light${lost === 1 ? '' : 's'} not responding`;
  if (weak) return `${weak} light${weak === 1 ? ' has' : 's have'} a weak signal`;
  return '';
}

/** The phrase with a capital first letter, to start a sentence. */
export const sentence = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;

/** "3 lights · 7 colour zones". A gradient strip or lamp is one light with several zones. */
export function areaLine(area: Area): string {
  const zones = area.layout?.length ?? 0;
  if (!area.lights) return count(zones, 'colour zone');
  return zones > area.lights ? `${count(area.lights, 'light')} · ${count(zones, 'colour zone')}` : count(area.lights, 'light');
}

export const SHAPE: Record<PictureShape, Short> = {
  full: { title: 'Full screen', desc: 'Reads the whole picture, as most shows fill it.', short: 'Full screen' },
  auto: { title: 'Auto', desc: 'Finds black bars by itself and reads around them.', short: 'Auto' },
  cinema: { title: 'Cinema', desc: 'For wide films with bars above and below.', short: 'Cinema' },
  four_three: { title: '4:3', desc: 'For older shows with bars at the sides.', short: '4:3' },
};
/** What Auto found, for Diagnostics and the Picture shape card. */
export const DETECTED: Record<DetectedShape, string> = {
  full: 'No bars', cinema: 'Bars above and below', four_three: 'Bars at the sides', boxed: 'Bars on every side',
};

export const DARK: Record<DarkScenes, Short> = {
  follow: { title: 'Follow the picture', desc: 'Dark scenes stay dimly lit, as the picture is.', short: 'Follow' },
  dark: { title: 'Go dark', desc: 'A light switches off when its part of the picture is nearly black.', short: 'Go dark' },
  glow: { title: 'Warm glow', desc: 'When the whole picture is dark, every light keeps a soft warm glow.', short: 'Warm glow' },
  hold: { title: 'Hold, then fade', desc: 'Follows the picture. A fully black screen keeps the last colours for half a second, then fades them out over 2 seconds.', short: 'Hold, then fade' },
};

export const FLASH: Record<FlashLimit, Short> = {
  off: { title: 'Off', desc: 'Lights follow every change at once.', short: 'Off' },
  on: { title: 'On', desc: 'Sudden full-screen flashes brighten over about half a second. Colour still changes at once.', short: 'On' },
};

/** "From 18:00", "After sunset", "Always". */
export function activeLabel(value: ActiveFrom): Short {
  if (value === 'always') return { title: 'Always', desc: 'Sync runs whenever it is on.', short: 'Always' };
  if (value === 'sunset') return { title: 'After sunset', desc: 'From sunset where your bridge is, until 5:00.', short: 'After sunset' };
  return { title: 'From ' + value, desc: `Sync starts at ${value} and stops at 5:00.`, short: 'From ' + value };
}

export function nightLabel(value: NightFrom): Short {
  if (value === 'off') return { title: 'Off', desc: 'The same brightness and colours all night.', short: 'Off' };
  return { title: 'From ' + value, desc: `Dimmer, warmer and calmer from ${value} until 6:00.`, short: 'From ' + value };
}

/** "Max 60 % · Floor 10 %", or "Full range". */
export function limitLabel(max: number, min: number): string {
  if (max >= 100 && min <= 0) return 'Full range';
  return [max < 100 ? `Max ${max} %` : '', min > 0 ? `Floor ${min} %` : ''].filter(Boolean).join(' · ');
}
