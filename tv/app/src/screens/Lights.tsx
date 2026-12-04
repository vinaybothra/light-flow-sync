import { useEffect, useState } from 'react';
import { Focusable, Hints, RoomMap } from '../design/components';
import type { ServiceClient } from '../service/client';
import type { LightHealth, Status } from '../service/protocol';
import { LINK, healthLine } from './labels';

const UPDATE: Record<string, string> = { ready: 'Update ready in the Hue app', installing: 'Updating…' };

/** Each light of the area with how it is doing; moving onto one makes it blink. */
export function Lights({ status, client }: { status: Status; client: ServiceClient }) {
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
  const lost = health?.lights.filter((l) => l.link === 'lost').map((l) => l.index) ?? [];
  const browse = (light: LightHealth) => {
    setFocus(light.index);
    client.find(`light:${status.areaId}:${light.index}`);
  };
  const line = health ? healthLine(health.lights) : '';
  const streaming = status.enabled && status.state === 'streaming';

  return (
    <section className="screen">
      <div className="split">
        <div className="split-text">
          <div className={'eyebrow' + (line ? (lost.length ? ' bad' : ' warn') : '')}>Lights and accessories</div>
          <h2>{!status.areaId ? 'No area chosen yet.' : !health ? 'Reading your lights…' : line ? line[0].toUpperCase() + line.slice(1) + '.' : 'Every light is answering.'}</h2>
          <p className="lead">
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
          {health && health.bridgeUpdate !== 'none' && <p className="note">{health.bridgeUpdate === 'installing' ? 'Your bridge is updating.' : 'A bridge update is ready. Install it from the Hue app.'}</p>}
        </div>
        <div className="options">
          {!health && status.areaId
            ? [0, 1, 2].map((i) => <div key={i} className="skeleton" aria-hidden />)
            : health?.lights.map((l, i) => (
                <Focusable key={l.index} focusId={'light-' + l.index} autoFocusHere={i === 0} className="option" onRemoteFocus={() => browse(l)} onClick={() => browse(l)}>
                  <i className={'option-dot ' + (LINK[l.link]?.tone || '')} />
                  <span className="option-text">
                    <span className="option-title">{l.name}</span>
                    <span className="option-desc" style={{ display: 'block' }}>{[l.product, UPDATE[l.update]].filter(Boolean).join(' · ') || 'Hue light'}</span>
                  </span>
                  <span className={'chip ' + (LINK[l.link]?.tone || 'plain')}>{LINK[l.link]?.label || l.link}</span>
                </Focusable>
              ))}
          {health && health.accessories.length > 0 && (
            <>
              <div className="list-head">Accessories</div>
              {health.accessories.map((a) => (
                <div key={a.name} className="row">
                  <span className={'battery' + (a.low ? ' low' : '')} style={{ ['--level' as string]: String(a.battery / 100) }}><i /></span>
                  <span className="option-text"><span className="option-title">{a.name}</span></span>
                  <span className={'chip ' + (a.low ? 'bad' : 'plain')}>{a.low ? `${a.battery}% · Replace soon` : `${a.battery}%`}</span>
                </div>
              ))}
            </>
          )}
        </div>
      </div>
      <Hints />
    </section>
  );
}
