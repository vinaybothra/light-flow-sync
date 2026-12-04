import { useSyncExternalStore } from 'react';
import { uuid } from '../platform';
import { parseStatus, type Pairs, type Status } from './protocol';
import type { Transport } from './transport';

// Polls the service and carries commands to it. The launcher holds no bridge state of
// its own: everything it shows comes from the last reply.

export type Connection = 'starting' | 'ok' | 'lost';

export interface Snapshot {
  status: Status | null;
  connection: Connection;
  connectionError: string;
  /** A setup action has been sent and the service has not acknowledged it yet. */
  setupPending: boolean;
}

const POLL_MS = 250;
// While the launcher is on screen the service holds the lights' colours, so the menu
// itself does not drive them. The lease is renewed by every request.
const HOLD_SECONDS = '8';

export class ServiceClient {
  private snapshot: Snapshot = { status: null, connection: 'starting', connectionError: '', setupPending: false };
  private listeners = new Set<() => void>();
  private context = '';
  private oneShot: Pairs = {};
  private previewLevel = '';
  private previewLimit = '';
  private holding = true;
  private findTimer = 0;
  private finding = 'stop';
  private setupRequest: { id: string; action: string; value: string } | null = null;
  private cancelling = false;
  private failures = 0;
  private timer = 0;
  private stopped = true;
  private busy = false;
  private rerun = false;
  private watching = false;

  constructor(private readonly transport: Transport) {}

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };
  getSnapshot = () => this.snapshot;

  start() {
    if (!this.watching) {
      // Hidden: give the lights back at once. Shown again: hold them and catch up.
      this.watching = true;
      document.addEventListener('visibilitychange', () => {
        if (this.stopped) return;
        window.clearTimeout(this.timer);
        void this.tick();
      });
    }
    if (!this.stopped) return;
    this.stopped = false;
    void this.tick();
  }

  stop() {
    this.stopped = true;
    window.clearTimeout(this.timer);
  }

  /** Settings and power. Sent once with the next request. */
  command(pairs: Pairs) {
    this.oneShot = { ...this.oneShot, ...pairs };
  }

  /**
   * Find lights: "area:<id>" flashes an area, "light:<id>:<n>" blinks one of its lights,
   * "stop" ends it. Focus moves quickly, so a request waits 400 ms for the focus to settle.
   */
  find(request: string) {
    window.clearTimeout(this.findTimer);
    if (request === 'stop') {
      if (this.finding !== 'stop') this.command({ identify: 'stop' });
      this.finding = 'stop';
      return;
    }
    this.findTimer = window.setTimeout(() => {
      this.finding = request;
      this.command({ identify: request });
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
    const request: Pairs = { ...this.oneShot, setup_context: this.context, enabled: 'true', hold_seconds: '0' };
    this.oneShot = {};
    try {
      const reply = await Promise.race([
        this.transport.send(request),
        new Promise<never>((_, reject) => window.setTimeout(() => reject(new Error('no reply')), 4000)),
      ]);
      const status = parseStatus(reply);
      this.set({ ...this.snapshot, status, connection: 'ok', connectionError: '' });
      if (status.enabled && status.state !== 'error' && !status.warning) return '';
      this.start();
      return status.warning || status.error || 'The TV service did not accept the start. Open Help for the details.';
    } catch {
      this.start();
      return 'The TV service did not confirm sync. Try again, or press Back to watch TV.';
    }
  }

  /** Give the lights back to the picture at once, before the launcher closes. An
   *  unfinished setup is cancelled so a pairing wait does not keep running. */
  async release(): Promise<void> {
    this.stop();
    if (!this.context) return;
    const request: Pairs = { setup_context: this.context, hold_seconds: '0' };
    window.clearTimeout(this.findTimer);
    if (this.finding !== 'stop') request.identify = 'stop';
    this.finding = 'stop';
    if (this.snapshot.status && this.snapshot.status.setup.stage !== 'ready') request.setup_cancel = 'true';
    await Promise.race([this.transport.send(request).catch(() => undefined), new Promise((r) => window.setTimeout(r, 1500))]);
  }

  private set(next: Snapshot) {
    this.snapshot = next;
    this.listeners.forEach((listener) => listener());
  }

  private build(): Pairs {
    const request: Pairs = { hold_seconds: document.hidden || !this.holding ? '0' : HOLD_SECONDS };
    if (!this.context) return request;
    request.setup_context = this.context;
    if (this.cancelling) request.setup_cancel = 'true';
    else if (this.setupRequest) {
      request.setup_request = this.setupRequest.id;
      request.setup_action = this.setupRequest.action;
      if (this.setupRequest.value) request.setup_value = this.setupRequest.value;
    }
    Object.assign(request, this.oneShot);
    if (this.previewLevel) request.brightness_preview = this.previewLevel;
    if (this.previewLimit) request.light_limit_preview = this.previewLimit;
    return request;
  }

  private async tick() {
    if (this.stopped) return;
    if (this.busy) {
      this.rerun = true;
      return;
    }
    this.busy = true;
    const sent = this.context ? this.oneShot : {};
    const request = this.build();
    if (this.context) this.oneShot = {};
    try {
      const status = parseStatus(await this.transport.send(request));
      if (status.setup.context !== this.context) {
        // A reset gives the service a new context. Anything queued belonged to the old one.
        this.context = status.setup.context;
        this.setupRequest = null;
        this.cancelling = false;
      }
      if (this.setupRequest && status.setup.request === this.setupRequest.id) this.setupRequest = null;
      if (this.cancelling && !status.setup.busy) this.cancelling = false;
      this.failures = 0;
      this.set({ status, connection: 'ok', connectionError: '', setupPending: this.setupRequest !== null });
    } catch (err) {
      this.oneShot = { ...sent, ...this.oneShot };
      this.failures += 1;
      const lost = this.failures >= (this.snapshot.status ? 3 : 2);
      this.set({
        ...this.snapshot,
        connection: lost ? 'lost' : this.snapshot.connection,
        connectionError: err instanceof Error ? err.message : String(err),
      });
    }
    this.busy = false;
    if (!this.stopped) this.timer = window.setTimeout(() => void this.tick(), this.rerun ? 0 : document.hidden ? 1000 : POLL_MS);
    this.rerun = false;
  }
}

export function useService(client: ServiceClient): Snapshot {
  return useSyncExternalStore(client.subscribe, client.getSnapshot);
}
