import { useEffect, useState, type ReactNode } from 'react';
import { Focusable, Hints, Icon, Level, RoomMap } from '../design/components';
import { SettingPreview } from '../design/Preview';
import type { ServiceClient } from '../service/client';
import { BRIGHTNESS_LEVELS, COLOUR_MODES, TV_OFF_ACTIONS, type Status } from '../service/protocol';
import { BRIGHTNESS, COLOUR, RESPONSE, RESPONSE_ORDER, TV_OFF, areaLine } from './labels';

// Browsing never saves. OK saves and goes back; Back leaves things as they were.

interface Choice { value: string; title: string; desc?: string; tag?: string; lead?: ReactNode }

function Picker(props: {
  eyebrow: string; title: string; text: string; note?: ReactNode;
  choices: Choice[]; current: string; onChoose: (value: string) => void; onBrowse?: (value: string) => void;
  /** Drawn for the option under the focus. */
  preview?: (browsed: string) => ReactNode;
}) {
  const [browsed, setBrowsed] = useState(props.current);
  return (
    <section className="screen">
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">{props.eyebrow}</div>
          <h2>{props.title}</h2>
          <p className="lead">{props.text}</p>
          {props.note}
          {props.preview?.(browsed)}
        </div>
        <div className="options">
          {props.choices.map((c) => (
            <Focusable key={c.value} focusId={c.value} autoFocusHere={c.value === props.current} className="option"
              onClick={() => props.onChoose(c.value)} onRemoteFocus={() => { setBrowsed(c.value); props.onBrowse?.(c.value); }}>
              {c.lead}
              <span className="option-text">
                <span className="option-title">{c.title}</span>
                {c.desc && <span className="option-desc" style={{ display: 'block' }}>{c.desc}</span>}
              </span>
              {c.value === props.current ? <span className="chip"><Icon name="check" className="chevron" />Current</span> : c.tag ? <span className="chip plain">{c.tag}</span> : null}
            </Focusable>
          ))}
        </div>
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
      choices={RESPONSE_ORDER.map((v) => ({ value: v, ...RESPONSE[v] }))} current={status.responseMode}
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

export function TvOffPicker({ status, client, back }: Props) {
  return (
    <Picker eyebrow="When the TV turns off" title="What your lights do next" text="When the TV goes off while sync is on. Stop sync always puts your lights back."
      choices={TV_OFF_ACTIONS.map((v) => ({ value: v, title: TV_OFF[v].title, desc: TV_OFF[v].desc }))} current={status.whenTvOff}
      onChoose={(v) => { if (v !== status.whenTvOff) client.command({ when_tv_off: v }); back(); }} />
  );
}

export function RoomPicker({ status, client, back }: Props) {
  useEffect(() => client.command({ areas_refresh: 'true' }), [client]);
  return (
    <Picker eyebrow="Entertainment area" title="Which lights follow this TV" text="These are the entertainment areas on your bridge. Make or edit them in the Hue app."
      note={status.areasError ? <p className="note bad">{status.areasError}</p> : status.areasLoading ? <p className="note">Checking the bridge…</p> : null}
      choices={status.areas.map((a) => ({
        value: a.id, title: a.name, desc: areaLine(a),
        lead: <span className="option-map"><RoomMap area={a} small /></span>,
      }))} current={status.areaId}
      onChoose={(v) => { if (v !== status.areaId) client.command({ area_id: v }); back(); }} />
  );
}
