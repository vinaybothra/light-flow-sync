import { Focusable, Hints, Icon, Options, useScreenIds } from '../design/components';
import { useFrameRate } from '../design/frameRate';
import { engineVersion } from '../platform';
import type { Snapshot } from '../service/client';
import type { Route } from '../App';
import { DETECTED, SHAPE } from './labels';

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

export function Diagnostics({ snapshot, go }: { snapshot: Snapshot; go: (r: Route) => void }) {
  const rate = useFrameRate();
  const s = snapshot.status;
  const engine = engineVersion();
  if (!s) return null;
  const problems = messages(snapshot).filter((m) => m.from !== 'Engine start and capture' && m.from !== 'Engine stop');
  return (
    <section className="screen" aria-label="Diagnostics">
      <header className="topbar"><div className="eyebrow">Diagnostics</div>
        {/* Development builds only: test pictures for checking the lights from a desk. */}
        {import.meta.env.VITE_REPORT_URL ? <Focusable focusId="pattern" className="btn quiet compact" onClick={() => go('pattern')}>Test patterns</Focusable> : null}
      </header>
      <div className="facts">
        <div className="fact"><div className="fact-term">Sync</div><div className="fact-value big">{s.enabled ? (s.state === 'streaming' ? 'Streaming' : s.state) : 'Off'}</div></div>
        <div className="fact"><div className="fact-term">Room</div><div className="fact-value big">{s.area || 'None'}</div></div>
        <div className="fact"><div className="fact-term">Launcher</div><div className="fact-value big">{rate.fps} fps<span className="note"> · worst {rate.worstMs} ms</span></div></div>
        <div className="fact wide"><div className="fact-term">Engine start and capture</div><div className="fact-value">{s.startup || 'Nothing reported yet.'}</div></div>
        <div className="fact"><div className="fact-term">Capture to light</div>
          {s.latency
            ? <div className="fact-value"><span className="big-inline">{s.latency.totalMs} ms</span> average<br />worst {s.latency.maxMs} ms · 95 % under {s.latency.p95Ms} ms<br />capture {s.latency.captureMs} ms · wait {s.latency.waitMs} ms</div>
            : <div className="fact-value">Shown while sync is streaming.</div>}
        </div>
        <div className="fact"><div className="fact-term">Frames</div>
          {s.latency
            ? <div className="fact-value"><span className="big-inline">{s.latency.framesHz.toFixed(1)}</span> pictures a second<br />{s.latency.sentHz.toFixed(0)} packets a second<br />dropped {s.latency.skipped} ({s.latency.skippedPct} %) · {s.latency.skippedTotal} this session</div>
            : <div className="fact-value">{s.stats || 'Not streaming.'}</div>}
        </div>
        <div className="fact"><div className="fact-term">Picture shape</div>
          <div className="fact-value">{s.pictureShape === 'auto' ? 'Auto: ' + (s.shapeDetected ? DETECTED[s.shapeDetected] : 'looking') : SHAPE[s.pictureShape].title}
            {s.nightActive ? <><br />Night comfort on</> : null}{s.state === 'scheduled' ? <><br />Waiting for {s.syncStarts || 'the active hours'}</> : null}</div>
        </div>
        {/* Messages can be long: OK opens them in full. */}
        <Focusable focusId="messages" autoFocusHere className="fact wide" onClick={() => go('messages')}>
          <span className="fact-term">Messages<Icon name="chevron" className="chevron" /></span>
          <span className="fact-value">{problems.map((m) => m.text).join(' · ') || 'No warnings or errors.'}</span>
        </Focusable>
        <div className="fact"><div className="fact-term">Versions</div><div className="fact-value">Launcher {__APP_VERSION__}<br />Engine {s.version || 'unknown'}<br />Web engine {engine ? 'Chromium ' + engine : 'unknown'}</div></div>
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
