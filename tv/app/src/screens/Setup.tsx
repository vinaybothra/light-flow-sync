import { Fragment, useEffect, useLayoutEffect, useRef, useState, type ReactNode, type Ref } from 'react';
import { BridgeScene, bridgeModel } from '../design/BridgeScene';
import { Focusable, Hints, Icon, Keys, Logo, Options, RoomMap, useScreenIds } from '../design/components';
import { focusDefault, focused } from '../focus/spatial';
import { KEY, registerNumberKeys } from '../platform';
import type { ServiceClient } from '../service/client';
import type { Status } from '../service/protocol';
import { STORAGE, readSetting, writeSetting } from '../storage';
import { formatIpv4, isValidIpv4, parseIpv4, stepOctet, typeDigit, type Octets } from './address';
import { areaLine } from './labels';
import { useAnnounce, useBackOverride } from './context';

// One step per screen: find the bridge, press its button, choose the entertainment area.

const STEPS = ['Bridge', 'Link', 'Area'];

/** Ends a flash when the area step closes, whichever way it closes. */
function StopFindingOnLeave({ client }: { client: ServiceClient }) {
  useEffect(() => () => client.find('stop'), [client]);
  return null;
}

function Frame({ step, children, back, ids, screenRef }: {
  step: number; children: ReactNode; back: string; ids: { title: string; lead: string }; screenRef?: Ref<HTMLElement>;
}) {
  return (
    <section ref={screenRef} className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <header className="topbar">
        <div className="brand"><Logo /><span>Light Flow Sync</span></div>
        <div className="steps" aria-label={`Step ${step + 1} of ${STEPS.length}: ${STEPS[step]}`}>
          {STEPS.map((name, i) => (
            <div key={name} className="step-wrap" aria-hidden>
              {i > 0 && <i className="step-line" />}
              <div className={'step ' + (i < step ? 'done' : i === step ? 'now' : '')}>
                <span className="step-num">{i < step ? <Icon name="check" size="s" /> : i + 1}</span><span>{name}</span>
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
  const ids = useScreenIds();
  const setup = status.setup;
  const busy = setup.busy || pending;
  const [manual, setManual] = useState(false);
  // The model of the bridge last chosen, so the right one is drawn after a restart too.
  const [storedModel] = useState(() => readSetting(STORAGE.bridgeModel) || '');
  const message = setup.message ? <p className="note warn">{setup.message}</p> : null;
  const chosen = setup.bridges.find((b) => b.ip === setup.bridgeIp) ?? (setup.bridges.length === 1 ? setup.bridges[0] : undefined);
  const model = bridgeModel(chosen?.model || (setup.stage === 'button' ? storedModel : ''));
  // The address screen says what it is doing itself.
  useAnnounce(manual && setup.stage === 'bridges' ? '' : setup.message || (busy ? 'Working. Please wait.' : ''));
  // Opening and closing the address screen happens inside this step, so place the focus
  // here: on its first number, and back on "Enter its IP address" when it closes.
  const wasManual = useRef(manual);
  useLayoutEffect(() => {
    if (wasManual.current === manual) return;
    wasManual.current = manual;
    focusDefault(document, manual ? undefined : 'manual');
  }, [manual]);

  if (setup.stage === 'bridges' && manual)
    return <BridgeAddress status={status} client={client} busy={busy} close={() => setManual(false)} ids={ids} />;

  if (setup.stage === 'welcome')
    return (
      <Frame step={0} back={busy ? 'Cancel' : 'Close'} ids={ids}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">Welcome</div>
            <h2 id={ids.title}>Let's find your Hue Bridge.</h2>
            <p className="lead" id={ids.lead}>The TV and the bridge need to be on the same network. Everything stays inside your home.</p>
            {message}
            <div className="actions">
              <Focusable focusId="find" autoFocusHere className="btn primary" onClick={() => client.setupAction('discover')} aria-disabled={busy}>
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
      <Frame step={0} back={busy ? 'Stop searching' : 'Close'} ids={ids}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Searching' : 'Bridge'}</div>
            <h2 id={ids.title}>{busy ? 'Looking on your network…' : setup.bridges.length ? 'Choose your bridge.' : 'No bridge found.'}</h2>
            <p className="lead" id={ids.lead}>{busy ? 'This takes a few seconds.' : setup.bridges.length ? 'Most homes have one.'
              : 'Check that the bridge is on and connected, then search again or enter its address.'}</p>
            {message}
          </div>
          <Options labelledBy={ids.title} describedBy={ids.lead}>
            {setup.bridges.map((b, i) => (
              <Focusable key={b.id} focusId={b.id} autoFocusHere={i === 0} className="option" aria-disabled={busy}
                onClick={() => { writeSetting(STORAGE.bridgeModel, b.model); client.setupAction('choose', b.id); }}>
                <span className="option-text">
                  <span className="option-title">{b.name}</span>
                  <span className="option-desc">{b.ip}</span>
                </span>
                <Icon name="chevron" className="chevron" />
              </Focusable>
            ))}
            <Focusable focusId="again" autoFocusHere={!setup.bridges.length} className="option" onClick={() => client.setupAction('discover')} aria-disabled={busy}>
              <span className="option-text"><span className="option-title">Search again</span></span>
            </Focusable>
            <Focusable focusId="manual" className="option" onClick={() => setManual(true)} aria-disabled={busy}>
              <span className="option-text">
                <span className="option-title">Enter its IP address</span>
                <span className="option-desc">When the search does not find it.</span>
              </span>
              <Icon name="chevron" className="chevron" />
            </Focusable>
          </Options>
        </div>
      </Frame>
    );

  if (setup.stage === 'button')
    return (
      <Frame step={1} back={busy ? 'Cancel' : 'Bridges'} ids={ids}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Waiting for the button' : 'Link'}</div>
            <h2 id={ids.title}>{busy ? 'Press the button on your bridge now.' : 'Get ready to press the bridge button.'}</h2>
            <p className="lead" id={ids.lead}>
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
      <Frame step={2} back={busy ? 'Cancel' : 'Close'} ids={ids}>
        <div className="split">
          <div className="split-text">
            <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Loading' : 'Entertainment area'}</div>
            <h2 id={ids.title}>{busy && !setup.areas.length ? 'Reading your entertainment areas…' : setup.areas.length ? 'Which lights follow this TV?' : 'No entertainment area yet.'}</h2>
            <p className="lead" id={ids.lead}>
              {setup.areas.length ? 'Pick the entertainment area around this TV. Its lights flash as you move to it. You can change it later.' : 'Create an entertainment area in the Hue app on your phone, then refresh.'}
            </p>
            {message}
          </div>
          <StopFindingOnLeave client={client} />
          <Options labelledBy={ids.title} describedBy={ids.lead}>
            {setup.areas.map((a, i) => (
              <Focusable key={a.id} focusId={a.id} autoFocusHere={i === 0} className="option" onClick={() => client.setupAction('area', a.id)} aria-disabled={busy}
                onRemoteFocus={() => client.find('area:' + a.id)}>
                <span className="option-map"><RoomMap area={a} small /></span>
                <span className="option-text">
                  <span className="option-title">{a.name}</span>
                  <span className="option-desc">{areaLine(a)}</span>
                </span>
                <Icon name="chevron" className="chevron" />
              </Focusable>
            ))}
            <Focusable focusId="refresh" autoFocusHere={!setup.areas.length} className="option" onClick={() => client.setupAction('areas')} aria-disabled={busy}
              onRemoteFocus={() => client.find('stop')}>
              <span className="option-text"><span className="option-title">Refresh areas</span></span>
            </Focusable>
          </Options>
        </div>
      </Frame>
    );

  if (setup.stage === 'reset_failed')
    return (
      <Frame step={0} back={busy ? 'Cancel' : 'Close'} ids={ids}>
        <div className="centre">
          <div className="eyebrow bad">Reset did not finish</div>
          <h2 id={ids.title}>The old pairing is still being released.</h2>
          <p className="lead" id={ids.lead}>{setup.message || 'Wait a moment and try again.'}</p>
          <Focusable focusId="retry" autoFocusHere className="btn primary" onClick={() => client.setupAction('reset')} aria-disabled={busy}>Try again</Focusable>
        </div>
      </Frame>
    );

  return (
    <Frame step={0} back="Close" ids={ids}>
      <div className="centre">
        <div className="eyebrow"><i className="spinner" />Resetting</div>
        <h2 id={ids.title}>Forgetting the bridge…</h2>
        <p className="lead" id={ids.lead}>Your lights go back to how they were.</p>
      </div>
    </Frame>
  );
}

const DIGIT = (keyCode: number) => (keyCode >= 48 && keyCode <= 57 ? keyCode - 48 : keyCode >= 96 && keyCode <= 105 ? keyCode - 96 : -1);

/**
 * The bridge's address, for when the search does not find it. Four numbers: Up and Down
 * change the one in focus, Left and Right move between them, the number keys type, and OK
 * moves on to the next and finally to Connect.
 */
function BridgeAddress({ status, client, busy, close, ids }: {
  status: Status; client: ServiceClient; busy: boolean; close: () => void; ids: { title: string; lead: string };
}) {
  const setup = status.setup;
  const [octets, setOctets] = useState<Octets>(() => parseIpv4(setup.bridgeIp) ?? parseIpv4(setup.bridges[0]?.ip ?? '') ?? [192, 168, 1, 2]);
  const screen = useRef<HTMLElement>(null);
  const current = useRef(octets);
  const typed = useRef({ field: -1, count: 0 });
  const valid = isValidIpv4(octets);
  useAnnounce(busy ? 'Looking for the bridge at ' + formatIpv4(octets) : !valid ? "That isn't an address a bridge can have." : '');
  useBackOverride(() => (busy ? client.cancelSetup() : close()));

  const focusField = (field: number) => {
    if (screen.current) focusDefault(screen.current, field < 4 ? 'ip-' + field : 'connect');
  };

  useEffect(() => {
    registerNumberKeys();
    const onKey = (e: KeyboardEvent) => {
      const node = screen.current && focused(screen.current);
      const field = Number(node?.dataset.field ?? -1);
      if (field < 0 || busy) return;
      const delta = e.keyCode === KEY.up ? 1 : e.keyCode === KEY.down ? -1 : 0;
      const digit = DIGIT(e.keyCode);
      if (!delta && digit < 0) return;
      e.preventDefault();
      e.stopImmediatePropagation();
      const next = [...current.current] as Octets;
      const value = next[field] ?? 0;
      let full = false;
      if (delta) {
        next[field] = stepOctet(value, delta);
        typed.current = { field, count: 0 };
      } else {
        const result = typeDigit(value, typed.current.field === field ? typed.current.count : 0, digit);
        next[field] = result.value;
        typed.current = { field, count: result.typed };
        full = result.full;
      }
      current.current = next;
      setOctets(next);
      if (full) focusField(field + 1);
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [busy]);

  const connect = () => {
    if (valid) client.setupAction('manual', formatIpv4(octets));
  };

  return (
    <Frame step={0} back={busy ? 'Cancel' : 'Bridges'} ids={ids} screenRef={screen}>
      <div className="split">
        <div className="split-text">
          <div className="eyebrow">{busy && <i className="spinner" />}{busy ? 'Connecting' : 'Bridge address'}</div>
          <h2 id={ids.title}>{busy ? 'Looking for your bridge…' : "Enter your bridge's IP address."}</h2>
          <p className="lead" id={ids.lead}>The Hue app shows it in the bridge's settings. <Keys of={['up', 'down']} size="m" /> change a number, <Keys of={['left', 'chevron']} size="m" /> move between them, and the number keys type.</p>
          {!busy && setup.message ? <p className="note warn">{setup.message}</p> : null}
        </div>
        <div className="ip-entry">
          <div className="ip-fields" role="group" aria-label="IP address">
            {octets.map((n, i) => (
              <Fragment key={i}>
                {i > 0 && <span className="ip-dot" aria-hidden>.</span>}
                <Focusable focusId={'ip-' + i} data-field={i} autoFocusHere={!busy && i === 0} className="segment ip-field"
                  aria-label={`Number ${i + 1} of 4: ${n}`} aria-disabled={busy}
                  onRemoteFocus={() => (typed.current = { field: i, count: 0 })} onClick={() => focusField(i + 1)}>
                  <Icon name="up" size="s" className="ip-caret up" />{n}<Icon name="down" size="s" className="ip-caret down" />
                </Focusable>
              </Fragment>
            ))}
          </div>
          <p className={'note' + (valid ? '' : ' warn')}>{valid ? 'OK moves to the next number, then to Connect.' : "That isn't an address a bridge can have."}</p>
          <div className="actions">
            <Focusable focusId="connect" autoFocusHere={busy} className="btn primary" aria-disabled={busy || !valid} onClick={connect}>
              {busy && <i className="spinner" />}{busy ? 'Connecting…' : 'Connect'}
            </Focusable>
          </div>
        </div>
      </div>
    </Frame>
  );
}
