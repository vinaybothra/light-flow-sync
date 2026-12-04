import { describe, expect, it } from 'vitest';
import { parseStatus } from '../service/protocol';
import { formatIpv4, isValidIpv4, parseIpv4, stepOctet, typeDigit } from './address';
import { areaLights } from './Advanced';
import { byBattery } from './Lights';

describe('IP address entry', () => {
  it('reads and writes dotted addresses', () => {
    expect(parseIpv4(' 192.0.2.10 ')).toEqual([192, 0, 2, 10]);
    expect(parseIpv4('192.0.2')).toBeNull();
    expect(parseIpv4('192.0.2.256')).toBeNull();
    expect(parseIpv4('192.0.2.x')).toBeNull();
    expect(formatIpv4([192, 0, 2, 10])).toBe('192.0.2.10');
  });

  it('accepts only addresses a bridge can have', () => {
    expect(isValidIpv4([192, 0, 2, 10])).toBe(true);
    expect(isValidIpv4([0, 0, 2, 10])).toBe(false);
    expect(isValidIpv4([127, 0, 0, 1])).toBe(false);
    expect(isValidIpv4([224, 0, 0, 1])).toBe(false);
    expect(isValidIpv4([192, 0, 2])).toBe(false);
  });

  it('wraps round with Up and Down', () => {
    expect(stepOctet(255, 1)).toBe(0);
    expect(stepOctet(0, -1)).toBe(255);
    expect(stepOctet(9, 1)).toBe(10);
  });

  it('builds a number from typed digits and moves on when no more fit', () => {
    let f = typeDigit(168, 0, 1);
    expect(f).toEqual({ value: 1, typed: 1, full: false });
    f = typeDigit(f.value, f.typed, 9);
    expect(f).toEqual({ value: 19, typed: 2, full: false });
    f = typeDigit(f.value, f.typed, 2);
    expect(f).toEqual({ value: 192, typed: 3, full: true });
    // 3 then 0 makes 30, and no third digit could keep it at most 255.
    f = typeDigit(0, 0, 3);
    expect(typeDigit(f.value, f.typed, 0)).toEqual({ value: 30, typed: 2, full: true });
    // A first 0 is the whole number, as in 192.0.2.10.
    expect(typeDigit(168, 0, 0)).toEqual({ value: 0, typed: 1, full: true });
    // A digit that would pass 255 starts the number again.
    expect(typeDigit(25, 2, 9)).toEqual({ value: 9, typed: 1, full: false });
  });
});

describe('byBattery', () => {
  it('puts low batteries first, then the emptiest', () => {
    const sorted = byBattery([
      { name: 'Full', battery: 90, low: false },
      { name: 'Low', battery: 12, low: true },
      { name: 'Half', battery: 50, low: false },
      { name: 'Lower', battery: 5, low: true },
    ]);
    expect(sorted.map((a) => a.name)).toEqual(['Lower', 'Low', 'Half', 'Full']);
  });
});

describe('areaLights', () => {
  const health = JSON.stringify({ lights: [{ index: 1, name: 'Floor lamp', product: 'Signe' }, { index: 4, name: 'Shelf' }], accessories: [] });

  it("lists the area's lights, named from the health check", () => {
    const s = parseStatus({ area_id: 'a', areas: JSON.stringify([{ id: 'a', name: 'Den', layout: [[0, 0, 0]], fixtures: [[0], [0]] }]), health });
    const { lights, loading, empty } = areaLights(s);
    expect(lights).toEqual([{ index: 0, name: 'Light 1', product: '' }, { index: 1, name: 'Floor lamp', product: 'Signe' }]);
    expect(loading).toBe(false);
    expect(empty).toBe('');
  });

  it('falls back to the lights the health check found', () => {
    const s = parseStatus({ area_id: 'a', areas: JSON.stringify([{ id: 'a', name: 'Den' }]), health });
    expect(areaLights(s).lights.map((l) => l.index)).toEqual([1, 4]);
  });

  it('waits for the health check, then says when there is nothing', () => {
    const areas = JSON.stringify([{ id: 'a', name: 'Den' }]);
    expect(areaLights(parseStatus({ area_id: 'a', areas }))).toMatchObject({ loading: true, empty: '' });
    const none = areaLights(parseStatus({ area_id: 'a', areas, health: '{"lights":[]}' }));
    expect(none.loading).toBe(false);
    expect(none.empty).toMatch(/No lights found/);
    const gone = areaLights(parseStatus({ area_id: 'b', areas, health: '{"lights":[]}' }));
    expect(gone.empty).toMatch(/isn't on the bridge/);
  });
});
