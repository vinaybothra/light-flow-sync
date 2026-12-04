import { act } from 'react';
import { createRoot, type Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { focusDefault, focused } from './focus/spatial';
import { KEY } from './platform';
import { POLL_MS, ServiceClient } from './service/client';
import type { Pairs } from './service/protocol';
import type { Transport } from './service/transport';

declare global {
  var IS_REACT_ACT_ENVIRONMENT: boolean;
}

const AREAS = JSON.stringify([{ id: 'area-1', name: 'Living room' }]);
const STOPPED: Pairs = {
  setup_context: 'ctx-1', setup_stage: 'ready', version: __APP_VERSION__, state: 'stopped', enabled: 'false',
  area_id: 'area-1', area: 'Living room', areas: AREAS,
};
const ON: Pairs = { ...STOPPED, state: 'streaming', enabled: 'true' };

/** A service that always answers at once with whatever the test has set. */
class Service implements Transport {
  reply: Pairs = STOPPED;
  sent: Pairs[] = [];
  send(request: Pairs) {
    this.sent.push(request);
    return Promise.resolve(this.reply);
  }
}

let root: Root;
let host: HTMLDivElement;
let service: Service;
let client: ServiceClient;

const at = () => focused(document)?.dataset.focusId;
const step = () => act(() => vi.advanceTimersByTimeAsync(POLL_MS));
const press = (keyCode: number, repeat = false) =>
  act(() => {
    window.dispatchEvent(new KeyboardEvent('keydown', { keyCode, repeat, bubbles: true }));
  });

beforeEach(async () => {
  globalThis.IS_REACT_ACT_ENVIRONMENT = true;
  vi.useFakeTimers();
  service = new Service();
  client = new ServiceClient(service);
  host = document.createElement('div');
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    client.start();
    root.render(<App client={client} />);
  });
  await step();
});

afterEach(() => {
  act(() => root.unmount());
  client.stop();
  host.remove();
  vi.useRealTimers();
});

describe('Home', () => {
  it('starts on Start sync', () => {
    expect(at()).toBe('power');
  });

  it('keeps the focus on Stop sync while sync stops and the words change', async () => {
    service.reply = ON;
    await step();
    // Sync came on from elsewhere: the focus stays put, and Back to the picture appears.
    expect(at()).toBe('power');
    expect(document.querySelector('[data-focus-id="watch"]')).not.toBeNull();
    expect(document.querySelector('[data-focus]')?.textContent).toContain('Stop sync');
    // The same button, not a new one put in its place.
    const button = focused(document);
    await press(KEY.ok);
    await step();
    expect(service.sent.some((r) => r.enabled === 'false')).toBe(true);
    service.reply = STOPPED;
    await step();
    await step();
    expect(document.querySelector('.eyebrow')?.textContent).toBe('Ready');
    expect(focused(document)).toBe(button);
    expect(button?.textContent).toContain('Start sync');
  });

  it('keeps the focus on a tile when the status changes', async () => {
    act(() => focusDefault(document, 'colour'));
    service.reply = { ...ON, colour_mode: 'dominant' };
    await step();
    await step();
    expect(at()).toBe('colour');
  });

  it('acts once on a held OK', async () => {
    service.reply = ON;
    await step();
    act(() => focusDefault(document, 'power'));
    await press(KEY.ok, true);
    await step();
    expect(service.sent.some((r) => r.enabled === 'false')).toBe(false);
    await press(KEY.ok);
    await step();
    expect(service.sent.some((r) => r.enabled === 'false')).toBe(true);
  });

  it('comes back to the tile it left from', async () => {
    act(() => focusDefault(document, 'brightness'));
    await press(KEY.ok);
    expect(document.querySelector('h2')?.textContent).toMatch(/bright/i);
    await press(KEY.back);
    expect(at()).toBe('brightness');
  });
});

describe('Lost service', () => {
  it('shows the lost screen once the service stops answering, and returns when it is back', async () => {
    const send = vi.spyOn(service, 'send').mockRejectedValue(new Error('The sync service did not answer.'));
    for (let i = 0; i < 4; i++) await act(() => vi.advanceTimersByTimeAsync(5000));
    expect(document.body.textContent).toMatch(/did not answer/);
    expect(document.querySelector('[data-focus-id="power"]')).toBeNull();
    send.mockRestore();
    await act(() => vi.advanceTimersByTimeAsync(5000));
    expect(at()).toBe('power');
  });
});
