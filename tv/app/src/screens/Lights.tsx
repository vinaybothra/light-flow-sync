import { useEffect, useMemo, useState } from 'react';
import { Focusable, Hints, Options, RoomMap, useScreenIds } from '../design/components';
import type { ServiceClient } from '../service/client';
import type { Accessory, DimmerSwitch, LightHealth, Status, UpdateState } from '../service/protocol';
import { LINK, healthLine, sentence } from './labels';

const UPDATE: Partial<Record<UpdateState, string>> = { ready: 'Update ready in the Hue app', installing: 'Updating…' };

/** Low batteries first, then the emptiest. */
export function byBattery(accessories: Accessory[]): Accessory[] {
  return [...accessories].sort((a, b) => Number(b.low) - Number(a.low) || a.battery - b.battery);
}

/** What a dimmer switch does for sync, for its row. */
export function switchLine(d: DimmerSwitch, level: number): string {
  const what = d.on ? 'Dims and stops sync' + (level < 100 ? ` · sync at ${level} %` : '') : 'Not used by sync';
  return d.low ? what + ' · battery low' : what;
}

/** Each light of the area with how it is doing; moving onto one makes it blink. The
 *  dimmer switches follow, each turned on or off for sync with OK, then the other
 *  accessories, so every row can be reached and read. */
export function Lights({ status, client }: { status: Status; client: ServiceClient }) {
  const ids = useScreenIds();
  const [focus, setFocus] = useState<number | undefined>();
  useEffect(() => {
    client.command({ health_refresh: 'true' });
    const id = window.setInterval(() => client.command({ health_refresh: 'true' }), 30000);
    return () => {
      window.clearInterval(id);
      client.find('stop');
    };
  }, [client]);
  const area = status.areas.find((a) => a.id === status.areaId);
  const health = status.health;
  const accessories = useMemo(() => byBattery(health?.accessories ?? []), [health]);
  const switches = status.switches ?? [];
  const lost = health?.lights.filter((l) => l.link === 'lost').map((l) => l.index) ?? [];
  const browse = (light: LightHealth) => {
    setFocus(light.index);
    client.find(`light:${status.areaId}:${light.index}`);
  };
  const leaveLights = () => {
    setFocus(undefined);
    client.find('stop');
  };
  const line = health ? healthLine(health.lights) : '';
  const streaming = status.enabled && status.state === 'streaming';

  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className={'eyebrow' + (line ? (lost.length ? ' bad' : ' warn') : '')}>Lights and accessories</div>
          <h2 id={ids.title}>{!status.areaId ? 'No area chosen yet.' : !health ? 'Reading your lights…' : line ? sentence(line) + '.' : 'Every light is answering.'}</h2>
          <p className="lead" id={ids.lead}>
            {!status.areaId
              ? 'Choose an entertainment area on Home first.'
              : streaming
                ? 'Move to a light and it flashes white in the picture, so you can see which one it is.'
                : 'Move to a light and it blinks, so you can see which one it is.'}
          </p>
          {area && (
            <div className="lights-map">
              <RoomMap area={area} focus={focus} lost={lost} colours={streaming ? status.lightColours : []} caption={<><span>{area.name}</span><span>{focus === undefined ? '' : health?.lights.find((l) => l.index === focus)?.name}</span></>} />
            </div>
          )}
          {switches.length > 0 && <p className="note">A dimmer switch that is on steers sync: brighten and dim change its brightness, and Off stops sync and turns the lights off.</p>}
          {health && health.bridgeUpdate !== 'none' && <p className="note">{health.bridgeUpdate === 'installing' ? 'Your bridge is updating.' : 'A bridge update is ready. Install it from the Hue app.'}</p>}
        </div>
        <Options labelledBy={ids.title} describedBy={ids.lead}>
          {!health && status.areaId
            ? [0, 1, 2].map((i) => <div key={i} className="skeleton" aria-hidden />)
            : health?.lights.map((l, i) => (
                <Focusable key={l.index} focusId={'light-' + l.index} autoFocusHere={i === 0} className="option" onRemoteFocus={() => browse(l)} onClick={() => browse(l)}>
                  <i className={'option-dot ' + LINK[l.link].tone} />
                  <span className="option-text">
                    <span className="option-title">{l.name}</span>
                    <span className="option-desc">{[l.product, UPDATE[l.update]].filter(Boolean).join(' · ') || 'Hue light'}</span>
                  </span>
                  <span className={'chip ' + (LINK[l.link].tone || 'plain')}>{LINK[l.link].label}</span>
                </Focusable>
              ))}
          {switches.length > 0 && (
            <>
              <div className="list-head">Dimmer switches</div>
              {switches.map((d, i) => (
                <Focusable key={d.id} focusId={'switch-' + d.id} autoFocusHere={!health?.lights.length && i === 0} className="option row"
                  aria-pressed={d.on} onRemoteFocus={leaveLights}
                  onClick={() => client.command({ dimmer_switch: `${d.id}:${d.on ? 'off' : 'on'}` })}>
                  {d.battery !== null
                    ? <span className={'battery' + (d.low ? ' low' : '')} style={{ ['--level' as string]: String(d.battery / 100) }}><i /></span>
                    : <span className="battery unknown" aria-hidden><i /></span>}
                  <span className="option-text">
                    <span className="option-title">{d.name}</span>
                    <span className={'option-desc' + (d.low ? ' bad' : '')}>{switchLine(d, status.dimmerLevel)}</span>
                  </span>
                  <span className={'switch' + (d.on ? ' on' : '')} aria-hidden><i /></span>
                </Focusable>
              ))}
            </>
          )}
          {accessories.length > 0 && (
            <>
              <div className="list-head">Accessories</div>
              {accessories.map((a, i) => (
                <Focusable key={i + ':' + a.name} focusId={'accessory-' + i} autoFocusHere={!health?.lights.length && !switches.length && i === 0} className="option row"
                  onRemoteFocus={leaveLights}>
                  <span className={'battery' + (a.low ? ' low' : '')} style={{ ['--level' as string]: String(a.battery / 100) }}><i /></span>
                  <span className="option-text"><span className="option-title">{a.name}</span></span>
                  <span className={'chip ' + (a.low ? 'bad' : 'plain')}>{a.low ? `${a.battery}% · Replace soon` : `${a.battery}%`}</span>
                </Focusable>
              ))}
            </>
          )}
        </Options>
      </div>
      <Hints />
    </section>
  );
}
