import { useEffect, useState, type ReactNode } from 'react';
import { Focusable, Hints, Icon, Level, Options, RoomMap, useScreenIds } from '../design/components';
import { SettingPreview } from '../design/Preview';
import type { ServiceClient } from '../service/client';
import { BRIGHTNESS_LEVELS, COLOUR_MODES, RESPONSE_MODES, STILL_ACTIONS, TV_OFF_ACTIONS, type Status } from '../service/protocol';
import { BRIGHTNESS, COLOUR, RESPONSE, STILL, TV_OFF, areaLine } from './labels';

// Browsing never saves. OK saves and goes back; Back leaves things as they were.

export interface Choice<T extends string = string> { value: T; title: string; desc?: string; tag?: string; lead?: ReactNode; disabled?: boolean }

export function Picker<T extends string>(props: {
  eyebrow: string; title: string; text: string; note?: ReactNode;
  choices: Choice<T>[]; current: string; onChoose: (value: T) => void; onBrowse?: (value: T) => void;
  /** Drawn for the option under the focus. */
  preview?: (browsed: string) => ReactNode;
}) {
  const ids = useScreenIds();
  const [browsed, setBrowsed] = useState(props.current);
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">{props.eyebrow}</div>
          <h2 id={ids.title}>{props.title}</h2>
          <p className="lead" id={ids.lead}>{props.text}</p>
          {props.note}
          {props.preview?.(browsed)}
        </div>
        <Options labelledBy={ids.title} describedBy={ids.lead}>
          {props.choices.map((c) => (
            <Focusable key={c.value} focusId={c.value} autoFocusHere={c.value === props.current} className="option" disabled={c.disabled}
              aria-current={c.value === props.current ? 'true' : undefined}
              onClick={() => props.onChoose(c.value)} onRemoteFocus={() => { setBrowsed(c.value); props.onBrowse?.(c.value); }}>
              {c.lead}
              <span className="option-text">
                <span className="option-title">{c.title}</span>
                {c.desc && <span className="option-desc">{c.desc}</span>}
              </span>
              {c.value === props.current ? <span className="chip"><Icon name="check" className="chevron" />Current</span> : c.tag ? <span className="chip plain">{c.tag}</span> : null}
            </Focusable>
          ))}
        </Options>
      </div>
      <Hints back="Cancel" />
    </section>
  );
}

type Props = { status: Status; client: ServiceClient; back: () => void };

export function ColourPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Colour" title="How colours are chosen" text="Average is gentle. Dominant is bolder and can change more suddenly."
      choices={COLOUR_MODES.map((v) => ({ value: v, ...COLOUR[v] }))} current={status.colourMode}
      preview={(v) => <SettingPreview colour={v} brightness={status.brightness} />}
      onChoose={(v) => { client.command({ colour_mode: v }); back(); }} />
  );
}

export function ResponsePicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="Response" title="How quickly lights react" text="Smooth suits films and TV. Try Fast or Direct for games."
      note={<p className="note">The preview is slowed down to show the difference.</p>}
      choices={RESPONSE_MODES.map((v) => ({ value: v, ...RESPONSE[v] }))} current={status.responseMode}
      preview={(v) => <SettingPreview colour={status.colourMode} brightness={status.brightness} response={v} />}
      onChoose={(v) => { client.command({ response_mode: v }); back(); }} />
  );
}

export function BrightnessPicker({ status, client, back }: Props) {
  // The lights show the highlighted level while this screen is open.
  useEffect(() => () => client.preview(''), [client]);
  const live = status.enabled && status.state === 'streaming';
  return (
    <Picker eyebrow="Brightness" title="How bright the lights go" text="Move through the levels to compare."
      note={<p className={'note' + (live ? '' : ' warn')}>{live ? 'Your lights show each level as you move.' : 'Start sync to see each level on your lights.'}</p>}
      choices={BRIGHTNESS_LEVELS.map((v, i) => ({ value: v, ...BRIGHTNESS[v], lead: <Level value={i + 1} /> }))} current={status.brightness}
      onBrowse={(v) => client.preview(v)}
      preview={(v) => <SettingPreview colour={status.colourMode} brightness={v} />}
      onChoose={(v) => { client.command({ brightness: v }); back(); }} />
  );
}

export function TvOffPicker({ status, client, back, chooseScene }: Props & { chooseScene: () => void }) {
  return (
    <Picker eyebrow="When the TV turns off" title="What your lights do next" text="When the TV goes off while sync is on. Stop sync always puts your lights back."
      choices={TV_OFF_ACTIONS.map((v) => ({
        value: v, title: TV_OFF[v].title, tag: v === 'off' ? 'Default' : undefined,
        desc: v === 'scene' && status.tvOffSceneName ? `Now: ${status.tvOffSceneName}. A scene sets its whole room.` : TV_OFF[v].desc,
      }))} current={status.whenTvOff}
      onChoose={(v) => {
        // A scene needs choosing first; the list saves both together.
        if (v === 'scene') return chooseScene();
        if (v !== status.whenTvOff) client.command({ when_tv_off: v });
        back();
      }} />
  );
}

export function ScenePicker({ status, client, done }: { status: Status; client: ServiceClient; done: () => void }) {
  useEffect(() => client.command({ scenes_refresh: 'true' }), [client]);
  const current = status.whenTvOff === 'scene' ? status.tvOffScene : '';
  // Null until the service has read the scenes; empty when none includes these lights.
  const scenes = status.scenes;
  return (
    <Picker eyebrow="When the TV turns off" title="Which scene to recall" text="Scenes that include the lights of this area. A scene sets every light in its room."
      note={!scenes ? <p className="note">Reading your scenes…</p> : !scenes.length ? <p className="note">No scene includes these lights. Make one in the Hue app.</p> : null}
      choices={(scenes ?? []).map((s) => ({ value: s.id, title: s.name, desc: s.room }))} current={current}
      onChoose={(v) => { client.command({ tv_off_scene: v, when_tv_off: 'scene' }); done(); }} />
  );
}

export function StillPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="When the picture is still" title="What your lights do in a pause" text="After 30 seconds without movement, for example a paused film. Sync picks up as soon as the picture moves."
      note={<p className="note">Effects come from your Hue lights themselves.</p>}
      choices={STILL_ACTIONS.map((v) => ({ value: v, title: STILL[v].title, desc: STILL[v].desc, tag: v === 'fire' ? 'Default' : undefined }))} current={status.whenStill}
      onChoose={(v) => { if (v !== status.whenStill) client.command({ when_still: v }); back(); }} />
  );
}

export function RoomPicker({ status, client, back }: Props) {
  useEffect(() => {
    client.command({ areas_refresh: 'true' });
    return () => client.find('stop');
  }, [client]);
  return (
    <Picker eyebrow="Entertainment area" title="Which lights follow this TV" text="These are the entertainment areas on your bridge. Make or edit them in the Hue app."
      note={status.areasError ? <p className="note bad">{status.areasError}</p> : status.areasLoading ? <p className="note">Checking the bridge…</p>
        : <p className="note">Move to an area and its lights flash, so you can see which they are.</p>}
      choices={status.areas.map((a) => ({
        value: a.id, title: a.name, desc: areaLine(a),
        lead: <span className="option-map"><RoomMap area={a} small /></span>,
      }))} current={status.areaId}
      onBrowse={(v) => client.find('area:' + v)}
      onChoose={(v) => { if (v !== status.areaId) client.command({ area_id: v }); back(); }} />
  );
}
