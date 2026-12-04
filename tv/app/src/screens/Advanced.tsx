import { useEffect, useState } from 'react';
import { Focusable, Hints, Icon, RoomMap } from '../design/components';
import type { ServiceClient } from '../service/client';
import { ACTIVE_FROM, DARK_SCENES, FLASH_LIMITS, LIGHT_FLOOR, LIGHT_MAX, NIGHT_FROM, PICTURE_SHAPES, type Status } from '../service/protocol';
import type { Route, Theme } from '../App';
import { Picker } from './Pickers';
import { DARK, DETECTED, FLASH, SHAPE, STILL, TV_OFF, activeLabel, limitLabel, nightLabel } from './labels';

// Settings most people never need. Every default here is how sync behaved before
// these existed, so leaving this screen alone changes nothing.

type Props = { status: Status; client: ServiceClient; back: () => void };

function Card({ id, group, title, desc, value, tone = 'plain', first, onClick }: {
  id: string; group: string; title: string; desc: string; value: string; tone?: string; first?: boolean; onClick: () => void;
}) {
  return (
    <Focusable focusId={id} autoFocusHere={first} className="card" onClick={onClick}>
      <span className="card-text" data-group={group}>
        <span className="card-head">
          <span className="card-title">{title}</span>
          <span className={'chip ' + tone}>{value}</span>
        </span>
        <span className="card-desc">{desc}</span>
      </span>
    </Focusable>
  );
}

const THEME_LABEL: Record<Theme, string> = { auto: 'Auto', light: 'Light', dark: 'Dark' };
const NEXT_THEME: Record<Theme, Theme> = { auto: 'light', light: 'dark', dark: 'auto' };
const THEME_DESC: Record<Theme, string> = { auto: 'Light by day, dark from 7 in the evening.', light: 'Always light.', dark: 'Always dark.' };

export function Advanced({ status, go, calm, setCalm, theme, setTheme }: {
  status: Status; go: (r: Route) => void; calm: boolean; setCalm: (v: boolean) => void; theme: Theme; setTheme: (t: Theme) => void;
}) {
  const limited = status.lightLimits.length;
  const shape = SHAPE[status.pictureShape] || SHAPE.full;
  return (
    <section className="screen">
      <div className="split advanced">
        <div className="split-text">
          <div className="eyebrow">Advanced</div>
          <h2>Fine-tune your lights</h2>
          <p className="lead">All of this is optional. Left as they are, these settings keep sync working the way it always has.</p>
          {status.nightActive && <p className="note">Night comfort is on now, until 6:00.</p>}
        </div>
        <div className="cards">
          <Card id="tvoff" first group="Power" title="When the TV turns off" desc="What your lights do then."
            value={status.whenTvOff === 'scene' && status.tvOffSceneName ? status.tvOffSceneName : (TV_OFF[status.whenTvOff] || TV_OFF.restore).short}
            onClick={() => go('tvoff')} />
          <Card id="still" group="Power" title="When the picture is still" desc="Colours or an effect in a pause."
            value={(STILL[status.whenStill] || STILL.keep).short} onClick={() => go('still')} />
          <Card id="limits" group="Lights" title="Brightness per light" desc="A most and a least for each light."
            value={limited ? `${limited} light${limited === 1 ? '' : 's'} set` : 'All full range'} tone={limited ? '' : 'plain'} onClick={() => go('limits')} />
          <Card id="dark" group="Lights" title="Dark scenes" desc="Dimly lit, off, or a warm glow."
            value={(DARK[status.darkScenes] || DARK.follow).short} tone={status.darkScenes === 'follow' ? 'plain' : ''} onClick={() => go('dark')} />
          <Card id="flash" group="Lights" title="Flash limiter" desc="Softens sudden full-screen flashes."
            value={(FLASH[status.flashLimit] || FLASH.off).short} tone={status.flashLimit === 'on' ? '' : 'plain'} onClick={() => go('flash')} />
          <Card id="shape" group="Picture" title="Picture shape" desc="Read the picture around black bars."
            value={status.pictureShape === 'auto' && status.shapeDetected ? 'Auto · ' + (DETECTED[status.shapeDetected] || '') : shape.short}
            tone={status.pictureShape === 'full' ? 'plain' : ''} onClick={() => go('shape')} />
          <Card id="active" group="Schedule" title="Active hours" desc="When sync may run."
            value={activeLabel(status.activeFrom).short} tone={status.activeFrom === 'always' ? 'plain' : ''} onClick={() => go('active')} />
          <Card id="night" group="Schedule" title="Night comfort" desc="Dimmer and calmer late at night."
            value={status.nightActive ? 'On now' : nightLabel(status.nightFrom).short} tone={status.nightFrom === 'off' ? 'plain' : ''} onClick={() => go('night')} />
          <Card id="theme" group="Screen" title="Appearance" desc={THEME_DESC[theme]}
            value={THEME_LABEL[theme]} onClick={() => setTheme(NEXT_THEME[theme])} />
          <Card id="calm" group="Screen" title="Reduce motion" desc="Screens change without animation."
            value={calm ? 'On' : 'Off'} onClick={() => setCalm(!calm)} />
        </div>
      </div>
      <Hints />
    </section>
  );
}

/** A 16:9 picture with the shape's bars, and where the lights read it. */
function ShapeDiagram({ shape }: { shape: string }) {
  const cinema = shape === 'cinema', side = shape === 'four_three';
  return (
    <div className={'shape-diagram' + (cinema ? ' cinema' : '') + (side ? ' side' : '')} aria-hidden>
      <i className="bar top" /><i className="bar bottom" /><i className="bar left" /><i className="bar right" />
      <span className="picture">{shape === 'auto' ? 'Auto finds the bars' : ''}</span>
      {[0, 1, 2, 3, 4, 5, 6, 7].map((i) => <b key={i} className={'probe p' + i} />)}
    </div>
  );
}

export function ShapePicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Picture shape" title="Where the picture is read"
      text="Films and older shows leave black bars. Reading inside them keeps your lights in colour."
      note={status.pictureShape === 'auto' && status.shapeDetected ? <p className="note">Auto sees: {DETECTED[status.shapeDetected] || status.shapeDetected}.</p> : undefined}
      preview={(v) => <ShapeDiagram shape={v} />}
      choices={PICTURE_SHAPES.map((v) => ({ value: v, ...SHAPE[v], tag: v === 'full' ? 'Default' : undefined }))} current={status.pictureShape}
      onChoose={(v) => { if (v !== status.pictureShape) client.command({ picture_shape: v }); back(); }} />
  );
}

export function DarkPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Dark scenes" title="What your lights do in the dark"
      text="When the picture goes nearly black, as at night or between scenes."
      choices={DARK_SCENES.map((v) => ({ value: v, ...DARK[v], tag: v === 'follow' ? 'Default' : undefined }))} current={status.darkScenes}
      onChoose={(v) => { if (v !== status.darkScenes) client.command({ dark_scenes: v }); back(); }} />
  );
}

export function FlashPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Flash limiter" title="Soften sudden flashes"
      text="Explosions and cuts to white can light the room in an instant. The limiter takes the edge off."
      note={status.nightFrom !== 'off' ? <p className="note">Night comfort turns it on by itself late at night.</p> : undefined}
      choices={FLASH_LIMITS.map((v) => ({ value: v, ...FLASH[v], tag: v === 'off' ? 'Default' : undefined }))} current={status.flashLimit}
      onChoose={(v) => { if (v !== status.flashLimit) client.command({ flash_limit: v }); back(); }} />
  );
}

export function ActivePicker({ status, client, back }: Props) {
  const sunset = status.sunsetKnown;
  return (
    <Picker eyebrow="Active hours" title="When sync may run"
      text="Outside these hours sync waits and leaves your lights alone. It always stops at 5:00."
      note={status.activeFrom === 'sunset' && status.syncStarts ? <p className="note">Sunset today is at {status.syncStarts}.</p> : undefined}
      choices={ACTIVE_FROM.map((v) => ({
        value: v, ...activeLabel(v),
        ...(v === 'sunset' && sunset !== true
          ? { desc: sunset === false ? 'Set your location in the Hue app to use sunset.' : 'Checking your bridge for its location…', disabled: v !== status.activeFrom }
          : {}),
        tag: v === 'always' ? 'Default' : undefined,
      }))} current={status.activeFrom}
      onChoose={(v) => { if (v !== status.activeFrom) client.command({ active_from: v }); back(); }} />
  );
}

export function NightPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Night comfort" title="Calmer late at night"
      text="Lights are 40 % dimmer and sudden flashes are softened, until 6:00."
      choices={NIGHT_FROM.map((v) => ({ value: v, ...nightLabel(v), tag: v === 'off' ? 'Default' : undefined }))} current={status.nightFrom}
      onChoose={(v) => { if (v !== status.nightFrom) client.command({ night_from: v }); back(); }} />
  );
}

/** The area's lights, by name, with how far each may go. */
function useLights(status: Status, client: ServiceClient) {
  useEffect(() => {
    client.command({ health_refresh: 'true', areas_refresh: 'true' });
  }, [client]);
  const area = status.areas.find((a) => a.id === status.areaId);
  const count = area?.fixtures?.length ?? 0;
  const names = status.health?.lights ?? [];
  return {
    area,
    lights: Array.from({ length: count }, (_, i) => ({
      index: i,
      name: names.find((l) => l.index === i)?.name || `Light ${i + 1}`,
      product: names.find((l) => l.index === i)?.product || '',
    })),
  };
}

export function LightLimits({ status, client, open }: { status: Status; client: ServiceClient; open: (index: number) => void }) {
  const { area, lights } = useLights(status, client);
  const [focus, setFocus] = useState<number | undefined>();
  useEffect(() => () => client.find('stop'), [client]);
  const streaming = status.enabled && status.state === 'streaming';
  return (
    <section className="screen">
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Brightness per light</div>
          <h2>{!status.areaId ? 'No area chosen yet.' : 'Give a light its own range.'}</h2>
          <p className="lead">{!status.areaId ? 'Choose an entertainment area on Home first.'
            : 'Keep a lamp beside you from glaring, or never let the one behind the TV go fully dark.'}</p>
          {area && (
            <div className="lights-map">
              <RoomMap area={area} focus={focus} colours={streaming ? status.lightColours : []}
                caption={<><span>{area.name}</span><span>{focus === undefined ? '' : lights[focus]?.name}</span></>} />
            </div>
          )}
        </div>
        <div className="options">
          {status.areaId && !lights.length
            ? [0, 1, 2].map((i) => <div key={i} className="skeleton" aria-hidden />)
            : lights.map((l, i) => {
                const set = status.lightLimits.find((x) => x.index === l.index);
                return (
                  <Focusable key={l.index} focusId={'light-' + l.index} autoFocusHere={i === 0} className="option"
                    onRemoteFocus={() => { setFocus(l.index); client.find(`light:${status.areaId}:${l.index}`); }} onClick={() => open(l.index)}>
                    <span className="option-text">
                      <span className="option-title">{l.name}</span>
                      <span className="option-desc" style={{ display: 'block' }}>{l.product || 'Hue light'}</span>
                    </span>
                    <span className={'chip' + (set ? '' : ' plain')}>{set ? limitLabel(set.max, set.min) : 'Full range'}</span>
                  </Focusable>
                );
              })}
        </div>
      </div>
      <Hints />
    </section>
  );
}

export function LightLimitPicker({ status, client, index }: { status: Status; client: ServiceClient; index: number }) {
  const { area, lights } = useLights(status, client);
  const saved = status.lightLimits.find((x) => x.index === index) ?? { index, max: 100, min: 0 };
  const [chosen, setChosen] = useState({ max: saved.max, min: saved.min });
  // The light shows the highlighted value while this screen is open; finding stops so it does not blink over it.
  useEffect(() => {
    client.find('stop');
    return () => client.previewLight('');
  }, [client]);
  const choose = (max: number, min: number) => {
    setChosen({ max, min });
    client.command({ light_limit: `${index}:${max}:${min}` });
  };
  const live = status.enabled && status.state === 'streaming';
  const name = lights[index]?.name || `Light ${index + 1}`;
  return (
    <section className="screen">
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Brightness per light</div>
          <h2>{name}</h2>
          <p className="lead">The most caps how bright it gets. The least keeps it from going fully dark, in the colour it last showed.</p>
          <p className={'note' + (live ? '' : ' warn')}>{live ? 'This light shows each value as you move.' : 'Start sync to see each value on your light.'}</p>
          {area && <div className="lights-map small"><RoomMap area={area} focus={index} colours={live ? status.lightColours : []} caption={<><span>{area.name}</span><span>{name}</span></>} /></div>}
        </div>
        <div className="limit-rows">
          <div className="list-head">Most</div>
          <div className="segments">
            {LIGHT_MAX.map((m) => (
              <Focusable key={m} focusId={'max-' + m} autoFocusHere={m === chosen.max} className={'segment' + (m === chosen.max ? ' current' : '')}
                onRemoteFocus={() => client.previewLight(`${index}:${m}:${chosen.min}`)} onClick={() => choose(m, chosen.min)}>
                {m === chosen.max && <Icon name="check" />}{m} %
              </Focusable>
            ))}
          </div>
          <div className="list-head">Least</div>
          <div className="segments">
            {LIGHT_FLOOR.map((f) => (
              <Focusable key={f} focusId={'min-' + f} className={'segment' + (f === chosen.min ? ' current' : '')}
                onRemoteFocus={() => client.previewLight(`${index}:${chosen.max}:${f}`)} onClick={() => choose(chosen.max, f)}>
                {f === chosen.min && <Icon name="check" />}{f ? f + ' %' : 'Off'}
              </Focusable>
            ))}
          </div>
          <p className="note">OK keeps a value. Back when you are done.</p>
        </div>
      </div>
      <Hints back="Done" />
    </section>
  );
}
