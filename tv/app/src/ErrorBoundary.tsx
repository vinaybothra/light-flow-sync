import { Component, useEffect, useLayoutEffect, useRef, type ReactNode } from 'react';
import { Focusable, Hints } from './design/components';
import { focusDefault } from './focus/spatial';
import { KEY } from './platform';

/** If a screen fails, the launcher says so and can still be closed with the remote. */
export class ErrorBoundary extends Component<{ children: ReactNode; onClose: () => void }, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  componentDidCatch(error: unknown) {
    console.error(error);
  }

  render() {
    return this.state.failed ? <Failed onClose={this.props.onClose} /> : this.props.children;
  }
}

function Failed({ onClose }: { onClose: () => void }) {
  const root = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    if (root.current) focusDefault(root.current);
  }, []);
  // The app's own key handling went with the screen that failed: OK and Back both close.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.repeat || ![KEY.ok, KEY.back, KEY.escape].some((k) => k === e.keyCode)) return;
      e.preventDefault();
      onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);
  return (
    <div ref={root} className="stage" style={{ position: 'absolute', inset: 0 }}>
      <div className="ambient" aria-hidden />
      <section className="screen" role="alert">
        <div className="centre">
          <div className="eyebrow bad">Something went wrong</div>
          <h2>The launcher hit a problem.</h2>
          <p className="lead">Close it and open Light Flow Sync again. Your lights go back to the picture, and your settings are kept.</p>
          <Focusable focusId="close" autoFocusHere className="btn quiet" onClick={onClose}>Close</Focusable>
        </div>
        <Hints back="Close" />
      </section>
    </div>
  );
}

/** A release build opened anywhere but on a TV: there is no service to talk to. */
export function NotOnTv() {
  return (
    <div className="stage" style={{ position: 'absolute', inset: 0 }}>
      <div className="ambient" aria-hidden />
      <section className="screen" role="alert">
        <div className="centre">
          <div className="eyebrow bad">Not on a TV</div>
          <h2>Light Flow Sync runs on a Samsung TV.</h2>
          <p className="lead">This build talks only to the sync service installed with it on the TV. To try the launcher in a browser, build the demo with npm run build:demo.</p>
        </div>
      </section>
    </div>
  );
}
