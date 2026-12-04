import { useEffect, type ReactNode } from 'react';
import { BridgeScene, bridgeModel } from '../design/BridgeScene';
import { Focusable, Hints, Icon, Logo, RoomMap } from '../design/components';
import type { ServiceClient } from '../service/client';
import type { Status } from '../service/protocol';
import { areaLine } from './labels';

// One step per screen: find the bridge, press its button, choose the entertainment area.

const STEPS = ['Bridge', 'Link', 'Area'];

// The model of the bridge last chosen, so the right one is drawn after a restart too.
const MODEL_KEY = 'light-flow-sync.bridge-model';

/** Ends a flash when the area step closes, whichever way it closes. */
function StopFindingOnLeave({ client }: { client: ServiceClient }) {
  useEffect(() => () => client.find('stop'), [client]);
  return null;
}

function Frame({ step, children, back }: { step: number; children: ReactNode; back: string }) {
  return (
    <section className="screen">
      <header className="topbar">
        <div className="brand"><Logo />Light Flow Sync</div>
        <div className="steps">
          {STEPS.map((name, i) => (
            <div key={name} style={{ display: 'flex', alignItems: 'center', gap: 16 }}>
              {i > 0 && <i className="step-line" />}
              <div className={'step ' + (i < step ? 'done' : i === step ? 'now' : '')}>
                <span>{i < step ? '✓' : i + 1}</span>{name}
              </div>
            </div>
          ))}
        </div>
      </header>
      {children}
      <Hints back={back} />
    </section>
  );
}

export function Setup({ status, client, pending }: { status: Status; client: ServiceClient; pending: boolean }) {
  const setup = status.setup;
  const busy = setup.busy || pending;
  const message = setup.message ? <p className="note warn">{setup.message}</p> : null;
  const chosen = setup.bridges.find((b) => b.ip === setup.bridgeIp) ?? (setup.bridges.length === 1 ? setup.bridges[0] : undefined);
  const model = bridgeModel(chosen?.model || (setup.stage === 'button' ? window.localStorage.getItem(MODEL_KEY) || '' : ''));

  if (setup.stage === 'welcome')
    return (
      <Frame step={0} back="Close">
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">Welcome</div>
            <h2>Let's find your Hue Bridge.</h2>
            <p className="lead">The TV and the bridge need to be on the same network. Everything stays inside your home.</p>
            {message}
            <div className="actions">
              <Focusable autoFocusHere className="btn primary" onClick={() => client.setupAction('discover')} disabled={busy}>
                {busy && <i className="spinner" />}Find my bridge
              </Focusable>
            </div>
          </div>
          <BridgeScene phase="idle" model={model} />
        </div>
      </Frame>
    );

  if (setup.stage === 'bridges')
    return (
      <Frame step={0} back={busy ? 'Stop searching' : 'Close'}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Searching' : 'Bridge'}</div>
            <h2>{busy ? 'Looking on your network…' : setup.bridges.length ? 'Choose your bridge.' : 'No bridge found.'}</h2>
            <p className="lead">{busy ? 'This takes a few seconds.' : setup.bridges.length ? 'Most homes have one.' : 'Check that the bridge is on and connected, then search again.'}</p>
            {message}
          </div>
          <div className="options">
            {setup.bridges.map((b, i) => (
              <Focusable key={b.id} focusId={b.id} autoFocusHere={i === 0} className="option" onClick={() => { window.localStorage.setItem(MODEL_KEY, b.model); client.setupAction('choose', b.id); }} disabled={busy}>
                <span className="option-text">
                  <span className="option-title">{b.name}</span>
                  <span className="option-desc" style={{ display: 'block' }}>{b.ip}</span>
                </span>
                <Icon name="chevron" className="chevron" />
              </Focusable>
            ))}
            <Focusable focusId="again" autoFocusHere={!setup.bridges.length} className="option" onClick={() => client.setupAction('discover')} disabled={busy}>
              <span className="option-text"><span className="option-title">Search again</span></span>
            </Focusable>
          </div>
        </div>
      </Frame>
    );

  if (setup.stage === 'button')
    return (
      <Frame step={1} back={busy ? 'Cancel' : 'Bridges'}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Waiting for the button' : 'Link'}</div>
            <h2>{busy ? 'Press the button on your bridge now.' : 'Get ready to press the bridge button.'}</h2>
            <p className="lead">
              {busy ? 'The round button on top of the Hue Bridge. This screen moves on by itself.' : 'Stand near the bridge, choose Pair, then press its round button.'}
            </p>
            {setup.bridgeIp && <p className="note">Bridge at {setup.bridgeIp}</p>}
            {message}
            <div className="actions">
              {busy ? (
                <Focusable autoFocusHere focusId="cancel" className="btn quiet" onClick={() => client.cancelSetup()}>Cancel</Focusable>
              ) : (
                <>
                  <Focusable autoFocusHere focusId="pair" className="btn primary" onClick={() => client.setupAction('pair')}>Pair</Focusable>
                  <Focusable focusId="other" className="btn quiet" onClick={() => client.setupAction('discover')}>Use another bridge</Focusable>
                </>
              )}
            </div>
          </div>
          <BridgeScene phase={busy ? 'waiting' : 'ready'} model={model} />
        </div>
      </Frame>
    );

  if (setup.stage === 'areas')
    return (
      <Frame step={2} back="Close">
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Loading' : 'Entertainment area'}</div>
            <h2>{busy && !setup.areas.length ? 'Reading your entertainment areas…' : setup.areas.length ? 'Which lights follow this TV?' : 'No entertainment area yet.'}</h2>
            <p className="lead">
              {setup.areas.length ? 'Pick the entertainment area around this TV. Its lights flash as you move to it. You can change it later.' : 'Create an entertainment area in the Hue app on your phone, then refresh.'}
            </p>
            {message}
          </div>
          <StopFindingOnLeave client={client} />
          <div className="options">
            {setup.areas.map((a, i) => (
              <Focusable key={a.id} focusId={a.id} autoFocusHere={i === 0} className="option" onClick={() => client.setupAction('area', a.id)} disabled={busy}
                onRemoteFocus={() => client.find('area:' + a.id)}>
                <span className="option-map"><RoomMap area={a} small /></span>
                <span className="option-text">
                  <span className="option-title">{a.name}</span>
                  <span className="option-desc" style={{ display: 'block' }}>{areaLine(a)}</span>
                </span>
                <Icon name="chevron" className="chevron" />
              </Focusable>
            ))}
            <Focusable focusId="refresh" autoFocusHere={!setup.areas.length} className="option" onClick={() => client.setupAction('areas')} disabled={busy}
              onRemoteFocus={() => client.find('stop')}>
              <span className="option-text"><span className="option-title">Refresh areas</span></span>
            </Focusable>
          </div>
        </div>
      </Frame>
    );

  if (setup.stage === 'reset_failed')
    return (
      <Frame step={0} back="Close">
        <div className="centre">
          <div className="eyebrow bad">Reset did not finish</div>
          <h2>The old pairing is still being released.</h2>
          <p className="lead">{setup.message || 'Wait a moment and try again.'}</p>
          <Focusable autoFocusHere className="btn primary" onClick={() => client.setupAction('reset')} disabled={busy}>Try again</Focusable>
        </div>
      </Frame>
    );

  return (
    <Frame step={0} back="Close">
      <div className="centre">
        <div className="eyebrow"><i className="spinner" />Resetting</div>
        <h2>Forgetting the bridge…</h2>
        <p className="lead">Your lights go back to how they were.</p>
      </div>
    </Frame>
  );
}
