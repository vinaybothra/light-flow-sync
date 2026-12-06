// The service speaks in string pairs (tv/shared/PanelProtocol.cs). This file turns a
// reply into typed status. A missing key means "empty"; a value this launcher does not
// know falls back to the default, so a newer service never breaks the menu.

export type Pairs = Record<string, string>;

/** A layout point is x (left to right), y (back to front) and, when the service sends it, z (floor to ceiling), each from -1 to 1. */
export type Point = [number, number, number?];
/** fixtures: per light, the layout index of the channel that colours each of its segments, in segment order. */
export type Area = { id: string; name: string; lights?: number; layout?: Point[]; fixtures?: number[][] };
/** `model` is the bridge's model id, for example BSB002; empty when the service does not know it. */
export type Bridge = { id: string; ip: string; name: string; model: string };

export const SETUP_STAGES = ['ready', 'welcome', 'bridges', 'button', 'areas', 'resetting', 'reset_failed'] as const;
export type SetupStage = (typeof SETUP_STAGES)[number];
/** busy: another app streams to the lights. resting: an effect plays while the picture is still.
 *  scheduled: outside the active hours, so the lights are left alone. */
export const SERVICE_STATES = ['waiting', 'connecting', 'streaming', 'retrying', 'restoring', 'stopped', 'error', 'setup', 'busy', 'resting', 'off', 'scheduled'] as const;
export type ServiceState = (typeof SERVICE_STATES)[number];

export const COLOUR_MODES = ['average', 'dominant'] as const;
/** In the order the Response picker lists them. */
export const RESPONSE_MODES = ['output-clocked', 'fast', 'direct', 'current'] as const;
export const BRIGHTNESS_LEVELS = ['dim', 'standard', 'bright', 'brighter', 'brightest'] as const;
export const TV_OFF_ACTIONS = ['restore', 'off', 'sunset', 'scene'] as const;
export const STILL_ACTIONS = ['keep', 'candle', 'fire', 'underwater', 'cosmos', 'enchant'] as const;
export const PICTURE_SHAPES = ['full', 'auto', 'cinema', 'four_three'] as const;
export const DETECTED_SHAPES = ['full', 'cinema', 'four_three', 'boxed'] as const;
export const DARK_SCENES = ['follow', 'dark', 'glow'] as const;
export const FLASH_LIMITS = ['off', 'on'] as const;
export const ACTIVE_FROM = ['always', 'sunset', '17:00', '18:00', '19:00', '20:00'] as const;
export const NIGHT_FROM = ['off', '18:00', '19:00', '20:00', '21:00', '22:00', '23:00', '00:00'] as const;
export const LIGHT_MAX = [100, 80, 60, 40, 20] as const;
export const LIGHT_FLOOR = [0, 5, 10, 20] as const;
export const LINK_STATES = ['ok', 'weak', 'lost'] as const;
export const UPDATE_STATES = ['none', 'ready', 'installing'] as const;

export type ColourMode = (typeof COLOUR_MODES)[number];
export type ResponseMode = (typeof RESPONSE_MODES)[number];
export type Brightness = (typeof BRIGHTNESS_LEVELS)[number];
export type TvOffAction = (typeof TV_OFF_ACTIONS)[number];
export type StillAction = (typeof STILL_ACTIONS)[number];
export type PictureShape = (typeof PICTURE_SHAPES)[number];
export type DetectedShape = (typeof DETECTED_SHAPES)[number];
export type DarkScenes = (typeof DARK_SCENES)[number];
export type FlashLimit = (typeof FLASH_LIMITS)[number];
export type ActiveFrom = (typeof ACTIVE_FROM)[number];
export type NightFrom = (typeof NIGHT_FROM)[number];
export type LinkState = (typeof LINK_STATES)[number];
export type UpdateState = (typeof UPDATE_STATES)[number];

/** A light's limits in percent of full; index is its place in the area's fixtures. */
export type LightLimit = { index: number; max: number; min: number };
/** Capture-to-light timings over the last 10 s, from the sender. */
export type Latency = {
  totalMs: number; p95Ms: number; maxMs: number; captureMs: number; waitMs: number;
  framesHz: number; sentHz: number; skipped: number; skippedPct: number; skippedTotal: number;
};

/** index: the light's place in the area's fixtures. */
export type LightHealth = { index: number; name: string; product: string; link: LinkState; update: UpdateState };
export type Accessory = { name: string; battery: number; low: boolean };
/** The bridge's model id (BSB002, BSB003), product name and software version; empty when unknown. */
export type BridgeInfo = { model: string; product: string; software: string };
export type Health = { lights: LightHealth[]; accessories: Accessory[]; bridgeUpdate: UpdateState; bridge: BridgeInfo };
/** What Diagnostics shows about the TV. Empty or null where the TV does not say. */
export type TvDetails = { model: string; year: number | null; firmware: string; resolution: string; network: '' | 'wired' | 'wireless'; tizen: string };
export type Scene = { id: string; name: string; room: string };
/** A Hue dimmer switch on the bridge, and whether it steers sync. Battery is null when the bridge does not say. */
export type DimmerSwitch = { id: string; name: string; on: boolean; battery: number | null; low: boolean };

export interface Setup {
  context: string;
  stage: SetupStage;
  busy: boolean;
  bridges: Bridge[];
  areas: Area[];
  message: string;
  bridgeIp: string;
  request: string;
}

export interface Status {
  version: string;
  enabled: boolean;
  sending: boolean;
  state: ServiceState;
  area: string;
  areaId: string;
  areas: Area[];
  areasError: string;
  areasLoading: boolean;
  stats: string;
  warning: string;
  error: string;
  startup: string;
  shutdown: string;
  colourMode: ColourMode;
  responseMode: ResponseMode;
  brightness: Brightness;
  /** What the lights do when the TV turns off. */
  whenTvOff: TvOffAction;
  tvOffScene: string;
  tvOffSceneName: string;
  /** What plays while the picture is still: keep, or an effect name. */
  whenStill: StillAction;
  /** Null until the service has read it. */
  health: Health | null;
  /** Null until the service has read them; empty when no scene includes the area's lights. */
  scenes: Scene[] | null;
  lightColours: string[];
  captureProblem: string;
  /** The Advanced settings. Each defaults to the old behaviour. */
  pictureShape: PictureShape;
  activeFrom: ActiveFrom;
  nightFrom: NightFrom;
  darkScenes: DarkScenes;
  flashLimit: FlashLimit;
  lightLimits: LightLimit[];
  /** Null until the service has asked the bridge for its location. */
  sunsetKnown: boolean | null;
  /** What Auto sees. Null unless Auto is chosen and has decided. */
  shapeDetected: DetectedShape | null;
  /** "HH:mm" when the active hours open; empty when they never close. */
  syncStarts: string;
  nightActive: boolean;
  /** The step the dimmer switches left sync's brightness at, 10 to 100 %. */
  dimmerLevel: number;
  /** The bridge's dimmer switches. Null until the service has read them. */
  switches: DimmerSwitch[] | null;
  latency: Latency | null;
  /** Null until the service has read the TV's details. */
  tv: TvDetails | null;
  setup: Setup;
}

type Json = Record<string, unknown>;
const isRecord = (v: unknown): v is Json => typeof v === 'object' && v !== null && !Array.isArray(v);
const text = (v: unknown, fallback = '') => (typeof v === 'string' ? v : typeof v === 'number' ? String(v) : fallback);
const isIndex = (v: unknown): v is number => Number.isInteger(v) && (v as number) >= 0;

/** The value when it is one of the known ones, otherwise the fallback. */
export function oneOf<T extends string>(value: string | undefined, known: readonly T[], fallback: T): T {
  return value !== undefined && (known as readonly string[]).includes(value) ? (value as T) : fallback;
}

// The JSON fields arrive four times a second and rarely change. Each is parsed once per
// distinct string, so an unchanged field gives back the very same object and the screens
// that draw it can skip the work.
const parsed = new Map<string, { raw: string; value: unknown }>();
function cached<T>(field: string, raw: string | undefined, parse: (raw: string) => T): T | null {
  if (!raw) return null;
  const hit = parsed.get(field);
  if (hit && hit.raw === raw) return hit.value as T;
  let value: T | null;
  try {
    value = parse(raw);
  } catch {
    value = null;
  }
  parsed.set(field, { raw, value });
  return value;
}

function list<T>(field: string, raw: string | undefined, read: (item: unknown) => T | null): T[] | null {
  return cached(field, raw, (json) => {
    const items: unknown = JSON.parse(json);
    return Array.isArray(items) ? items.map(read).filter((item): item is T => item !== null) : null;
  });
}

function point(p: unknown): Point | null {
  if (!Array.isArray(p) || (p.length !== 2 && p.length !== 3)) return null;
  const n = p.map(Number);
  if (!n.every(Number.isFinite)) return null;
  return n.length === 3 ? [n[0]!, n[1]!, n[2]] : [n[0]!, n[1]!];
}

function area(item: unknown): Area | null {
  if (!isRecord(item) || typeof item.id !== 'string') return null;
  const layout = Array.isArray(item.layout) ? item.layout.map(point).filter((p): p is Point => p !== null) : undefined;
  const size = layout?.length ?? 0;
  const fixtures =
    Array.isArray(item.fixtures) && item.fixtures.length > 0 &&
    item.fixtures.every((f: unknown) => Array.isArray(f) && f.length > 0 && f.every((i: unknown) => isIndex(i) && i < size))
      ? (item.fixtures as number[][])
      : undefined;
  return { id: item.id, name: text(item.name) || 'Unnamed area', lights: typeof item.lights === 'number' ? item.lights : undefined, layout, fixtures };
}

function bridge(item: unknown): Bridge | null {
  if (!isRecord(item)) return null;
  const id = item.Id ?? item.id;
  if (typeof id !== 'string') return null;
  return { id, ip: text(item.Ip ?? item.ip), name: text(item.Name ?? item.name) || 'Hue Bridge', model: text(item.Model ?? item.model) };
}

function health(json: string): Health | null {
  const h: unknown = JSON.parse(json);
  if (!isRecord(h) || !Array.isArray(h.lights)) return null;
  return {
    lights: h.lights.filter(isRecord).filter((l) => isIndex(l.index)).map((l) => ({
      index: l.index as number,
      name: text(l.name) || 'Light',
      product: text(l.product),
      link: oneOf(text(l.link), LINK_STATES, 'ok'),
      update: oneOf(text(l.update), UPDATE_STATES, 'none'),
    })),
    accessories: Array.isArray(h.accessories)
      ? h.accessories.filter(isRecord).filter((a) => typeof a.battery === 'number' && Number.isFinite(a.battery))
          .map((a) => ({ name: text(a.name) || 'Accessory', battery: a.battery as number, low: a.low === true }))
      : [],
    bridgeUpdate: oneOf(isRecord(h.bridge) ? text(h.bridge.update) : '', UPDATE_STATES, 'none'),
    bridge: isRecord(h.bridge)
      ? { model: text(h.bridge.model), product: text(h.bridge.product), software: text(h.bridge.software) }
      : { model: '', product: '', software: '' },
  };
}

function tvDetails(json: string): TvDetails | null {
  const t: unknown = JSON.parse(json);
  if (!isRecord(t)) return null;
  const network = text(t.network);
  return {
    model: text(t.model), year: Number.isInteger(t.year) ? (t.year as number) : null, firmware: text(t.firmware),
    resolution: text(t.resolution), network: network === 'wired' || network === 'wireless' ? network : '', tizen: text(t.tizen),
  };
}

function scene(item: unknown): Scene | null {
  return isRecord(item) && typeof item.id === 'string' ? { id: item.id, name: text(item.name) || 'Scene', room: text(item.room) } : null;
}

function limit(item: unknown): LightLimit | null {
  return isRecord(item) && isIndex(item.index) && Number.isInteger(item.max) && Number.isInteger(item.min)
    ? { index: item.index, max: item.max as number, min: item.min as number }
    : null;
}

function dimmerSwitch(item: unknown): DimmerSwitch | null {
  if (!isRecord(item) || typeof item.id !== 'string' || !item.id) return null;
  const battery = Number.isInteger(item.battery) ? Math.max(0, Math.min(100, item.battery as number)) : null;
  return { id: item.id, name: text(item.name) || 'Dimmer switch', on: item.on !== false, battery, low: item.low === true };
}

function level(value: string | undefined): number {
  const n = Number(value);
  return Number.isInteger(n) && n >= 10 && n <= 100 ? n : 100;
}

function latency(json: string): Latency | null {
  const l: unknown = JSON.parse(json);
  const n = (v: unknown) => (typeof v === 'number' && Number.isFinite(v) ? v : 0);
  return isRecord(l) && typeof l.total_ms === 'number'
    ? { totalMs: n(l.total_ms), p95Ms: n(l.total_p95_ms), maxMs: n(l.total_max_ms), captureMs: n(l.capture_ms), waitMs: n(l.wait_ms),
        framesHz: n(l.frames_hz), sentHz: n(l.sent_hz), skipped: n(l.skipped), skippedPct: n(l.skipped_pct), skippedTotal: n(l.skipped_total) }
    : null;
}

function colours(value: string): string[] {
  if (value.length > 139) return [];
  const parts = value.split(',');
  return parts.length <= 20 && parts.every((c) => /^[0-9a-fA-F]{6}$/.test(c)) ? parts.map((c) => '#' + c) : [];
}

const NO_COLOURS: string[] = [];
const NONE: never[] = [];

export function parseStatus(p: Pairs): Status {
  return {
    version: p.version || '',
    enabled: p.enabled === 'true',
    sending: p.sending === 'true',
    state: oneOf(p.state, SERVICE_STATES, 'error'),
    area: p.area || '',
    areaId: p.area_id || '',
    areas: list('areas', p.areas, area) ?? NONE,
    areasError: p.areas_error || '',
    areasLoading: p.areas_loading === 'true',
    stats: p.stats || '',
    warning: p.warning || '',
    error: p.error || '',
    startup: p.startup || '',
    shutdown: p.shutdown || '',
    colourMode: oneOf(p.colour_mode, COLOUR_MODES, 'average'),
    responseMode: oneOf(p.response_mode, RESPONSE_MODES, 'output-clocked'),
    brightness: oneOf(p.brightness, BRIGHTNESS_LEVELS, 'standard'),
    whenTvOff: oneOf(p.when_tv_off, TV_OFF_ACTIONS, 'off'),
    tvOffScene: p.tv_off_scene || '',
    tvOffSceneName: p.tv_off_scene_name || '',
    whenStill: oneOf(p.when_still, STILL_ACTIONS, 'fire'),
    health: cached('health', p.health, health),
    // The service leaves the key out until it has read the scenes, and sends "[]" for none.
    scenes: p.scenes === undefined ? null : list('scenes', p.scenes, scene) ?? NONE,
    lightColours: cached('light_colours', p.light_colours, colours) ?? NO_COLOURS,
    captureProblem: p.capture_problem || '',
    pictureShape: oneOf(p.picture_shape, PICTURE_SHAPES, 'full'),
    activeFrom: oneOf(p.active_from, ACTIVE_FROM, '17:00'),
    nightFrom: oneOf(p.night_from, NIGHT_FROM, '18:00'),
    darkScenes: oneOf(p.dark_scenes, DARK_SCENES, 'glow'),
    flashLimit: oneOf(p.flash_limit, FLASH_LIMITS, 'on'),
    lightLimits: list('light_limits', p.light_limits, limit) ?? NONE,
    sunsetKnown: p.sunset_known === 'true' ? true : p.sunset_known === 'false' ? false : null,
    shapeDetected: p.shape_detected ? oneOf<DetectedShape | ''>(p.shape_detected, DETECTED_SHAPES, '') || null : null,
    syncStarts: p.sync_starts || '',
    nightActive: p.night_active === 'true',
    dimmerLevel: level(p.dimmer_level),
    switches: p.switches === undefined ? null : list('switches', p.switches, dimmerSwitch) ?? NONE,
    latency: cached('latency', p.latency, latency),
    tv: cached('tv', p.tv, tvDetails),
    setup: {
      context: p.setup_context || '',
      stage: oneOf(p.setup_stage, SETUP_STAGES, 'ready'),
      busy: p.setup_busy === 'true',
      bridges: list('setup_bridges', p.setup_bridges, bridge) ?? NONE,
      areas: list('setup_areas', p.setup_areas, area) ?? NONE,
      message: p.setup_message || '',
      bridgeIp: p.setup_bridge_ip || '',
      request: p.setup_request || '',
    },
  };
}
