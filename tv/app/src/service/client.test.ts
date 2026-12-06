import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { BACKOFF_MS, POLL_MS, START_TIMEOUT_MS, ServiceClient } from './client';
import type { Pairs } from './protocol';
import type { Transport } from './transport';

/** A service that answers only when the test says so. */
class FakeService implements Transport {
  requests: Pairs[] = [];
  private waiting: { resolve: (reply: Pairs) => void; reject: (err: Error) => void }[] = [];

  send(request: Pairs): Promise<Pairs> {
    this.requests.push(request);
    return new Promise((resolve, reject) => this.waiting.push({ resolve, reject }));
  }

  get last(): Pairs {
    return this.requests[this.requests.length - 1] ?? {};
  }

  answer(reply: Pairs = READY) {
    this.waiting.shift()?.resolve(reply);
  }

  fail() {
    this.waiting.shift()?.reject(new Error('The sync service did not answer.'));
  }
}

const READY: Pairs = { setup_context: 'ctx-1', setup_stage: 'ready', state: 'stopped', version: '0.1.0', colour_mode: 'average' };

const flush = () => vi.advanceTimersByTimeAsync(0);
let hidden = false;

beforeEach(() => {
  vi.useFakeTimers();
  hidden = false;
  vi.spyOn(document, 'hidden', 'get').mockImplementation(() => hidden);
});
afterEach(() => {
  vi.useRealTimers();
});

/** A client that has had its first answer, so it knows the context. */
async function connected() {
  const service = new FakeService();
  const client = new ServiceClient(service);
  client.start();
  service.answer();
  await flush();
  return { service, client };
}

describe('ServiceClient', () => {
  it('sends a command once, with the context, and holds the lights', async () => {
    const { service, client } = await connected();
    client.command({ colour_mode: 'dominant' });
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last).toMatchObject({ setup_context: 'ctx-1', colour_mode: 'dominant', hold_seconds: '8' });
    service.answer({ ...READY, colour_mode: 'dominant' });
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last.colour_mode).toBeUndefined();
  });

  it('sends a failed command again with the next request', async () => {
    const { service, client } = await connected();
    client.command({ colour_mode: 'dominant' });
    await vi.advanceTimersByTimeAsync(POLL_MS);
    service.fail();
    await vi.advanceTimersByTimeAsync(BACKOFF_MS[0]);
    expect(service.requests).toHaveLength(3);
    expect(service.last.colour_mode).toBe('dominant');
  });

  it('shows a chosen setting at once, and the reply has the last word', async () => {
    const { service, client } = await connected();
    client.command({ colour_mode: 'dominant' });
    expect(client.getSnapshot().status?.colourMode).toBe('dominant');
    await vi.advanceTimersByTimeAsync(POLL_MS);
    // The service did not take it: the screen shows what the service has.
    service.answer(READY);
    await flush();
    expect(client.getSnapshot().status?.colourMode).toBe('average');
  });

  it('shows a dimmer switch turned on or off at once, and the reply has the last word', async () => {
    const service = new FakeService();
    const client = new ServiceClient(service);
    client.start();
    const both = '[{"id":"sw","name":"Hall","on":true},{"id":"bed","name":"Bed","on":false}]';
    service.answer({ ...READY, switches: both });
    await flush();
    client.command({ dimmer_switch: 'sw:off' });
    expect(client.getSnapshot().status?.switches?.map((d) => d.on)).toEqual([false, false]);
    client.command({ dimmer_switch: 'bed:on' });
    expect(client.getSnapshot().status?.switches?.map((d) => d.on)).toEqual([false, true]);
    client.command({ dimmer_switch: 'sw:on' });
    await vi.advanceTimersByTimeAsync(POLL_MS);
    // Both changes go together, the latest for each switch.
    expect(service.last.dimmer_switch).toBe('sw:on,bed:on');
    // The reply has the last word.
    service.answer({ ...READY, switches: '[{"id":"sw","name":"Hall","on":false},{"id":"bed","name":"Bed","on":true}]' });
    await flush();
    expect(client.getSnapshot().status?.switches?.map((d) => d.on)).toEqual([false, true]);
  });

  it('forgets a setup step when a reset gives the service a new context', async () => {
    const { service, client } = await connected();
    client.setupAction('discover');
    expect(client.getSnapshot().setupPending).toBe(true);
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last).toMatchObject({ setup_action: 'discover' });
    service.answer({ ...READY, setup_context: 'ctx-2', setup_stage: 'welcome' });
    await flush();
    expect(client.getSnapshot().setupPending).toBe(false);
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last.setup_action).toBeUndefined();
    expect(service.last.setup_context).toBe('ctx-2');
  });

  it('stops sending a setup step once the service acknowledges it', async () => {
    const { service, client } = await connected();
    client.setupAction('choose', 'bridge-1');
    await vi.advanceTimersByTimeAsync(POLL_MS);
    const id = service.last.setup_request;
    expect(service.last).toMatchObject({ setup_action: 'choose', setup_value: 'bridge-1' });
    service.answer({ ...READY, setup_stage: 'bridges', setup_busy: 'true' });
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last.setup_request).toBe(id);
    service.answer({ ...READY, setup_stage: 'button', setup_request: id! });
    await flush();
    expect(client.getSnapshot().setupPending).toBe(false);
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last.setup_request).toBeUndefined();
  });

  it('gives the lights back while the launcher is hidden', async () => {
    const { service } = await connected();
    hidden = true;
    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(service.last.hold_seconds).toBe('0');
    service.answer();
    hidden = false;
    await vi.advanceTimersByTimeAsync(1000);
    expect(service.last.hold_seconds).toBe('8');
  });

  it('backs off while the service does not answer, and starts over after an answer', async () => {
    const { service } = await connected();
    await vi.advanceTimersByTimeAsync(POLL_MS);
    const times: number[] = [];
    for (const wait of [...BACKOFF_MS, BACKOFF_MS[3]]) {
      const before = service.requests.length;
      service.fail();
      await vi.advanceTimersByTimeAsync(wait - 1);
      expect(service.requests).toHaveLength(before);
      await vi.advanceTimersByTimeAsync(1);
      expect(service.requests).toHaveLength(before + 1);
      times.push(wait);
    }
    expect(times).toEqual([250, 1000, 2000, 5000, 5000]);
    service.answer();
    await vi.advanceTimersByTimeAsync(POLL_MS);
    const before = service.requests.length;
    service.fail();
    await vi.advanceTimersByTimeAsync(BACKOFF_MS[0]);
    expect(service.requests).toHaveLength(before + 1);
  });

  it('tries again soon after a key press', async () => {
    const { service, client } = await connected();
    await vi.advanceTimersByTimeAsync(POLL_MS);
    service.fail();
    await vi.advanceTimersByTimeAsync(BACKOFF_MS[0]);
    service.fail();
    await vi.advanceTimersByTimeAsync(BACKOFF_MS[1]);
    service.fail();
    await flush();
    // Now waiting 2 s; a key press brings the next attempt forward.
    const before = service.requests.length;
    client.poke();
    await vi.advanceTimersByTimeAsync(BACKOFF_MS[0]);
    expect(service.requests).toHaveLength(before + 1);
  });

  it('reports the service lost after three failures, holds nothing meanwhile, and recovers', async () => {
    const { service, client } = await connected();
    for (let i = 0; i < 3; i++) {
      await vi.advanceTimersByTimeAsync(5000);
      service.fail();
    }
    await flush();
    expect(client.getSnapshot().connection).toBe('lost');
    expect(client.getSnapshot().connectionError).toMatch(/did not answer/);
    await vi.advanceTimersByTimeAsync(5000);
    expect(service.last.hold_seconds).toBe('0');
    service.answer();
    await flush();
    expect(client.getSnapshot().connection).toBe('ok');
  });

  it('does not redraw for a reply that changed nothing', async () => {
    const { service, client } = await connected();
    const listener = vi.fn();
    client.subscribe(listener);
    await vi.advanceTimersByTimeAsync(POLL_MS);
    service.answer({ ...READY });
    await flush();
    expect(listener).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(POLL_MS);
    service.answer({ ...READY, state: 'streaming' });
    await flush();
    expect(listener).toHaveBeenCalledTimes(1);
  });

  describe('startAndRelease', () => {
    it('sends power and the end of the hold together, and stays closed when accepted', async () => {
      const { service, client } = await connected();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer();
      await flush();
      const result = client.startAndRelease();
      expect(service.last).toMatchObject({ enabled: 'true', hold_seconds: '0' });
      service.answer({ ...READY, enabled: 'true', state: 'connecting' });
      await expect(result).resolves.toBe('');
      const count = service.requests.length;
      await vi.advanceTimersByTimeAsync(5000);
      expect(service.requests).toHaveLength(count);
    });

    it('gives up after one timeout, keeps queued commands, and polls again', async () => {
      const { service, client } = await connected();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer();
      await flush();
      client.command({ brightness: 'dim' });
      let reason: string | undefined;
      void client.startAndRelease().then((r) => (reason = r));
      expect(service.last.brightness).toBe('dim');
      await vi.advanceTimersByTimeAsync(START_TIMEOUT_MS - 1);
      expect(reason).toBeUndefined();
      await vi.advanceTimersByTimeAsync(1);
      expect(reason).toMatch(/did not confirm/);
      // Polling is back, the command goes again, and the start is not repeated.
      expect(service.last.brightness).toBe('dim');
      expect(service.last.enabled).toBeUndefined();
      expect(service.last.hold_seconds).toBe('8');
    });

    it('says why the service refused', async () => {
      const { service, client } = await connected();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer();
      await flush();
      const result = client.startAndRelease();
      service.answer({ ...READY, enabled: 'false', warning: 'Choose an area first.' });
      await expect(result).resolves.toBe('Choose an area first.');
    });
  });

  describe('release', () => {
    it('carries a pending reset and gives the lights back', async () => {
      const { service, client } = await connected();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer();
      await flush();
      client.setupAction('reset');
      const done = client.release();
      expect(service.last).toMatchObject({ setup_action: 'reset', hold_seconds: '0' });
      expect(service.last.setup_cancel).toBeUndefined();
      service.answer();
      await done;
    });

    it('cancels an unfinished setup instead', async () => {
      const service = new FakeService();
      const client = new ServiceClient(service);
      client.start();
      service.answer({ ...READY, setup_stage: 'button' });
      await flush();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer({ ...READY, setup_stage: 'button' });
      await flush();
      client.setupAction('pair');
      const done = client.release();
      expect(service.last).toMatchObject({ setup_cancel: 'true', hold_seconds: '0' });
      expect(service.last.setup_action).toBeUndefined();
      await vi.advanceTimersByTimeAsync(1500);
      await done;
    });

    it('does not take the lights again unless the launcher is still on screen', async () => {
      const { service, client } = await connected();
      await vi.advanceTimersByTimeAsync(POLL_MS);
      service.answer();
      await flush();
      const done = client.release();
      service.answer();
      await done;
      hidden = true;
      client.resumeIfShown();
      const count = service.requests.length;
      await vi.advanceTimersByTimeAsync(5000);
      expect(service.requests).toHaveLength(count);
      hidden = false;
      document.dispatchEvent(new Event('visibilitychange'));
      await flush();
      expect(service.requests).toHaveLength(count + 1);
      expect(service.last.hold_seconds).toBe('8');
    });
  });
});
