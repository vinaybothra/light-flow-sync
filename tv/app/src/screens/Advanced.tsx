import { useEffect, useState, type ReactNode } from 'react';
import { Focusable, Hints, Icon, Options, RoomMap, useScreenIds } from '../design/components';
import type { ServiceClient } from '../service/client';
import { ACTIVE_FROM, DARK_SCENES, FLASH_LIMITS, LIGHT_FLOOR, LIGHT_MAX, NIGHT_FROM, PICTURE_SHAPES, type Status } from '../service/protocol';
import type { Route, Theme } from '../App';
import { Picker } from './Pickers';
import { DARK, DETECTED, FLASH, SHAPE, STILL, TV_OFF, activeLabel, limitLabel, nightLabel } from './labels';

// Settings to fine-tune sync. Each starts at the choice that suits most homes in the
// evening; the Default tag in each list marks it.

type Props = { status: Status; client: ServiceClient; back: () => void };

/** A setting. Most open a picker and show their value in a chip; a card that changes in
 *  place shows a switch or a cycle mark instead, so it does not look like one that opens. */
function Card({ id, title, desc, value, tone = 'plain', first, onClick, control, pressed }: {
  id: string; title: string; desc: string; value?: string; tone?: string; first?: boolean; onClick: () => void; control?: ReactNode; pressed?: boolean;
}) {
  return (
    <Focusable focusId={id} autoFocusHere={first} className="card" onClick={onClick} aria-pressed={pressed}>
      <span className="card-text">
        <span className="card-head">
          <span className="card-title">{title}</span>
          {control ?? <span className={'chip ' + tone}>{value}</span>}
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
  const ids = useScreenIds();
  const limited = status.lightLimits.length;
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split advanced">
        <div className="split-text">
          <div className="eyebrow">Advanced</div>
          <h2 id={ids.title}>Fine-tune your lights</h2>
          <p className="lead" id={ids.lead}>All of this is optional. Each setting starts at the choice that suits most evenings at home.</p>
          {status.nightActive && <p className="note">Night comfort is on now, until 6:00.</p>}
        </div>
        <div className="cards" role="group" aria-labelledby={ids.title} aria-describedby={ids.lead}>
          <Card id="tvoff" first title="When the TV turns off" desc="What your lights do then."
            value={status.whenTvOff === 'scene' && status.tvOffSceneName ? status.tvOffSceneName : TV_OFF[status.whenTvOff].short}
            onClick={() => go('tvoff')} />
          <Card id="still" title="When the picture is still" desc="Colours or an effect in a pause."
            value={STILL[status.whenStill].short} onClick={() => go('still')} />
          <Card id="limits" title="Brightness per light" desc="A most and a least for each light."
            value={limited ? `${limited} light${limited === 1 ? '' : 's'} set` : 'All full range'} tone={limited ? '' : 'plain'} onClick={() => go('limits')} />
          <Card id="dark" title="Dark scenes" desc="Dimly lit, off, a warm glow, or a slow fade."
            value={DARK[status.darkScenes].short} tone={status.darkScenes === 'follow' ? 'plain' : ''} onClick={() => go('dark')} />
          <Card id="flash" title="Flash limiter" desc="Softens sudden full-screen flashes."
            value={FLASH[status.flashLimit].short} tone={status.flashLimit === 'on' ? '' : 'plain'} onClick={() => go('flash')} />
          <Card id="shape" title="Picture shape" desc="Read the picture around black bars."
            value={status.pictureShape === 'auto' && status.shapeDetected ? 'Auto · ' + DETECTED[status.shapeDetected] : SHAPE[status.pictureShape].short}
            tone={status.pictureShape === 'full' ? 'plain' : ''} onClick={() => go('shape')} />
          <Card id="active" title="Active hours" desc="When sync may run."
            value={activeLabel(status.activeFrom).short} tone={status.activeFrom === 'always' ? 'plain' : ''} onClick={() => go('active')} />
          <Card id="night" title="Night comfort" desc="Dimmer, warmer and calmer at night."
            value={status.nightActive ? 'On now' : nightLabel(status.nightFrom).short} tone={status.nightFrom === 'off' ? 'plain' : ''} onClick={() => go('night')} />
          <Card id="theme" title="Appearance" desc={THEME_DESC[theme]} onClick={() => setTheme(NEXT_THEME[theme])}
            control={<span className="chip plain cycle"><Icon name="cycle" size="s" />{THEME_LABEL[theme]}</span>} />
          <Card id="calm" title="Reduce motion" desc="Screens change without animation." onClick={() => setCalm(!calm)} pressed={calm}
            control={<span className={'switch' + (calm ? ' on' : '')} aria-hidden><i /></span>} />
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
      note={status.pictureShape === 'auto' && status.shapeDetected ? <p className="note">Auto sees: {DETECTED[status.shapeDetected]}.</p> : undefined}
      preview={(v) => <ShapeDiagram shape={v} />}
      choices={PICTURE_SHAPES.map((v) => ({ value: v, ...SHAPE[v], tag: v === 'full' ? 'Default' : undefined }))} current={status.pictureShape}
      onChoose={(v) => { if (v !== status.pictureShape) client.command({ picture_shape: v }); back(); }} />
  );
}

export function DarkPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Dark scenes" title="What your lights do in the dark"
      text="When the picture goes nearly black, as at night or between scenes."
      choices={DARK_SCENES.map((v) => ({ value: v, ...DARK[v], tag: v === 'glow' ? 'Default' : undefined }))} current={status.darkScenes}
      onChoose={(v) => { if (v !== status.darkScenes) client.command({ dark_scenes: v }); back(); }} />
  );
}

export function FlashPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Flash limiter" title="Soften sudden flashes"
      text="Explosions and cuts to white can light the room in an instant. The limiter takes the edge off."
      note={status.nightFrom !== 'off' ? <p className="note">Night comfort turns it on by itself at night.</p> : undefined}
      choices={FLASH_LIMITS.map((v) => ({ value: v, ...FLASH[v], tag: v === 'on' ? 'Default' : undefined }))} current={status.flashLimit}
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
        tag: v === '17:00' ? 'Default' : undefined,
      }))} current={status.activeFrom}
      onChoose={(v) => { if (v !== status.activeFrom) client.command({ active_from: v }); back(); }} />
  );
}

export function NightPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Night comfort" title="Easier on the eyes at night"
      text="Lights are 40 % dimmer, white turns warm, and sudden flashes are softened, until 6:00."
      choices={NIGHT_FROM.map((v) => ({ value: v, ...nightLabel(v), tag: v === '18:00' ? 'Default' : undefined }))} current={status.nightFrom}
      onChoose={(v) => { if (v !== status.nightFrom) client.command({ night_from: v }); back(); }} />
  );
}

/**
 * The area's lights, by name, with how far each may go. The area's fixtures give the
 * lights and their order; when the bridge does not describe them, the lights its health
 * check found stand in. `loading` is true until there is something to show or it is
 * clear there is nothing.
 */
export function areaLights(status: Status) {
  const area = status.areas.find((a) => a.id === status.areaId);
  const named = status.health?.lights ?? [];
  const lights = area?.fixtures
    ? area.fixtures.map((_, i) => {
        const known = named.find((l) => l.index === i);
        return { index: i, name: known?.name || `Light ${i + 1}`, product: known?.product || '' };
      })
    : named.map((l) => ({ index: l.index, name: l.name, product: l.product }));
  const loading = !lights.length && !!status.areaId && !status.areasError
    && (status.areasLoading || !status.areas.length || (!!area && !status.health));
  const empty = !lights.length && !!status.areaId && !loading
    ? status.areasError || (area ? 'No lights found in this area. Check it in the Hue app.' : "This area isn't on the bridge any more. Choose another on Home.")
    : '';
  return { area, lights, loading, empty };
}

function useLights(status: Status, client: ServiceClient) {
  useEffect(() => {
    client.command({ health_refresh: 'true', areas_refresh: 'true' });
  }, [client]);
  return areaLights(status);
}

export function LightLimits({ status, client, open }: { status: Status; client: ServiceClient; open: (index: number) => void }) {
  const ids = useScreenIds();
  const { area, lights, loading, empty } = useLights(status, client);
  const [focus, setFocus] = useState<number | undefined>();
  useEffect(() => () => client.find('stop'), [client]);
  const streaming = status.enabled && status.state === 'streaming';
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Brightness per light</div>
          <h2 id={ids.title}>{!status.areaId ? 'No area chosen yet.' : 'Give a light its own range.'}</h2>
          <p className="lead" id={ids.lead}>{!status.areaId ? 'Choose an entertainment area on Home first.'
            : 'Keep a lamp beside you from glaring, or never let the one behind the TV go fully dark.'}</p>
          {empty && <p className={'note' + (status.areasError ? ' bad' : ' warn')}>{empty}</p>}
          {area && (
            <div className="lights-map">
              <RoomMap area={area} focus={focus} colours={streaming ? status.lightColours : []}
                caption={<><span>{area.name}</span><span>{focus === undefined ? '' : lights.find((l) => l.index === focus)?.name}</span></>} />
            </div>
          )}
        </div>
        <Options labelledBy={ids.title} describedBy={ids.lead}>
          {loading
            ? [0, 1, 2].map((i) => <div key={i} className="skeleton" aria-hidden />)
            : lights.map((l, i) => {
                const set = status.lightLimits.find((x) => x.index === l.index);
                return (
                  <Focusable key={l.index} focusId={'light-' + l.index} autoFocusHere={i === 0} className="option"
                    onRemoteFocus={() => { setFocus(l.index); client.find(`light:${status.areaId}:${l.index}`); }} onClick={() => open(l.index)}>
                    <span className="option-text">
                      <span className="option-title">{l.name}</span>
                      <span className="option-desc">{l.product || 'Hue light'}</span>
                    </span>
                    <span className={'chip' + (set ? '' : ' plain')}>{set ? limitLabel(set.max, set.min) : 'Full range'}</span>
                  </Focusable>
                );
              })}
        </Options>
      </div>
      <Hints />
    </section>
  );
}

export function LightLimitPicker({ status, client, index }: { status: Status; client: ServiceClient; index: number }) {
  const ids = useScreenIds();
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
  const name = lights.find((l) => l.index === index)?.name || `Light ${index + 1}`;
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Brightness per light</div>
          <h2 id={ids.title}>{name}</h2>
          <p className="lead" id={ids.lead}>The most caps how bright it gets. The least keeps it from going fully dark, in the colour it last showed.</p>
          <p className={'note' + (live ? '' : ' warn')}>{live ? 'This light shows each value as you move.' : 'Start sync to see each value on your light.'}</p>
          {area && <div className="lights-map small"><RoomMap area={area} focus={index} colours={live ? status.lightColours : []} caption={<><span>{area.name}</span><span>{name}</span></>} /></div>}
        </div>
        <div className="limit-rows">
          <div className="list-head" id={ids.title + '-max'}>Most</div>
          <div className="segments" role="group" aria-labelledby={ids.title + '-max'}>
            {LIGHT_MAX.map((m) => (
              <Focusable key={m} focusId={'max-' + m} autoFocusHere={m === chosen.max} className={'segment' + (m === chosen.max ? ' current' : '')}
                aria-pressed={m === chosen.max}
                onRemoteFocus={() => client.previewLight(`${index}:${m}:${chosen.min}`)} onClick={() => choose(m, chosen.min)}>
                {m === chosen.max && <Icon name="check" />}{m} %
              </Focusable>
            ))}
          </div>
          <div className="list-head" id={ids.title + '-min'}>Least</div>
          <div className="segments" role="group" aria-labelledby={ids.title + '-min'}>
            {LIGHT_FLOOR.map((f) => (
              <Focusable key={f} focusId={'min-' + f} className={'segment' + (f === chosen.min ? ' current' : '')}
                aria-pressed={f === chosen.min}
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
