// The service speaks in string pairs (tv/shared/PanelProtocol.cs). This file turns a
// reply into typed status. A missing key means "empty".

export type Pairs = Record<string, string>;

/** A layout point is x (left to right), y (back to front) and, when the service sends it, z (floor to ceiling), each from -1 to 1. */
/** fixtures: per light, the layout index of the channel that colours each of its segments, in segment order. */
export type Area = { id: string; name: string; lights?: number; layout?: [number, number, number?][]; fixtures?: number[][] };
/** `model` is the bridge's model id, for example BSB002; empty when the service does not know it. */
export type Bridge = { id: string; ip: string; name: string; model: string };

export type SetupStage = 'ready' | 'welcome' | 'bridges' | 'button' | 'areas' | 'resetting' | 'reset_failed';
/** busy: another app streams to the lights. resting: an effect plays while the picture is still.
 *  scheduled: outside the active hours, so the lights are left alone. */
export type ServiceState = 'waiting' | 'connecting' | 'streaming' | 'retrying' | 'restoring' | 'stopped' | 'error' | 'setup' | 'busy' | 'resting' | 'off' | 'scheduled';

export const COLOUR_MODES = ['average', 'dominant'] as const;
export const RESPONSE_MODES = ['current', 'direct', 'output-clocked', 'fast'] as const;
export const BRIGHTNESS_LEVELS = ['dim', 'standard', 'bright', 'brighter', 'brightest'] as const;
export const TV_OFF_ACTIONS = ['restore', 'off', 'sunset', 'scene'] as const;
export const STILL_ACTIONS = ['keep', 'candle', 'fire', 'underwater', 'cosmos', 'enchant'] as const;
export const PICTURE_SHAPES = ['full', 'auto', 'cinema', 'four_three'] as const;
export const DARK_SCENES = ['follow', 'dark', 'glow'] as const;
export const FLASH_LIMITS = ['off', 'on'] as const;
export const ACTIVE_FROM = ['always', 'sunset', '17:00', '18:00', '19:00', '20:00'] as const;
export const NIGHT_FROM = ['off', '22:00', '23:00', '00:00'] as const;
export const LIGHT_MAX = [100, 80, 60, 40, 20] as const;
export const LIGHT_FLOOR = [0, 5, 10, 20] as const;

/** A light's limits in percent of full; index is its place in the area's fixtures. */
export type LightLimit = { index: number; max: number; min: number };
/** Capture-to-light timings over the last 10 s, from the sender. */
export type Latency = {
  totalMs: number; p95Ms: number; maxMs: number; captureMs: number; waitMs: number;
  framesHz: number; sentHz: number; skipped: number; skippedPct: number; skippedTotal: number;
};

/** link: ok, weak or lost. update: none, ready or installing. index: the light's place in the area's fixtures. */
export type LightHealth = { index: number; name: string; product: string; link: string; update: string };
export type Health = { lights: LightHealth[]; accessories: { name: string; battery: number; low: boolean }[]; bridgeUpdate: string };
export type Scene = { id: string; name: string; room: string };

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
  colourMode: string;
  responseMode: string;
  brightness: string;
  /** What the lights do when the TV turns off: restore, off, sunset or scene. */
  whenTvOff: string;
  tvOffScene: string;
  tvOffSceneName: string;
  /** What plays while the picture is still: keep, or an effect name. */
  whenStill: string;
  /** Null until the service has read it. */
  health: Health | null;
  scenes: Scene[];
  lightColours: string[];
  captureProblem: string;
  /** The Advanced settings. Each defaults to the old behaviour. */
  pictureShape: string;
  activeFrom: string;
  nightFrom: string;
  darkScenes: string;
  flashLimit: string;
  lightLimits: LightLimit[];
  /** Null until the service has asked the bridge for its location. */
  sunsetKnown: boolean | null;
  /** What Auto sees: full, cinema, four_three or boxed. Empty unless Auto is chosen. */
  shapeDetected: string;
  /** "HH:mm" when the active hours open; empty when they never close. */
  syncStarts: string;
  nightActive: boolean;
  latency: Latency | null;
  setup: Setup;
}

const STAGES: SetupStage[] = ['ready', 'welcome', 'bridges', 'button', 'areas', 'resetting', 'reset_failed'];

function list<T>(json: string | undefined, read: (item: any) => T | null): T[] {
  if (!json) return [];
  try {
    const parsed = JSON.parse(json);
    return Array.isArray(parsed) ? (parsed.map(read).filter(Boolean) as T[]) : [];
  } catch {
    return [];
  }
}

function area(item: any): Area | null {
  if (!item || typeof item.id !== 'string') return null;
  const layout = Array.isArray(item.layout)
    ? item.layout.filter((p: any) => Array.isArray(p) && (p.length === 2 || p.length === 3)).map((p: any) => p.map(Number) as [number, number, number?])
    : undefined;
  const size = layout?.length ?? 0;
  const fixtures =
    Array.isArray(item.fixtures) && item.fixtures.length > 0 &&
    item.fixtures.every((f: any) => Array.isArray(f) && f.length > 0 && f.every((i: any) => Number.isInteger(i) && i >= 0 && i < size))
      ? (item.fixtures as number[][])
      : undefined;
  return { id: item.id, name: String(item.name || 'Unnamed area'), lights: typeof item.lights === 'number' ? item.lights : undefined, layout, fixtures };
}

function bridge(item: any): Bridge | null {
  const id = item && (item.Id ?? item.id);
  if (typeof id !== 'string') return null;
  return { id, ip: String(item.Ip ?? item.ip ?? ''), name: String(item.Name ?? item.name ?? 'Hue Bridge'), model: String(item.Model ?? item.model ?? '') };
}

function health(json: string | undefined): Health | null {
  if (!json) return null;
  try {
    const h = JSON.parse(json);
    if (!h || !Array.isArray(h.lights)) return null;
    return {
      lights: h.lights
        .filter((l: any) => l && Number.isInteger(l.index))
        .map((l: any) => ({ index: l.index, name: String(l.name || 'Light'), product: String(l.product || ''), link: String(l.link || 'ok'), update: String(l.update || 'none') })),
      accessories: Array.isArray(h.accessories)
        ? h.accessories.filter((a: any) => a && typeof a.battery === 'number').map((a: any) => ({ name: String(a.name || 'Accessory'), battery: a.battery, low: !!a.low }))
        : [],
      bridgeUpdate: String(h.bridge?.update || 'none'),
    };
  } catch {
    return null;
  }
}

function scene(item: any): Scene | null {
  return item && typeof item.id === 'string' ? { id: item.id, name: String(item.name || 'Scene'), room: String(item.room || '') } : null;
}

function limit(item: any): LightLimit | null {
  return item && Number.isInteger(item.index) && Number.isInteger(item.max) && Number.isInteger(item.min) ? { index: item.index, max: item.max, min: item.min } : null;
}

function latency(json: string | undefined): Latency | null {
  if (!json) return null;
  try {
    const l = JSON.parse(json);
    const n = (v: unknown) => (typeof v === 'number' && isFinite(v) ? v : 0);
    return l && typeof l.total_ms === 'number'
      ? { totalMs: n(l.total_ms), p95Ms: n(l.total_p95_ms), maxMs: n(l.total_max_ms), captureMs: n(l.capture_ms), waitMs: n(l.wait_ms),
          framesHz: n(l.frames_hz), sentHz: n(l.sent_hz), skipped: n(l.skipped), skippedPct: n(l.skipped_pct), skippedTotal: n(l.skipped_total) }
      : null;
  } catch {
    return null;
  }
}

function colours(value: string | undefined): string[] {
  if (!value || value.length > 139) return [];
  const parts = value.split(',');
  return parts.length <= 20 && parts.every((c) => /^[0-9a-fA-F]{6}$/.test(c)) ? parts.map((c) => '#' + c) : [];
}

export function parseStatus(p: Pairs): Status {
  const stage = p.setup_stage as SetupStage;
  return {
    version: p.version || '',
    enabled: p.enabled === 'true',
    sending: p.sending === 'true',
    state: (p.state || 'error') as ServiceState,
    area: p.area || '',
    areaId: p.area_id || '',
    areas: list(p.areas, area),
    areasError: p.areas_error || '',
    areasLoading: p.areas_loading === 'true',
    stats: p.stats || '',
    warning: p.warning || '',
    error: p.error || '',
    startup: p.startup || '',
    shutdown: p.shutdown || '',
    colourMode: p.colour_mode || 'average',
    responseMode: p.response_mode || 'output-clocked',
    brightness: p.brightness || 'standard',
    whenTvOff: p.when_tv_off || 'restore',
    tvOffScene: p.tv_off_scene || '',
    tvOffSceneName: p.tv_off_scene_name || '',
    whenStill: p.when_still || 'keep',
    health: health(p.health),
    scenes: list(p.scenes, scene),
    lightColours: colours(p.light_colours),
    captureProblem: p.capture_problem || '',
    pictureShape: p.picture_shape || 'full',
    activeFrom: p.active_from || 'always',
    nightFrom: p.night_from || 'off',
    darkScenes: p.dark_scenes || 'follow',
    flashLimit: p.flash_limit || 'off',
    lightLimits: list(p.light_limits, limit),
    sunsetKnown: p.sunset_known === 'true' ? true : p.sunset_known === 'false' ? false : null,
    shapeDetected: p.shape_detected || '',
    syncStarts: p.sync_starts || '',
    nightActive: p.night_active === 'true',
    latency: latency(p.latency),
    setup: {
      context: p.setup_context || '',
      stage: STAGES.includes(stage) ? stage : 'ready',
      busy: p.setup_busy === 'true',
      bridges: list(p.setup_bridges, bridge),
      areas: list(p.setup_areas, area),
      message: p.setup_message || '',
      bridgeIp: p.setup_bridge_ip || '',
      request: p.setup_request || '',
    },
  };
}
