import { useState } from 'react';
import { Focusable, Hints, useScreenIds } from '../design/components';
import type { ServiceClient } from '../service/client';
import { useAnnounce } from './context';

/** Asks before forgetting the bridge. Stays, with a spinner, until the service takes the
 *  reset; then setup opens by itself. */
export function ResetConfirm({ client, back, pending }: { client: ServiceClient; back: () => void; pending: boolean }) {
  const ids = useScreenIds();
  const [asked, setAsked] = useState(false);
  const busy = asked && pending;
  useAnnounce(busy ? 'Resetting. Forgetting the bridge.' : '');
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="centre">
        <div className="eyebrow warn">{busy && <i className="spinner" />}{busy ? 'Resetting' : 'Reset pairing'}</div>
        <h2 id={ids.title}>Forget this bridge?</h2>
        <p className="lead" id={ids.lead}>This TV forgets the bridge and its room, and sync stops. Your lights, scenes and the Hue app are not changed.</p>
        <div className="actions">
          <Focusable focusId="keep" autoFocusHere className="btn primary" aria-disabled={busy} onClick={back}>Keep pairing</Focusable>
          <Focusable focusId="reset" className="btn danger" aria-disabled={busy} onClick={() => {
            client.setupAction('reset');
            setAsked(true);
          }}>
            {busy && <i className="spinner" />}{busy ? 'Resetting…' : 'Reset'}
          </Focusable>
        </div>
      </div>
      <Hints back="Keep pairing" />
    </section>
  );
}
