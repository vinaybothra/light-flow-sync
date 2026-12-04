import { Focusable, Hints, Icon } from '../design/components';
import { useFrameRate } from '../design/frameRate';
import { engineVersion } from '../platform';
import type { ServiceClient, Snapshot } from '../service/client';
import type { Status } from '../service/protocol';
import type { Route, Theme } from '../App';
import { DETECTED, healthLine } from './labels';


const THEME_LABEL: Record<Theme, string> = { auto: 'Auto', light: 'Light', dark: 'Dark' };
const NEXT_THEME: Record<Theme, Theme> = { auto: 'light', light: 'dark', dark: 'auto' };

export function Help({ status, go, calm, setCalm, theme, setTheme }: {
  status: Status; go: (r: Route) => void; calm: boolean; setCalm: (v: boolean) => void; theme: Theme; setTheme: (t: Theme) => void;
}) {
  return (
    <section className="screen">
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Help</div>
          <h2>Details and reset</h2>
          <p className="lead">Light Flow Sync reads the picture on this TV and sends its colours to your Hue Bridge over your home network.</p>
          <p className="note">Launcher {__APP_VERSION__} · engine {status.version || 'unknown'}</p>
        </div>
        <div className="options">
          <Focusable focusId="diagnostics" autoFocusHere className="option" onClick={() => go('diagnostics')}>
            <span className="option-text">
              <span className="option-title">Diagnostics</span>
              <span className="option-desc" style={{ display: 'block' }}>Connection, capture and messages from the engine.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
          <Focusable focusId="lights" className="option" onClick={() => go('lights')}>
            <span className="option-text">
              <span className="option-title">Lights and accessories</span>
              <span className="option-desc" style={{ display: 'block' }}>Which light is which, and whether each one answers.</span>
            </span>
            {status.health && healthLine(status.health.lights)
              ? <span className={'chip ' + (status.health.lights.some((l) => l.link === 'lost') ? 'bad' : 'warn')}>Check</span>
              : <Icon name="chevron" className="chevron" />}
          </Focusable>
          <Focusable focusId="advanced" className="option" onClick={() => go('advanced')}>
            <span className="option-text">
              <span className="option-title">Advanced</span>
              <span className="option-desc" style={{ display: 'block' }}>TV off, pauses, each light's range, dark scenes, hours and picture shape.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
          <Focusable focusId="theme" className="option" onClick={() => setTheme(NEXT_THEME[theme])}>
            <span className="option-text">
              <span className="option-title">Appearance</span>
              <span className="option-desc" style={{ display: 'block' }}>Auto is light by day and dark from 7 in the evening.</span>
            </span>
            <span className="chip plain">{THEME_LABEL[theme]}</span>
          </Focusable>
          <Focusable focusId="calm" className="option" onClick={() => setCalm(!calm)}>
            <span className="option-text">
              <span className="option-title">Reduce motion</span>
              <span className="option-desc" style={{ display: 'block' }}>Screens change without animation.</span>
            </span>
            <span className={'chip' + (calm ? '' : ' plain')}>{calm ? 'On' : 'Off'}</span>
          </Focusable>
          <Focusable focusId="reset" className="option" onClick={() => go('reset')}>
            <span className="option-text">
              <span className="option-title">Reset pairing</span>
              <span className="option-desc" style={{ display: 'block' }}>Forget the bridge and set up again.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
        </div>
      </div>
      <Hints />
    </section>
  );
}

export function ResetConfirm({ client, back, done }: { client: ServiceClient; back: () => void; done: () => void }) {
  return (
    <section className="screen">
      <div className="centre">
        <div className="eyebrow warn">Reset pairing</div>
        <h2>Forget this bridge?</h2>
        <p className="lead">This TV forgets the bridge and its room, and sync stops. Your lights, scenes and the Hue app are not changed.</p>
        <div className="actions">
          <Focusable focusId="keep" autoFocusHere className="btn primary" onClick={back}>Keep pairing</Focusable>
          <Focusable focusId="reset" className="btn danger" onClick={() => { client.setupAction('reset'); done(); }}>Reset</Focusable>
        </div>
      </div>
      <Hints back="Keep pairing" />
    </section>
  );
}

export function Diagnostics({ snapshot, go }: { snapshot: Snapshot; go: (r: Route) => void }) {
  const rate = useFrameRate();
  const s = snapshot.status as Status;
  const engine = engineVersion();
  return (
    <section className="screen">
      <header className="topbar"><div className="eyebrow">Diagnostics</div>
        {/* Development builds only: test pictures for checking the lights from a desk. */}
        {import.meta.env.VITE_REPORT_URL ? <Focusable focusId="pattern" className="btn quiet" style={{ height: 64, padding: "0 32px" }} onClick={() => go("pattern")}>Test patterns</Focusable> : null}
      </header>
      <dl className="facts">
        <div className="fact"><dt>Sync</dt><dd className="big">{s.enabled ? (s.state === 'streaming' ? 'Streaming' : s.state) : 'Off'}</dd></div>
        <div className="fact"><dt>Room</dt><dd className="big">{s.area || 'None'}</dd></div>
        <div className="fact"><dt>Launcher</dt><dd className="big">{rate.fps} fps<span className="note"> · worst {rate.worstMs} ms</span></dd></div>
        <div className="fact wide"><dt>Engine start and capture</dt><dd>{s.startup || 'Nothing reported yet.'}</dd></div>
        <div className="fact"><dt>Capture to light</dt>
          {s.latency
            ? <dd><span className="big-inline">{s.latency.totalMs} ms</span> average<br />worst {s.latency.maxMs} ms · 95 % under {s.latency.p95Ms} ms<br />capture {s.latency.captureMs} ms · wait {s.latency.waitMs} ms</dd>
            : <dd>Shown while sync is streaming.</dd>}
        </div>
        <div className="fact"><dt>Frames</dt>
          {s.latency
            ? <dd><span className="big-inline">{s.latency.framesHz.toFixed(1)}</span> pictures a second<br />{s.latency.sentHz.toFixed(0)} packets a second<br />dropped {s.latency.skipped} ({s.latency.skippedPct} %) · {s.latency.skippedTotal} this session</dd>
            : <dd>{s.stats || 'Not streaming.'}</dd>}
        </div>
        <div className="fact"><dt>Picture shape</dt><dd>{s.pictureShape === 'auto' ? 'Auto: ' + (DETECTED[s.shapeDetected] || 'looking') : s.pictureShape === 'full' ? 'Full screen' : s.pictureShape === 'cinema' ? 'Cinema' : '4:3'}
          {s.nightActive ? <><br />Night comfort on</> : null}{s.state === 'scheduled' ? <><br />Waiting for {s.syncStarts || 'the active hours'}</> : null}</dd></div>
        <div className="fact wide"><dt>Messages</dt>
          <dd>{[s.error, s.warning, s.captureProblem && 'Capture: ' + s.captureProblem, s.areasError, snapshot.connectionError].filter(Boolean).join(' · ') || 'No warnings or errors.'}</dd>
        </div>
        <div className="fact"><dt>Versions</dt><dd>Launcher {__APP_VERSION__}<br />Engine {s.version || 'unknown'}<br />Web engine {engine ? 'Chromium ' + engine : 'unknown'}</dd></div>
      </dl>
      <Hints />
    </section>
  );
}

export function Boot({ lost, error, leave }: { lost: boolean; error: string; leave: () => void }) {
  return (
    <section className="screen">
      <div className="centre">
        {lost ? (
          <>
            <div className="eyebrow bad">No answer</div>
            <h2>The sync engine isn't responding.</h2>
            <p className="lead">{error || 'It did not answer.'} This keeps trying. If it stays like this, restart the TV by holding the power button.</p>
            <Focusable autoFocusHere className="btn quiet" onClick={leave}>Close</Focusable>
          </>
        ) : (
          <>
            <div className="eyebrow"><i className="spinner" />Starting</div>
            <h2>Getting ready…</h2>
            <p className="lead">Waking the sync engine. This takes a few seconds the first time.</p>
          </>
        )}
      </div>
    </section>
  );
}
