import { Focusable, Hints, Icon, Options, useScreenIds } from '../design/components';
import type { Status } from '../service/protocol';
import type { Route } from '../App';
import { healthLine } from './labels';

export function Help({ status, go }: { status: Status; go: (r: Route) => void }) {
  const ids = useScreenIds();
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">Help</div>
          <h2 id={ids.title}>Details and reset</h2>
          <p className="lead" id={ids.lead}>Light Flow Sync reads the picture on this TV and sends its colours to your Hue Bridge over your home network.</p>
          <p className="note">Launcher {__APP_VERSION__} · engine {status.version || 'unknown'}</p>
        </div>
        <Options labelledBy={ids.title} describedBy={ids.lead}>
          <Focusable focusId="diagnostics" autoFocusHere className="option" onClick={() => go('diagnostics')}>
            <span className="option-text">
              <span className="option-title">Diagnostics</span>
              <span className="option-desc">Connection, capture and messages from the engine.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
          <Focusable focusId="lights" className="option" onClick={() => go('lights')}>
            <span className="option-text">
              <span className="option-title">Lights and accessories</span>
              <span className="option-desc">Which light is which, and whether each one answers.</span>
            </span>
            {status.health && healthLine(status.health.lights)
              ? <span className={'chip ' + (status.health.lights.some((l) => l.link === 'lost') ? 'bad' : 'warn')}>Check</span>
              : <Icon name="chevron" className="chevron" />}
          </Focusable>
          <Focusable focusId="advanced" className="option" onClick={() => go('advanced')}>
            <span className="option-text">
              <span className="option-title">Advanced</span>
              <span className="option-desc">Lights, picture shape, hours and how the app looks.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
          <Focusable focusId="reset" className="option" onClick={() => go('reset')}>
            <span className="option-text">
              <span className="option-title">Reset pairing</span>
              <span className="option-desc">Forget the bridge and set up again.</span>
            </span>
            <Icon name="chevron" className="chevron" />
          </Focusable>
        </Options>
      </div>
      <Hints />
    </section>
  );
}
