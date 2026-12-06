import { describe, expect, it } from 'vitest';
import { oneOf, parseStatus } from './protocol';

describe('parseStatus', () => {
  it('fills every field from an empty reply', () => {
    const s = parseStatus({});
    expect(s.state).toBe('error');
    expect(s.enabled).toBe(false);
    expect(s.colourMode).toBe('average');
    expect(s.responseMode).toBe('output-clocked');
    expect(s.brightness).toBe('standard');
    expect(s.whenTvOff).toBe('off');
    expect(s.whenStill).toBe('fire');
    expect(s.pictureShape).toBe('full');
    expect(s.activeFrom).toBe('17:00');
    expect(s.nightFrom).toBe('18:00');
    expect(s.darkScenes).toBe('glow');
    expect(s.flashLimit).toBe('on');
    expect(s.areas).toEqual([]);
    expect(s.health).toBeNull();
    expect(s.scenes).toBeNull();
    expect(s.latency).toBeNull();
    expect(s.sunsetKnown).toBeNull();
    expect(s.shapeDetected).toBeNull();
    expect(s.setup.stage).toBe('ready');
    expect(s.lightColours).toEqual([]);
  });

  it('falls back to the default for values it does not know', () => {
    const s = parseStatus({
      state: 'dancing', colour_mode: 'loud', response_mode: 'warp', brightness: 'blinding', when_tv_off: 'explode',
      when_still: 'disco', picture_shape: 'round', active_from: '03:00', night_from: 'noon', dark_scenes: 'x', flash_limit: 'maybe',
      setup_stage: 'later', shape_detected: 'triangle',
    });
    expect(s.state).toBe('error');
    expect(s.colourMode).toBe('average');
    expect(s.responseMode).toBe('output-clocked');
    expect(s.brightness).toBe('standard');
    expect(s.whenTvOff).toBe('off');
    expect(s.whenStill).toBe('fire');
    expect(s.pictureShape).toBe('full');
    expect(s.activeFrom).toBe('17:00');
    expect(s.nightFrom).toBe('18:00');
    expect(s.darkScenes).toBe('glow');
    expect(s.flashLimit).toBe('on');
    expect(s.setup.stage).toBe('ready');
    expect(s.shapeDetected).toBeNull();
  });

  it('keeps the values it knows', () => {
    const s = parseStatus({ state: 'streaming', enabled: 'true', colour_mode: 'dominant', active_from: '19:00', setup_stage: 'bridges', shape_detected: 'cinema' });
    expect(s.state).toBe('streaming');
    expect(s.enabled).toBe(true);
    expect(s.colourMode).toBe('dominant');
    expect(s.activeFrom).toBe('19:00');
    expect(s.setup.stage).toBe('bridges');
    expect(s.shapeDetected).toBe('cinema');
  });

  it('knows every night comfort start, from 18:00 to 00:00', () => {
    for (const h of ['18:00', '19:00', '20:00', '21:00', '22:00', '23:00', '00:00']) expect(parseStatus({ night_from: h }).nightFrom).toBe(h);
    expect(parseStatus({ night_from: '17:00' }).nightFrom).toBe('18:00');
  });

  it('reads bad JSON as empty instead of throwing', () => {
    const s = parseStatus({ areas: '[{', health: 'not json', latency: '{"total_ms":', light_limits: '{}', setup_bridges: 'null', scenes: '[1,' });
    expect(s.areas).toEqual([]);
    expect(s.health).toBeNull();
    expect(s.latency).toBeNull();
    expect(s.lightLimits).toEqual([]);
    expect(s.setup.bridges).toEqual([]);
    expect(s.scenes).toEqual([]);
  });

  it('tells scenes not read yet from no scenes', () => {
    expect(parseStatus({}).scenes).toBeNull();
    expect(parseStatus({ scenes: '[]' }).scenes).toEqual([]);
    expect(parseStatus({ scenes: '[{"id":"s1","name":"Relax","room":"Den"},{"name":"no id"}]' }).scenes)
      .toEqual([{ id: 's1', name: 'Relax', room: 'Den' }]);
  });

  it('drops malformed list items and keeps the good ones', () => {
    const s = parseStatus({
      areas: JSON.stringify([
        { id: 'a', name: 'Den', lights: 2, layout: [[0, 1, 0.5], [1, 'x'], [0.2, 0.3]], fixtures: [[0], [1]] },
        { name: 'no id' },
        { id: 'b', layout: [[0, 0, 0]], fixtures: [[0, 3]] },
      ]),
      health: JSON.stringify({
        lights: [{ index: 0, name: 'Lamp', link: 'weak', update: 'soon' }, { index: -1 }, { name: 'no index' }],
        accessories: [{ name: 'Dimmer', battery: 12, low: true }, { name: 'No battery' }],
        bridge: { update: 'ready' },
      }),
      light_limits: JSON.stringify([{ index: 1, max: 60, min: 10 }, { index: 'x', max: 1, min: 0 }]),
      setup_bridges: JSON.stringify([{ Id: 'b1', Ip: '192.0.2.10', Name: 'Hue', Model: 'BSB002' }, { id: 'b2' }, { ip: 'no id' }]),
    });
    expect(s.areas).toHaveLength(2);
    expect(s.areas[0]).toMatchObject({ id: 'a', name: 'Den', lights: 2, layout: [[0, 1, 0.5], [0.2, 0.3]] });
    // A fixture pointing past the layout is not trusted.
    expect(s.areas[1]).toMatchObject({ id: 'b', name: 'Unnamed area', fixtures: undefined });
    expect(s.health?.lights).toEqual([{ index: 0, name: 'Lamp', product: '', link: 'weak', update: 'none' }]);
    expect(s.health?.accessories).toEqual([{ name: 'Dimmer', battery: 12, low: true }]);
    expect(s.health?.bridgeUpdate).toBe('ready');
    expect(s.lightLimits).toEqual([{ index: 1, max: 60, min: 10 }]);
    expect(s.setup.bridges).toEqual([
      { id: 'b1', ip: '192.0.2.10', name: 'Hue', model: 'BSB002' },
      { id: 'b2', ip: '', name: 'Hue Bridge', model: '' },
    ]);
  });

  it('accepts only short lists of hex colours', () => {
    expect(parseStatus({ light_colours: 'ff0000,00ff00' }).lightColours).toEqual(['#ff0000', '#00ff00']);
    expect(parseStatus({ light_colours: 'ff0000,red' }).lightColours).toEqual([]);
  });

  it('reads the dimmer switches and the step they left sync at', () => {
    const none = parseStatus({});
    expect(none.dimmerLevel).toBe(100);
    expect(none.switches).toBeNull();
    const s = parseStatus({ dimmer_level: '45', switches: '[{"id":"sw","name":"Hall","on":false,"battery":130,"low":true},{"name":"no id"},{"id":"x"}]' });
    expect(s.dimmerLevel).toBe(45);
    expect(s.switches).toEqual([
      { id: 'sw', name: 'Hall', on: false, battery: 100, low: true },
      { id: 'x', name: 'Dimmer switch', on: true, battery: null, low: false },
    ]);
    expect(parseStatus({ dimmer_level: '5' }).dimmerLevel).toBe(100);
    expect(parseStatus({ dimmer_level: '33.5' }).dimmerLevel).toBe(100);
    expect(parseStatus({ switches: '[]' }).switches).toEqual([]);
  });

  it('gives back the same objects while a field does not change', () => {
    const reply = { areas: '[{"id":"a","name":"Den"}]', health: '{"lights":[]}', scenes: '[]', light_colours: 'ff0000' };
    const a = parseStatus(reply);
    const b = parseStatus({ ...reply });
    expect(b.areas).toBe(a.areas);
    expect(b.health).toBe(a.health);
    expect(b.scenes).toBe(a.scenes);
    expect(b.lightColours).toBe(a.lightColours);
    const c = parseStatus({ ...reply, areas: '[{"id":"a","name":"Loft"}]' });
    expect(c.areas).not.toBe(a.areas);
    expect(c.areas[0]?.name).toBe('Loft');
  });
});

describe('oneOf', () => {
  it('returns known values and the fallback otherwise', () => {
    expect(oneOf('b', ['a', 'b'] as const, 'a')).toBe('b');
    expect(oneOf('c', ['a', 'b'] as const, 'a')).toBe('a');
    expect(oneOf(undefined, ['a', 'b'] as const, 'b')).toBe('b');
  });
});
