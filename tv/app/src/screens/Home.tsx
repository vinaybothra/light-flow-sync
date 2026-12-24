import { useEffect, useState, useRef } from 'react';
import { Focusable, Hints, Icon, Logo, RoomMap, useScreenIds } from '../design/components';
import type { IconName } from '../design/icons';
import type { ServiceClient } from '../service/client';
import type { Status } from '../service/protocol';
import { BRIGHTNESS, COLOUR, RESPONSE, STILL, areaLine, healthLine, sentence } from './labels';
import { useAnnounce } from './context';
import type { Route } from '../App';

type Tone = '' | 'good' | 'warn' | 'bad';
interface Story { tone: Tone; eyebrow: string; title: string; body: string; busy?: boolean }

const outdated = (s: Status) => !!s.version && s.version !== __APP_VERSION__;

function story(s: Status, starting: boolean, confirmed: boolean, failure: string): Story {
  if (confirmed) return { tone: 'good', eyebrow: 'Sync is on', title: 'Enjoy the show.', body: 'Going back to your picture.' };
  if (starting) return { tone: '', eyebrow: 'Starting', title: 'Waking your lights…', body: 'This closes as soon as the TV confirms.', busy: true };
  if (failure) return { tone: 'bad', eyebrow: 'Not started', title: "Sync wasn't confirmed.", body: failure };
  if (outdated(s)) return { tone: 'warn', eyebrow: 'Restart needed', title: 'An older sync service is still running.', body: `Restart the TV to load version ${__APP_VERSION__}.` };
  if (s.state === 'error') return { tone: 'bad', eyebrow: 'Needs attention', title: "Sync can't start.", body: s.error || 'Open Help for the details.' };
  if (s.state === 'restoring') return { tone: '', eyebrow: 'Stopping', title: 'Handing your lights back.', body: 'They return to how they were before sync started.', busy: true };
  if (s.captureProblem === 'unavailable')
    return { tone: 'warn', eyebrow: 'Capture unavailable', title: "This TV can't be read.", body: "Its software doesn't let the app read the picture. Help has the details." };
  if (!s.areaId) return { tone: 'warn', eyebrow: 'Choose an area', title: 'Which lights should follow the TV?', body: 'Open Area and pick the entertainment area around this TV.' };
  if (s.enabled && s.state === 'busy')
    return { tone: 'warn', eyebrow: 'Lights in use', title: 'Another app is using your lights.', body: 'Sync continues by itself when it stops.' };
  if (s.enabled && s.state === 'resting')
    return { tone: '', eyebrow: 'Paused picture', title: 'Your lights are resting.', body: `${STILL[s.whenStill].title} plays until the picture moves again.` };
  if (s.enabled && s.state === 'scheduled')
    return { tone: '', eyebrow: 'Scheduled', title: s.syncStarts ? `Sync starts at ${s.syncStarts}.` : 'Sync starts later.', body: 'Until then your lights are left alone. Active hours are in Help, Advanced.' };
  if (s.enabled && s.state === 'retrying')
    return { tone: 'warn', eyebrow: 'Reconnecting', title: 'Looking for your bridge.', body: s.error || 'Check that the bridge has power and network. This keeps trying.' };
  // "Starting: panel" is the service waiting for this menu to close before it sends.
  if (s.enabled && s.state === 'connecting' && !/Starting: panel/.test(s.startup)) return { tone: '', eyebrow: 'Connecting', title: 'Reaching your bridge…', body: 'One moment.', busy: true };
  if (s.enabled && s.captureProblem)
    return { tone: 'warn', eyebrow: 'No picture', title: "This source isn't sharing its picture.", body: 'Sync is on, but there is nothing to read. Try another app or input.' };
  if (s.enabled) return { tone: 'good', eyebrow: 'Sync is on', title: 'Your lights follow the picture.', body: 'Colours hold still while this menu is open.' };
  return { tone: '', eyebrow: 'Ready', title: 'Light up what you watch.', body: 'Start sync, then go back to your show.' };
}

export function Home({ status, client, go, leave }: { status: Status; client: ServiceClient; go: (r: Route) => void; leave: () => void }) {
  const ids = useScreenIds();
  const [starting, setStarting] = useState(false);
  const [confirmed, setConfirmed] = useState(false);
  const [failure, setFailure] = useState('');

  useEffect(() => {
    if (!confirmed) return;
    const id = window.setTimeout(() => {
      setConfirmed(false);
      leave();
    }, 700);
    return () => window.clearTimeout(id);
  }, [confirmed, leave]);

  const on = status.enabled;
  // A start that timed out may still have gone through: once sync is on, the failure is old news.
  const s = story(status, starting, confirmed, on ? '' : failure);
  useAnnounce(s.busy || s.tone === 'bad' || confirmed ? `${s.eyebrow}. ${s.title}` : '');
  const area = status.areas.find((a) => a.id === status.areaId);
  // The map needs the area's layout, which the service reads from the bridge when asked.
  const asked = useRef(false);
  useEffect(() => {
    if (!status.areaId || area || asked.current) return;
    asked.current = true;
    client.command({ areas_refresh: 'true' });
  }, [status.areaId, area, client]);
  const live = on && status.state === 'streaming';
  const problem = status.health ? healthLine(status.health.lights) : '';
  const lost = status.health?.lights.filter((l) => l.link === 'lost').map((l) => l.index) ?? [];
  const blocked = !status.areaId || outdated(status) || status.captureProblem === 'unavailable' || status.state === 'restoring' || status.state === 'error';
  const toggle = () => {
    if (starting || confirmed || (blocked && !on)) return;
    setFailure('');
    if (on) {
      client.command({ enabled: 'false' });
      return;
    }
    // The service confirms, the launcher closes, and only then does the session begin.
    setStarting(true);
    void client.startAndRelease().then((reason) => {
      setStarting(false);
      if (reason) setFailure(reason);
      else setConfirmed(true);
    });
  };

  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <header className="topbar">
        <div className="brand"><Logo /><span>Light Flow Sync</span></div>
        <div className="pill">
          <i className={'dot ' + (live ? 'good live' : s.tone === 'bad' ? 'bad' : s.tone === 'warn' ? 'warn' : '')} />
          {status.area ? status.area : 'No area chosen'}
          {live ? (status.nightActive ? ' · night comfort' : ' · syncing') : on ? (status.state === 'scheduled' ? ' · scheduled' : ' · on') : ' · off'}
        </div>
      </header>

      <div className="home-main">
        {/* Only the words are redrawn when the story changes, so they rise in again while
            the buttons, and the focus on one of them, stay where they are. */}
        <div className="hero">
          <div key={'eyebrow-' + s.eyebrow} className={'eyebrow ' + s.tone}>{s.busy && <i className="spinner" />}{s.eyebrow}</div>
          <h1 key={'title-' + s.eyebrow} id={ids.title}>{s.title}</h1>
          <p key={'lead-' + s.eyebrow} className="lead" id={ids.lead}>{s.body}</p>
          <div className="actions">
            {on && !starting && !confirmed && (
              <Focusable focusId="watch" autoFocusHere className="btn primary" onClick={leave}>
                <Icon name="play" size="s" solid />Back to the picture
              </Focusable>
            )}
            <Focusable focusId="power" autoFocusHere={!on} className={'btn ' + (on ? 'quiet' : 'primary')} onClick={toggle}
              aria-disabled={(blocked && !on) || starting || confirmed}>
              {starting ? <i className="spinner" /> : <Icon name={on ? 'stop' : 'play'} size="s" solid />}
              {starting ? 'Starting…' : on ? 'Stop sync' : 'Start sync'}
            </Focusable>
          </div>
          {problem && !starting && !confirmed && (
            <Focusable focusId="lights" className="notice" onClick={() => go('lights')}>
              <i className={'dot ' + (lost.length ? 'bad' : 'warn')} /><span>{sentence(problem)}</span>
              <Icon name="chevron" size="s" className="chevron" />
            </Focusable>
          )}
        </div>

        <RoomMap
          area={area}
          colours={live ? status.lightColours : []}
          lost={lost}
          caption={
            <>
              <span>{area ? area.name : status.area || 'No area chosen'}</span>
              <span>{live ? 'Colours being sent now' : area ? areaLine(area) : status.areaId ? 'Reading your lights…' : ''}</span>
            </>
          }
        />
      </div>

      <nav className="tiles" aria-label="Settings">
        <Tile id="room" label="Area" icon="room" value={status.area || 'Choose'} onClick={() => go('room')} />
        <Tile id="colour" label="Colour" icon="colour" value={COLOUR[status.colourMode].title} onClick={() => go('colour')} />
        <Tile id="response" label="Response" icon="response" value={RESPONSE[status.responseMode].title} onClick={() => go('response')} />
        <Tile id="brightness" label="Brightness" icon="brightness" value={BRIGHTNESS[status.brightness].title} onClick={() => go('brightness')} />
        <Tile id="help" label="Help" icon="help" value="Details & reset" onClick={() => go('help')} />
      </nav>
      <Hints back="Close" />
    </section>
  );
}

function Tile({ id, label, icon, value, onClick }: { id: string; label: string; icon: IconName; value: string; onClick: () => void }) {
  return (
    <Focusable focusId={id} className="tile" onClick={onClick} aria-label={`${label}: ${value}`}>
      <span className="tile-body">
        <span className="tile-top"><span className="tile-label">{label}</span><span className="tile-icon"><Icon name={icon} /></span></span>
        <span className="tile-value">{value}</span>
      </span>
    </Focusable>
  );
}
