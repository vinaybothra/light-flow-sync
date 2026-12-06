import { useMemo } from 'react';
import { encode } from 'uqr';
import { Focusable, Hints, Icon, Options, useScreenIds } from '../design/components';
import { useFrameRate } from '../design/frameRate';
import { engineVersion } from '../platform';
import type { Snapshot } from '../service/client';
import type { Route } from '../App';
import { DETECTED, LINK, SHAPE, areaLine } from './labels';
import { bridgeLine, reportUrl, settingsInUse, tvLine, verdict } from './report';

/** Everything the engine and the connection have to say, by where it comes from. */
function messages(snapshot: Snapshot): { from: string; text: string }[] {
  const s = snapshot.status;
  return [
    { from: 'Error', text: s?.error ?? '' },
    { from: 'Warning', text: s?.warning ?? '' },
    { from: 'Capture', text: s?.captureProblem ?? '' },
    { from: 'Entertainment areas', text: s?.areasError ?? '' },
    { from: 'Connection', text: snapshot.connectionError },
    { from: 'Engine start and capture', text: s?.startup ?? '' },
    { from: 'Engine stop', text: s?.shutdown ?? '' },
  ].filter((m) => m.text);
}

const LIGHTS_SHOWN = 8;

/** A QR code drawn as one SVG path, dark on a white square so phones read it in either theme. */
function QrCode({ text }: { text: string }) {
  const qr = useMemo(() => encode(text, { ecc: 'L', border: 2 }), [text]);
  const path = useMemo(() => {
    let d = '';
    qr.data.forEach((row, y) => row.forEach((on, x) => { if (on) d += `M${x} ${y}h1v1h-1z`; }));
    return d;
  }, [qr]);
  return (
    <svg className="qr" viewBox={`0 0 ${qr.size} ${qr.size}`} shapeRendering="crispEdges" aria-hidden>
      <rect width={qr.size} height={qr.size} fill="#fff" />
      <path d={path} fill="#000" />
    </svg>
  );
}

export function Diagnostics({ snapshot, go }: { snapshot: Snapshot; go: (r: Route) => void }) {
  const rate = useFrameRate();
  const s = snapshot.status;
  const engine = engineVersion();
  const report = useMemo(() => (s ? reportUrl(s, engine) : ''), [s, engine]);
  if (!s) return null;
  const problems = messages(snapshot).filter((m) => m.from !== 'Engine start and capture' && m.from !== 'Engine stop');
  const top = verdict(snapshot);
  const tv = s.tv;
  const health = s.health;
  const area = s.areas.find((a) => a.id === s.areaId);
  const lights = health?.lights ?? [];
  const switches = s.switches ?? [];
  const steering = switches.filter((d) => d.on).length;
  const lowSwitches = switches.filter((d) => d.low).length;
  const accessories = health?.accessories ?? [];
  const lowAccessories = accessories.filter((a) => a.low).length;
  const settings = settingsInUse(s);
  const shape = s.pictureShape === 'auto' ? 'Auto: ' + (s.shapeDetected ? DETECTED[s.shapeDetected].toLowerCase() : 'looking') : SHAPE[s.pictureShape].title;
  return (
    <section className="screen diagnostics" aria-label="Diagnostics">
      <header className="topbar"><div className="eyebrow">Diagnostics</div>
        {/* Development builds only: test pictures for checking the lights from a desk. */}
        {import.meta.env.VITE_REPORT_URL ? <Focusable focusId="pattern" className="btn quiet compact" onClick={() => go('pattern')}>Test patterns</Focusable> : null}
      </header>
      <div className="verdict">
        <h2 className={'verdict-text ' + top.tone}><i className={'dot ' + top.tone} />{top.text}</h2>
        <p className="note">Take a photo of this screen to send with a report. It shows no addresses, serial numbers or ids.</p>
      </div>

      <div className="diag">
        <div className="fact diag-tv">
          <div className="fact-term">This TV</div>
          {tv
            ? <ul className="diag-lines">
                <li className="diag-big">{tvLine(tv) || 'Model not reported'}</li>
                <li>Tizen {tv.tizen || 'unknown'}{tv.firmware ? ' · software ' + tv.firmware : ''}</li>
                <li>{[tv.resolution ? 'Picture ' + tv.resolution.replace('x', ' × ') : '', tv.network === 'wired' ? 'Wired network' : tv.network === 'wireless' ? 'Wi-Fi' : ''].filter(Boolean).join(' · ') || 'Picture size not reported'}</li>
              </ul>
            : <p className="diag-lines muted">Reading the TV's details…</p>}
        </div>

        <div className="fact diag-bridge">
          <div className="fact-term">Hue Bridge</div>
          {s.setup.stage !== 'ready'
            ? <p className="diag-lines muted">Not set up yet.</p>
            : health
              ? <ul className="diag-lines">
                  <li className="diag-big">{bridgeLine(health.bridge) || 'Hue Bridge'}</li>
                  <li>Software {health.bridge.software || 'unknown'}</li>
                  <li className={health.bridgeUpdate === 'none' ? '' : 'warn'}>{health.bridgeUpdate === 'ready' ? 'An update is ready' : health.bridgeUpdate === 'installing' ? 'Updating now' : 'Up to date'}</li>
                </ul>
              : <p className="diag-lines muted">{s.areaId ? 'Reading the bridge…' : 'Shown once an area is chosen.'}</p>}
        </div>

        <div className="fact diag-area">
          <div className="fact-term">Area and lights</div>
          <div className="diag-big ellipsis">{s.area || 'No area chosen'}</div>
          {area && <div className="muted small-line">{areaLine(area)}</div>}
          <ul className="diag-list">
            {lights.slice(0, LIGHTS_SHOWN).map((l) => (
              <li key={l.index}>
                <i className={'dot ' + (LINK[l.link].tone || 'good')} />
                <span className="ellipsis">{l.name}<span className="muted"> · {l.product || 'Hue light'}</span></span>
                {l.link !== 'ok' && <b className={LINK[l.link].tone}>{LINK[l.link].label}</b>}
              </li>
            ))}
            {lights.length > LIGHTS_SHOWN && <li className="muted">+ {lights.length - LIGHTS_SHOWN} more</li>}
            {!health && s.areaId && <li className="muted">Reading your lights…</li>}
          </ul>
          <ul className="diag-lines small">
            <li>{switches.length
              ? <>Dimmer switches: {steering} of {switches.length} steer sync{s.dimmerLevel !== 100 ? ` · at ${s.dimmerLevel} %` : ''}{lowSwitches ? <span className="bad"> · {lowSwitches} battery low</span> : null}</>
              : 'No dimmer switches'}</li>
            <li>{accessories.length
              ? <>Other accessories: {accessories.length}{lowAccessories ? <span className="bad"> · {lowAccessories} battery low</span> : ' · batteries fine'}</>
              : 'No other accessories'}</li>
          </ul>
        </div>

        <div className="fact diag-sync">
          <div className="fact-term">Sync now</div>
          <ul className="diag-lines">
            {s.latency
              ? <>
                  <li className="diag-big">{s.latency.totalMs} ms<span className="muted"> capture to light</span></li>
                  <li>Worst {s.latency.maxMs} ms · 95 % under {s.latency.p95Ms} ms</li>
                  <li>{s.latency.framesHz.toFixed(1)} pictures a second · dropped {s.latency.skippedPct} %</li>
                </>
              : <li className="muted">Timings show while sync is streaming.</li>}
            <li>{shape}{s.nightActive ? ' · night comfort on' : ''}</li>
            <li>Launcher {rate.fps} fps · worst frame {rate.worstMs} ms</li>
          </ul>
        </div>

        <div className="fact diag-report">
          <QrCode text={report} />
          <div className="diag-report-text">
            <div className="fact-term">Report it</div>
            <p>Scan with your phone. It opens a new issue with these details filled in.</p>
            <p className="muted small">Launcher {__APP_VERSION__} · Engine {s.version || 'unknown'} · {engine ? 'Chromium ' + engine : 'web engine unknown'}</p>
          </div>
        </div>

        <div className="fact diag-settings">
          <div className="fact-term">Settings changed</div>
          <p className="diag-clamp">{settings.length ? settings.join(' · ') : 'None: every setting is as installed.'}</p>
        </div>

        {/* Messages can be long: OK opens them in full. */}
        <Focusable focusId="messages" autoFocusHere className="fact diag-messages" onClick={() => go('messages')}>
          <span className="fact-term">Messages<Icon name="chevron" className="chevron" /></span>
          <span className={'diag-clamp' + (problems.length ? '' : ' muted')}>{problems.map((m) => m.text).join(' · ') || 'No warnings or errors.'}</span>
        </Focusable>
      </div>
      <Hints />
    </section>
  );
}

/** Every message in full, one to a row, for reading from the sofa. */
export function Messages({ snapshot }: { snapshot: Snapshot }) {
  const ids = useScreenIds();
  const all = messages(snapshot);
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Diagnostics</div>
          <h2 id={ids.title}>Messages</h2>
          <p className="lead" id={ids.lead}>What the sync engine and the connection to it report, in full. Move down to read on.</p>
        </div>
        <Options labelledBy={ids.title} describedBy={ids.lead}>
          {all.length ? all.map((m, i) => (
            <Focusable key={m.from} focusId={'message-' + i} autoFocusHere={i === 0} className="option message">
              <span className="option-text">
                <span className="option-desc">{m.from}</span>
                <span className="message-text">{m.text}</span>
              </span>
            </Focusable>
          )) : (
            <Focusable focusId="none" autoFocusHere className="option message">
              <span className="option-text"><span className="option-title">No warnings or errors.</span></span>
            </Focusable>
          )}
        </Options>
      </div>
      <Hints />
    </section>
  );
}
