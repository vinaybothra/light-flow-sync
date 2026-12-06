import { useSyncExternalStore } from 'react';
import { uuid } from '../platform';
import { parseStatus, type Pairs, type Status } from './protocol';
import type { Transport } from './transport';

// Polls the service and carries commands to it. Everything the launcher shows comes from
// the last reply. What this keeps is only what is still on its way: queued commands, a
// setup step the service has not acknowledged, and settings it has not confirmed yet.

export type Connection = 'starting' | 'ok' | 'lost';

export interface Snapshot {
  status: Status | null;
  connection: Connection;
  connectionError: string;
  /** A setup action has been sent and the service has not acknowledged it yet. */
  setupPending: boolean;
}

export const POLL_MS = 250;
const HIDDEN_POLL_MS = 1000;
/** Waits between attempts while the service does not answer. A key press starts again from the top. */
export const BACKOFF_MS = [250, 1000, 2000, 5000] as const;
// While the launcher is on screen the service holds the lights' colours, so the menu
// itself does not drive them. The lease is renewed by every request.
const HOLD_SECONDS = '8';
/** How long Start waits for the service to confirm. Its first answer can take about 2.5 s. */
export const START_TIMEOUT_MS = 8000;
/** A find request lasts 30 s on the service; renew it well before that while it is wanted. */
export const FIND_RENEW_MS = 20000;
const RELEASE_TIMEOUT_MS = 1500;
/** After asking the TV to close the launcher, how long before deciding it is still open. */
const STILL_OPEN_MS = 600;
// Settings the screens show as chosen at once, before the service confirms them.
const SETTINGS = ['colour_mode', 'response_mode', 'brightness', 'when_tv_off', 'when_still', 'picture_shape', 'active_from', 'night_from', 'dark_scenes', 'flash_limit', 'tv_off_scene', 'dimmer_switch'];

function samePairs(a: Pairs, b: Pairs): boolean {
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every((key) => a[key] === b[key]);
}

export class ServiceClient {
  private snapshot: Snapshot = { status: null, connection: 'starting', connectionError: '', setupPending: false };
  private listeners = new Set<() => void>();
  private context = '';
  private oneShot: Pairs = {};
  /** Settings sent and not yet answered, drawn over the last reply. */
  private expected: Pairs = {};
  private lastReply: Pairs | null = null;
  private previewLevel = '';
  private previewLimit = '';
  private holding = true;
  private findTimer = 0;
  private findRenew = 0;
  private finding = 'stop';
  private setupRequest: { id: string; action: string; value: string } | null = null;
  private cancelling = false;
  private failures = 0;
  private backoff = 0;
  private timer = 0;
  private stopped = true;
  private busy = false;
  private rerun = false;
  private watching = false;
  private resumeOnShow = false;

  constructor(private readonly transport: Transport) {}

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };
  getSnapshot = () => this.snapshot;

  start() {
    this.watch();
    this.resumeOnShow = false;
    if (!this.stopped) return;
    this.stopped = false;
    window.clearTimeout(this.timer);
    void this.tick();
  }

  /** Hidden: give the lights back at once. Shown again: hold them and catch up. */
  private watch() {
    if (this.watching) return;
    this.watching = true;
    document.addEventListener('visibilitychange', () => {
      if (this.stopped) {
        if (this.resumeOnShow && !document.hidden) this.start();
        return;
      }
      window.clearTimeout(this.timer);
      void this.tick();
    });
  }

  stop() {
    this.stopped = true;
    this.resumeOnShow = false;
    window.clearTimeout(this.timer);
  }

  /**
   * After the launcher has asked the TV to close it. A TV that closes it never gets here.
   * A desktop browser, or a TV that refused, polls again, but only while the launcher is
   * on screen, so a hold never follows the release.
   */
  resumeIfShown() {
    this.watch();
    window.clearTimeout(this.timer);
    this.timer = window.setTimeout(() => {
      if (document.hidden) this.resumeOnShow = true;
      else this.start();
    }, STILL_OPEN_MS);
  }

  /** A key was pressed: someone is waiting, so the next attempt comes soon. */
  poke() {
    if (this.stopped || this.busy || this.failures === 0 || this.backoff <= 1) return;
    this.backoff = 1;
    window.clearTimeout(this.timer);
    this.timer = window.setTimeout(() => void this.tick(), BACKOFF_MS[0]);
  }

  /** Settings and power. Sent once with the next request. */
  command(pairs: Pairs) {
    // Dimmer switch changes add up: "<id>:on,<id>:off", the latest for each switch.
    if (pairs.dimmer_switch && this.oneShot.dimmer_switch) {
      const byId = new Map<string, string>();
      for (const change of `${this.oneShot.dimmer_switch},${pairs.dimmer_switch}`.split(',')) byId.set(change.replace(/:(on|off)$/, ''), change);
      pairs = { ...pairs, dimmer_switch: [...byId.values()].join(',') };
    }
    this.oneShot = { ...this.oneShot, ...pairs };
    const shown = SETTINGS.filter((key) => pairs[key] !== undefined);
    if (!shown.length) return;
    for (const key of shown) this.expected[key] = pairs[key]!;
    if (pairs.tv_off_scene !== undefined) {
      const name = this.snapshot.status?.scenes?.find((s) => s.id === pairs.tv_off_scene)?.name;
      if (name) this.expected.tv_off_scene_name = name;
    }
    // The switch list shows each change before the service confirms it.
    const switches = this.expected.switches ?? this.lastReply?.switches;
    if (pairs.dimmer_switch && switches) {
      const wanted = new Map(pairs.dimmer_switch.split(',').map((c) => [c.replace(/:(on|off)$/, ''), c.endsWith(':on')] as const));
      try {
        const list: unknown = JSON.parse(switches);
        if (Array.isArray(list))
          this.expected.switches = JSON.stringify(list.map((s: unknown) => {
            const id = typeof s === 'object' && s !== null ? (s as { id?: unknown }).id : undefined;
            return typeof id === 'string' && wanted.has(id) ? { ...(s as object), on: wanted.get(id) } : s;
          }));
      } catch { /* the reply will show it */ }
    }
    if (this.lastReply) this.set({ ...this.snapshot, status: parseStatus({ ...this.lastReply, ...this.expected }) });
  }

  /**
   * Find lights: "area:<id>" flashes an area, "light:<id>:<n>" blinks one of its lights,
   * "stop" ends it. Focus moves quickly, so a request waits 400 ms for the focus to settle.
   */
  find(request: string) {
    window.clearTimeout(this.findTimer);
    window.clearInterval(this.findRenew);
    if (request === 'stop') {
      if (this.finding !== 'stop') this.command({ identify: 'stop' });
      this.finding = 'stop';
      return;
    }
    this.findTimer = window.setTimeout(() => {
      this.finding = request;
      this.command({ identify: request });
      // The service ends a find after 30 s unless it is asked again; the same request only renews it.
      this.findRenew = window.setInterval(() => this.command({ identify: request }), FIND_RENEW_MS);
    }, 400);
  }

  /** Show a brightness level on the lights without saving it. Empty ends the preview. */
  preview(level: string) {
    this.previewLevel = level;
  }

  /** Development test patterns: let the engine read the screen while the launcher is open. */
  setHolding(holding: boolean) {
    this.holding = holding;
  }

  /** Show a light at a limit, "index:max:min", without saving it. Empty ends the preview. */
  previewLight(request: string) {
    this.previewLimit = request;
  }

  setupAction(action: string, value = '') {
    if (!this.context || this.setupRequest) return;
    this.cancelling = false;
    this.setupRequest = { id: uuid(), action, value };
    this.set({ ...this.snapshot, setupPending: true });
  }

  cancelSetup() {
    this.setupRequest = null;
    this.cancelling = true;
    this.set({ ...this.snapshot, setupPending: false });
  }

  /**
   * Start sync the way the service expects it. While the launcher is open the service
   * holds the lights and does not begin a session, because the picture it would read is
   * this menu. So power and the end of the hold travel in one request, the reply says
   * whether the start was accepted, and the launcher then closes. Resolves to '' when
   * accepted, otherwise to the reason; polling, and with it the hold, resumes.
   */
  async startAndRelease(): Promise<string> {
    this.stop();
    const sent = this.oneShot;
    this.oneShot = {};
    const request: Pairs = { ...this.build(sent, '0'), enabled: 'true' };
    let timer = 0;
    try {
      const reply = await Promise.race([
        this.transport.send(request),
        new Promise<never>((_, reject) => {
          timer = window.setTimeout(() => reject(new Error('The sync service did not answer.')), START_TIMEOUT_MS);
        }),
      ]);
      this.accept(reply, sent);
      const status = this.snapshot.status;
      if (status && status.enabled && status.state !== 'error' && !status.warning) return '';
      this.start();
      return status?.warning || status?.error || 'The TV service did not accept the start. Open Help for the details.';
    } catch {
      // The power request is not repeated: sync would start with this menu as its picture.
      this.oneShot = { ...sent, ...this.oneShot };
      this.start();
      return 'The TV service did not confirm sync. Try again, or press Back to watch TV.';
    } finally {
      window.clearTimeout(timer);
    }
  }

  /** Give the lights back to the picture at once, before the launcher closes. Anything
   *  still queued, a reset included, goes with it. An unfinished setup is cancelled so a
   *  pairing wait does not keep running. */
  async release(): Promise<void> {
    this.stop();
    if (!this.context) return;
    const sent = this.oneShot;
    this.oneShot = {};
    const request = this.build(sent, '0', true);
    window.clearTimeout(this.findTimer);
    window.clearInterval(this.findRenew);
    if (this.finding !== 'stop') request.identify = 'stop';
    this.finding = 'stop';
    if (this.snapshot.status && this.snapshot.status.setup.stage !== 'ready') {
      request.setup_cancel = 'true';
      delete request.setup_request;
      delete request.setup_action;
      delete request.setup_value;
    }
    let timer = 0;
    await Promise.race([
      this.transport.send(request).catch(() => undefined),
      new Promise((resolve) => (timer = window.setTimeout(resolve, RELEASE_TIMEOUT_MS))),
    ]);
    window.clearTimeout(timer);
  }

  private set(next: Snapshot) {
    this.snapshot = next;
    this.listeners.forEach((listener) => listener());
  }

  /** Hidden, borrowed by the test patterns, or cut off: the lights go back to the picture. */
  private hold(): string {
    return document.hidden || !this.holding || this.snapshot.connection === 'lost' ? '0' : HOLD_SECONDS;
  }

  private build(oneShot: Pairs, hold: string, leaving = false): Pairs {
    const request: Pairs = { hold_seconds: hold };
    if (!this.context) return request;
    request.setup_context = this.context;
    if (this.cancelling) request.setup_cancel = 'true';
    else if (this.setupRequest) {
      request.setup_request = this.setupRequest.id;
      request.setup_action = this.setupRequest.action;
      if (this.setupRequest.value) request.setup_value = this.setupRequest.value;
    }
    Object.assign(request, oneShot);
    if (!leaving && this.previewLevel) request.brightness_preview = this.previewLevel;
    if (!leaving && this.previewLimit) request.light_limit_preview = this.previewLimit;
    return request;
  }

  /** Takes in a reply to a request that carried `sent`. */
  private accept(reply: Pairs, sent: Pairs) {
    const context = reply.setup_context || '';
    if (context !== this.context) {
      // A reset gives the service a new context. Anything queued belonged to the old one.
      this.context = context;
      this.setupRequest = null;
      this.cancelling = false;
      this.expected = {};
    }
    if (this.setupRequest && (reply.setup_request || '') === this.setupRequest.id) this.setupRequest = null;
    if (this.cancelling && reply.setup_busy !== 'true') this.cancelling = false;
    // The reply to a request is the truth about what it carried.
    let settled = false;
    for (const key of Object.keys(sent)) {
      if (key in this.expected && this.expected[key] === sent[key]) {
        delete this.expected[key];
        if (key === 'tv_off_scene') delete this.expected.tv_off_scene_name;
        if (key === 'dimmer_switch') delete this.expected.switches;
        settled = true;
      }
    }
    const same = this.lastReply !== null && samePairs(reply, this.lastReply);
    this.lastReply = reply;
    const setupPending = this.setupRequest !== null;
    const s = this.snapshot;
    if (same && !settled && s.status && s.connection === 'ok' && !s.connectionError && s.setupPending === setupPending) return;
    this.set({ status: parseStatus({ ...reply, ...this.expected }), connection: 'ok', connectionError: '', setupPending });
  }

  private async tick() {
    if (this.stopped) return;
    if (this.busy) {
      this.rerun = true;
      return;
    }
    this.busy = true;
    const sent = this.context ? this.oneShot : {};
    const request = this.build(sent, this.hold());
    if (this.context) this.oneShot = {};
    let wait = document.hidden ? HIDDEN_POLL_MS : POLL_MS;
    try {
      this.accept(await this.transport.send(request), sent);
      this.failures = 0;
      this.backoff = 0;
    } catch (err) {
      this.oneShot = { ...sent, ...this.oneShot };
      this.failures += 1;
      wait = BACKOFF_MS[Math.min(this.backoff, BACKOFF_MS.length - 1)]!;
      this.backoff += 1;
      const lost = this.failures >= (this.snapshot.status ? 3 : 2);
      this.set({
        ...this.snapshot,
        connection: lost ? 'lost' : this.snapshot.connection,
        connectionError: err instanceof Error ? err.message : String(err),
      });
    }
    this.busy = false;
    if (!this.stopped) this.timer = window.setTimeout(() => void this.tick(), this.rerun ? 0 : wait);
    this.rerun = false;
  }
}

export function useService(client: ServiceClient): Snapshot {
  return useSyncExternalStore(client.subscribe, client.getSnapshot);
}
