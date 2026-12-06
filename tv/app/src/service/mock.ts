import { uuid } from '../platform';
import type { Pairs } from './protocol';
import type { Transport } from './transport';

// A stand-in for the service, for work in a desktop browser and for the demo build. It
// keeps state, so the setup flow and the pickers behave as they do on a TV. All names,
// ids and addresses are invented; addresses are from 192.0.2.0/24, kept for examples.
// Release builds leave this file out (see main.tsx).

export const SCENARIOS = ['setup', 'idle', 'syncing', 'error', 'busy-area', 'resting', 'lost-light', 'no-picture', 'no-service', 'scheduled', 'advanced', 'many'] as const;
export type Scenario = (typeof SCENARIOS)[number];

/** The scenario named by ?state= in the address, or idle. */
export function scenarioFrom(search: string): Scenario {
  const wanted = new URLSearchParams(search).get('state');
  return SCENARIOS.find((s) => s === wanted) ?? 'idle';
}

type MockArea = { id: string; name: string; lights: number; layout: number[][]; fixtures?: number[][] };

const AREAS: MockArea[] = [
  {
    id: '6f1b2c3d-0001-4a00-8000-000000000001',
    name: 'Living room',
    lights: 3,
    // Two gradient floor lamps beside the TV and a gradient strip behind it, as the Hue
    // app sets them up: seven colour zones, three lights.
    layout: [[0.4, 0.8, -0.4], [0.4, 0.8, 0], [0.4, 0.8, 0.4], [-0.4, 0.8, -0.4], [-0.4, 0.8, 0], [-0.4, 0.8, 0.4], [0, 0.8, 0.4]],
    fixtures: [[0, 0, 1, 1, 1, 2, 2], [3, 4, 5, 6, 2, 1, 0], [3, 3, 4, 4, 4, 5, 5]],
  },
  { id: '6f1b2c3d-0002-4a00-8000-000000000002', name: 'Den', lights: 4, layout: [[-0.5, 0.9, -0.2], [0.5, 0.9, -0.2], [-0.9, -0.6, 0.3], [0.9, -0.6, 0.3]] },
  { id: '6f1b2c3d-0003-4a00-8000-000000000003', name: 'Loft', lights: 2, layout: [[-0.6, 1, 0.1], [0.6, 1, 0.1]] },
];
const SCENES = [
  { id: '7a2b3c4d-0001-4b00-8000-000000000001', name: 'Relax', room: 'Living room' },
  { id: '7a2b3c4d-0002-4b00-8000-000000000002', name: 'Nightlight', room: 'Living room' },
  { id: '7a2b3c4d-0003-4b00-8000-000000000003', name: 'Sunset glow', room: 'Living room' },
];

// ?state=many: a large open-plan area, to try every list at full length. Ten lights with
// names as long as the Hue app's, twenty accessories and forty scenes. Everything at the
// top of this file is a plain value, never a call, so a release build drops all of it.
const MANY_LIGHTS = [
  ['Signe Gradient Floor Right', 'Hue gradient floor lamp'], ['Signe Gradient Floor Left', 'Hue gradient floor lamp'],
  ['Play Gradient Lightstrip TV', 'Hue gradient lightstrip'], ['Hue Go Portable Table Lamp', 'Hue Go'],
  ['Festavia String Lights Window', 'Hue Festavia string lights'], ['Ensis Pendant Dining Table', 'Hue Ensis pendant'],
  ['Lightguide Bulb Ellipse Large', 'Hue Lightguide bulb'], ['Iris Table Lamp Reading Corner', 'Hue Iris'],
  ['Centris Ceiling Spot Kitchen 3', 'Hue Centris ceiling light'], ['Gradient Lightstrip Bookshelf', 'Hue gradient lightstrip'],
];
const MANY_AREA: MockArea = {
  id: '6f1b2c3d-0004-4a00-8000-000000000004',
  name: 'Living room, kitchen and dining',
  lights: 10,
  layout: [[0.45, 0.8, -0.4], [0.45, 0.8, 0.4], [-0.45, 0.8, -0.4], [-0.45, 0.8, 0.4], [0, 0.8, 0.45], [-0.85, -0.2, -0.1], [0.85, -0.2, -0.1],
    [-0.6, -0.8, 0.5], [0.6, -0.8, 0.5], [0, -0.9, 0.6], [-0.95, 0.5, 0.1], [0.95, 0.5, 0.1], [0.3, -0.5, -0.3]],
  fixtures: [[0, 0, 1, 1], [2, 2, 3, 3], [2, 4, 4, 0], [5], [10], [9], [6], [11], [7], [12]],
};
const ACCESSORY_NAMES = [
  'Contact sensor hallway', 'Tap dial switch living room', 'Motion sensor staircase upper', 'Motion sensor staircase lower', 'Smart button bedside left',
  'Smart button bedside right', 'Contact sensor kitchen island', 'Outdoor motion sensor driveway', 'Tap dial switch dining room', 'Contact sensor study',
  'Smart button front door', 'Motion sensor bathroom', 'Contact sensor garage', 'Smart button back door', 'Motion sensor walk-in wardrobe',
  'Tap dial switch bedroom', 'Contact sensor utility room', 'Outdoor motion sensor garden path', 'Smart button nursery', 'Contact sensor guest room',
];
const BATTERIES = [100, 84, 9, 62, 45, 100, 5, 71, 93, 38, 27, 100, 56, 14, 88, 67, 100, 79, 31, 90];
const manyAccessories = () => ACCESSORY_NAMES.map((name, i) => ({ name, battery: BATTERIES[i] ?? 100, low: (BATTERIES[i] ?? 100) < 15 }));
const SCENE_NAMES = [
  'Relax', 'Read', 'Concentrate', 'Energize', 'Nightlight', 'Rest', 'Dimmed', 'Bright', 'Sunset glow', 'Arctic aurora',
  'Savanna sunset', 'Tropical twilight', 'Spring blossom', 'Golden pond', 'Honolulu', 'Fairfax', 'Tokyo', 'Galaxy', 'Starlight', 'Moonlight',
  'Film night', 'Game night', 'Dinner party', 'Sunday morning', 'Late breakfast', 'Cooking', 'Cleaning', 'Homework', 'Bedtime story', 'Wake up gently',
  'Autumn gold', 'Winter frost', 'Summer evening', 'Ocean dawn', 'Forest walk', 'Candlelight dinner', 'Cosy corner', 'Neon city', 'Lake reflection', 'Quiet hour',
];
const ROOMS = ['Living room, kitchen and dining', 'Kitchen', 'Dining room', 'Living room'];
const manyScenes = () => SCENE_NAMES.map((name, i) => ({
  id: `7a2b3c4d-1${String(i).padStart(3, '0')}-4b00-8000-000000000001`,
  name,
  room: ROOMS[i % ROOMS.length] ?? '',
}));
const PALETTE = [[255, 150, 60], [255, 70, 150], [60, 200, 255], [150, 100, 255], [80, 230, 170]];

const hex = (v: number) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0');

export class MockTransport implements Transport {
  private readonly areas: MockArea[];
  private readonly bridgeList: { Id: string; Ip: string; Name: string; Model: string }[];
  private readonly params: URLSearchParams;
  private context = uuid();
  private stage = 'ready';
  private busy = false;
  private message = '';
  private lastRequest = '';
  private bridges: { Id: string; Ip: string; Name: string; Model: string }[] = [];
  private setupAreas: MockArea[] = [];
  private enabled = false;
  private state = 'stopped';
  private error = '';
  private areaId = AREAS[0]!.id;
  private colourMode = 'average';
  private responseMode = 'output-clocked';
  private brightness = 'standard';
  private whenTvOff = 'off';
  private tvOffScene = '';
  private whenStill = 'fire';
  private pictureShape = 'full';
  private activeFrom = '17:00';
  private nightFrom = '18:00';
  private darkScenes = 'glow';
  private flashLimit = 'on';
  /** Switches turned on or off against their default (on, except the bedroom's, set up for another room). */
  private dimmerChoices: Record<string, boolean> = {};
  private dimmerLevel = 100;
  private limits: { index: number; max: number; min: number }[] = [];
  private scenesRead = false;
  private identify = 'stop';
  private preview = '';
  private areasLoading = false;
  private first = true;
  private manualIp = '';
  private timer = 0;

  constructor(private readonly scenario: Scenario, search = '') {
    this.params = new URLSearchParams(search);
    this.areas = scenario === 'many' ? [...AREAS, MANY_AREA] : AREAS;
    // ?bridge=pro shows the other bridge model in the setup screens; ?bridge=none finds none.
    this.bridgeList = this.params.get('bridge') === 'none' ? []
      : [{ Id: 'mockbridge000001', Ip: '192.0.2.10', Name: 'Hue Bridge', Model: this.params.get('bridge') === 'pro' ? 'BSB003' : 'BSB002' }];
    if (scenario === 'setup') {
      this.stage = 'welcome';
      this.state = 'setup';
      this.areaId = '';
    } else if (scenario === 'syncing' || scenario === 'no-picture') {
      this.enabled = true;
      this.state = 'streaming';
    } else if (scenario === 'busy-area') {
      this.enabled = true;
      this.state = 'busy';
    } else if (scenario === 'resting') {
      this.enabled = true;
      this.state = 'resting';
      this.whenStill = 'candle';
    } else if (scenario === 'lost-light') {
      this.enabled = true;
      this.state = 'streaming';
    } else if (scenario === 'scheduled') {
      this.enabled = true;
      this.state = 'scheduled';
      this.activeFrom = '19:00';
    } else if (scenario === 'advanced') {
      // Every Advanced setting away from its default, while streaming at night.
      this.enabled = true;
      this.state = 'streaming';
      this.whenTvOff = 'sunset';
      this.whenStill = 'fire';
      this.pictureShape = 'auto';
      this.activeFrom = 'sunset';
      this.nightFrom = '23:00';
      this.darkScenes = 'glow';
      this.flashLimit = 'on';
      this.limits = [{ index: 0, max: 60, min: 10 }, { index: 2, max: 100, min: 5 }];
      this.dimmerChoices = { 'sw-2': true };
      this.dimmerLevel = 60;
    } else if (scenario === 'many') {
      this.enabled = true;
      this.state = 'streaming';
      this.areaId = MANY_AREA.id;
      this.scenesRead = true;
    } else if (scenario === 'error') {
      this.state = 'error';
      this.error = 'The bridge certificate does not match the one saved at pairing.';
    }
  }

  private later(ms: number, run: () => void) {
    window.clearTimeout(this.timer);
    this.timer = window.setTimeout(run, ms);
  }

  private setup(action: string, value: string) {
    this.message = '';
    if (action === 'discover') {
      this.stage = 'bridges';
      this.busy = true;
      this.later(1600, () => {
        this.bridges = this.bridgeList;
        if (!this.bridges.length) this.message = 'No bridges found. Check the network, search again, or enter its IP address.';
        this.busy = false;
      });
    } else if (action === 'choose') {
      this.stage = 'button';
    } else if (action === 'manual') {
      // Only the documentation range answers, so any other address shows the failure.
      this.busy = true;
      this.later(1200, () => {
        this.busy = false;
        if (!value.startsWith('192.0.2.')) {
          this.message = `No Hue Bridge answered at ${value}. Check the address and try again.`;
          return;
        }
        this.bridges = [{ Id: 'mockbridge000002', Ip: value, Name: 'Hue Bridge', Model: 'BSB002' }];
        this.manualIp = value;
        this.stage = 'button';
      });
    } else if (action === 'pair') {
      this.busy = true;
      this.later(4000, () => {
        this.stage = 'areas';
        this.setupAreas = this.areas;
        this.busy = false;
      });
    } else if (action === 'areas') {
      this.busy = true;
      this.later(900, () => {
        this.setupAreas = this.areas;
        this.busy = false;
      });
    } else if (action === 'area') {
      this.areaId = value;
      this.stage = 'ready';
      this.state = 'stopped';
    } else if (action === 'reset') {
      this.stage = 'resetting';
      this.busy = true;
      this.enabled = false;
      this.later(1400, () => {
        this.context = uuid();
        this.stage = 'welcome';
        this.state = 'setup';
        this.bridges = [];
        this.setupAreas = [];
        this.areaId = '';
        this.busy = false;
      });
    }
  }

  private power(on: boolean) {
    this.enabled = on;
    if (on) {
      this.state = 'connecting';
      this.later(900, () => {
        this.state = this.scenario === 'busy-area' ? 'busy' : 'streaming';
      });
    } else {
      this.error = '';
      this.state = 'restoring';
      this.later(700, () => (this.state = 'stopped'));
    }
  }

  /** ?switches=none shows a bridge without a dimmer switch. The many scenario's names are long. */
  private switches(): { id: string; name: string; on: boolean; battery?: number; low?: boolean }[] {
    if (this.params.get('switches') === 'none') return [];
    const list = this.scenario === 'many'
      ? [{ id: 'sw-1', name: 'Living room dimmer by the sofa and the window', battery: 7, low: true, elsewhere: false },
         { id: 'sw-2', name: 'Hallway dimmer switch', battery: 64, low: false, elsewhere: true }]
      : [{ id: 'sw-1', name: 'Living room dimmer', battery: 85, low: false, elsewhere: false },
         { id: 'sw-2', name: 'Bedroom dimmer', battery: 40, low: false, elsewhere: true }];
    return list.map(({ elsewhere, ...s }) => ({ ...s, on: this.dimmerChoices[s.id] ?? !elsewhere }));
  }

  private health(): string {
    const area = this.areas.find((a) => a.id === this.areaId);
    if (!area) return '';
    if (area === MANY_AREA)
      return JSON.stringify({
        lights: MANY_LIGHTS.map(([name, product], i) => ({ index: i, name, product, link: i === 4 ? 'weak' : 'ok', update: i === 7 ? 'installing' : 'none' })),
        accessories: manyAccessories(),
        bridge: { update: 'ready', model: 'BSB002', product: 'Hue Bridge', software: '1.71.2071030000' },
      });
    // In the order of the area's fixtures: the right lamp, the strip, the left lamp. The
    // names are as long as the Hue app's own defaults, so the layout is tried with them.
    const names = ['Signe Gradient Floor Right', 'Play strip light Pro', 'Signe Gradient Floor Left'];
    const products = ['Hue gradient floor lamp', 'Hue gradient lightstrip', 'Hue gradient floor lamp'];
    const lostLight = this.scenario === 'lost-light';
    return JSON.stringify({
      lights: (area.fixtures ?? area.layout.map((_, i) => [i])).map((_, i) => ({
        index: i, name: names[i] ?? `Light ${i + 1}`, product: products[i] ?? 'Hue light',
        link: lostLight && i === 1 ? 'lost' : 'ok', update: i === 2 ? 'ready' : 'none',
      })),
      accessories: [{ name: 'Hallway motion sensor', battery: lostLight ? 12 : 100, low: lostLight }],
      bridge: { update: 'none', model: 'BSB003', product: 'Hue Bridge Pro', software: '1.71.2071030000' },
    });
  }

  private colours(): string {
    const area = this.areas.find((a) => a.id === this.areaId);
    if (!area || this.state !== 'streaming') return '';
    const t = Date.now() / 2600;
    const flash = this.identify.startsWith('light:') ? Number(this.identify.split(':')[2]) : -1;
    const lit = Math.floor(Date.now() / 250) % 2 === 0;
    const lift = { dim: 0.55, standard: 1, bright: 1.12, brighter: 1.25, brightest: 1.4 }[this.preview || this.brightness] || 1;
    return area.layout
      .map((_, i) => {
        const phase = t + i * 0.55;
        const a = PALETTE[Math.floor(phase) % PALETTE.length] ?? [0, 0, 0];
        const b = PALETTE[(Math.floor(phase) + 1) % PALETTE.length] ?? [0, 0, 0];
        const k = phase - Math.floor(phase);
        if (flash >= 0 && area.fixtures?.[flash]?.includes(i)) return lit ? 'b3b3b3' : '000000';
        return [0, 1, 2].map((c) => hex(((a[c] ?? 0) + ((b[c] ?? 0) - (a[c] ?? 0)) * k) * lift * 0.9)).join('');
      })
      .join(',');
  }

  send(request: Pairs): Promise<Pairs> {
    if (this.scenario === 'no-service') return new Promise((_, reject) => window.setTimeout(() => reject(new Error('The sync service did not answer.')), 1200));
    const delay = this.first ? 1200 : 30;
    this.first = false;
    return new Promise((resolve) => window.setTimeout(() => resolve(this.handle(request)), delay));
  }

  private handle(q: Pairs): Pairs {
    if (q.setup_context === this.context) {
      if (q.setup_cancel === 'true' && this.busy) {
        window.clearTimeout(this.timer);
        this.busy = false;
        this.message = "Pairing wasn't completed.";
      }
      if (q.setup_action && q.setup_request && q.setup_request !== this.lastRequest) {
        this.lastRequest = q.setup_request;
        this.setup(q.setup_action, q.setup_value || '');
      }
      if (this.stage === 'ready' && !this.busy) {
        if (q.enabled === 'true' || q.enabled === 'false') this.power(q.enabled === 'true');
        if (q.colour_mode) this.colourMode = q.colour_mode;
        if (q.response_mode) this.responseMode = q.response_mode;
        if (q.brightness) this.brightness = q.brightness;
        if (q.tv_off_scene) this.tvOffScene = q.tv_off_scene;
        if (q.when_tv_off && ['restore', 'off', 'sunset', 'scene'].includes(q.when_tv_off)) this.whenTvOff = q.when_tv_off;
        if (q.when_still) this.whenStill = q.when_still;
        if (q.picture_shape) this.pictureShape = q.picture_shape;
        if (q.active_from) this.activeFrom = q.active_from;
        if (q.night_from) this.nightFrom = q.night_from;
        if (q.dark_scenes) this.darkScenes = q.dark_scenes;
        if (q.flash_limit) this.flashLimit = q.flash_limit;
        for (const change of (q.dimmer_switch ?? '').split(',')) {
          const toggle = /^(.+):(on|off)$/.exec(change);
          if (toggle && this.switches().some((s) => s.id === toggle[1])) this.dimmerChoices = { ...this.dimmerChoices, [toggle[1]!]: toggle[2] === 'on' };
        }
        if (q.dimmer_switch && !this.switches().some((s) => s.on)) this.dimmerLevel = 100;
        if (q.light_limit) {
          const [index = 0, max = 100, min = 0] = q.light_limit.split(':').map(Number);
          this.limits = [...this.limits.filter((l) => l.index !== index), ...(max === 100 && min === 0 ? [] : [{ index, max, min }])].sort((a, b) => a.index - b.index);
        }
        if (q.identify) this.identify = q.identify;
        if (q.scenes_refresh === 'true') window.setTimeout(() => (this.scenesRead = true), 700);
        this.preview = q.brightness_preview || '';
        if (q.area_id) this.areaId = q.area_id;
        if (q.areas_refresh === 'true') {
          this.areasLoading = true;
          window.setTimeout(() => (this.areasLoading = false), 900);
        }
      }
    }
    const area = this.areas.find((a) => a.id === this.areaId);
    const reply: Pairs = {
      version: __APP_VERSION__,
      enabled: String(this.enabled),
      sending: String(this.state === 'streaming'),
      state: this.state,
      setup_context: this.context,
      setup_stage: this.stage,
      setup_busy: String(this.busy),
      setup_bridges: JSON.stringify(this.bridges),
      setup_areas: JSON.stringify(this.setupAreas),
      colour_mode: this.colourMode,
      response_mode: this.responseMode,
      brightness: this.brightness,
      when_tv_off: this.whenTvOff,
      when_still: this.whenStill,
      startup: 'Service load 0.8s; capture 2 slots, 16×16 blocks, settle 35 ms',
    };
    if (this.message) reply.setup_message = this.message;
    if (this.lastRequest) reply.setup_request = this.lastRequest;
    if (this.stage !== 'welcome' && this.stage !== 'bridges') reply.setup_bridge_ip = this.manualIp || '192.0.2.10';
    if (this.error) reply.error = this.error;
    if (area) {
      reply.area = area.name;
      reply.area_id = area.id;
    }
    if (this.stage === 'ready') reply.areas = JSON.stringify(this.areas);
    if (this.areasLoading) reply.areas_loading = 'true';
    const scenes = this.scenario === 'many' ? manyScenes() : SCENES;
    const scene = scenes.find((s) => s.id === this.tvOffScene);
    if (scene) {
      reply.tv_off_scene = scene.id;
      reply.tv_off_scene_name = scene.name;
    }
    if (this.scenesRead) reply.scenes = JSON.stringify(scenes);
    if (this.stage === 'ready') {
      const health = this.health();
      if (health) reply.health = health;
    }
    if (this.state === 'streaming') reply.stats = 'sent=1250 fresh=310 capture=7.4/s';
    reply.picture_shape = this.pictureShape;
    reply.active_from = this.activeFrom;
    reply.night_from = this.nightFrom;
    reply.dark_scenes = this.darkScenes;
    reply.flash_limit = this.flashLimit;
    reply.light_limits = JSON.stringify(this.limits);
    if (this.stage === 'ready') reply.switches = JSON.stringify(this.switches());
    if (this.dimmerLevel !== 100) reply.dimmer_level = String(this.dimmerLevel);
    // ?sunset=none shows a bridge without a location.
    reply.sunset_known = this.params.get('sunset') === 'none' ? 'false' : 'true';
    if (this.pictureShape === 'auto') reply.shape_detected = 'four_three';
    if (this.activeFrom !== 'always') reply.sync_starts = this.activeFrom === 'sunset' ? '16:42' : this.activeFrom;
    if (this.scenario === 'advanced') reply.night_active = 'true';
    if (this.state === 'streaming')
      reply.latency = JSON.stringify({ total_ms: 142, total_p95_ms: 188, total_max_ms: 231, capture_ms: 96, wait_ms: 46, frames_hz: 7.4, sent_hz: 25, skipped: 3, skipped_pct: 4, skipped_total: 41 });
    const colours = this.colours();
    if (colours) reply.light_colours = colours;
    if (this.scenario === 'no-picture' && this.state === 'streaming') reply.capture_problem = 'no-picture';
    // ?tv=none: a TV whose device interface has not answered yet.
    if (this.params.get('tv') !== 'none')
      reply.tv = JSON.stringify({ model: 'QE55Q60DAUXXU', year: 2024, resolution: '3840x2160', network: 'wireless', tizen: '8.0' });
    return reply;
  }
}
