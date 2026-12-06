import { createRoot } from 'react-dom/client';
import { App } from './App';
import { ErrorBoundary, NotOnTv } from './ErrorBoundary';
import { exitApp, onTv } from './platform';
import { ServiceClient } from './service/client';
import { MockTransport, scenarioFrom } from './service/mock';
import { TizenTransport, type Transport } from './service/transport';
import { startReport } from './dev/report';
import { NO_FLEX_GAP, supportsFlexGap } from './design/flexGap';
import './design/tokens.css';
import './design/app.css';

// On a TV the launcher talks to the service in its own package. The development server
// and the demo build (npm run build:demo) run anywhere else against the mock, whose state
// is picked with ?state= (SCENARIOS in service/mock.ts lists them). The release build
// (npm run build) has no mock at all: these constants are false there, so the mock is
// left out of the bundle, and off a TV it says it needs one.
const DEMO = import.meta.env.DEV || import.meta.env.MODE === 'demo';

function transport(): Transport | null {
  if (onTv) return new TizenTransport();
  if (DEMO) return new MockTransport(scenarioFrom(window.location.search), window.location.search);
  return null;
}

// Older TVs ignore gap in flex layouts: the stylesheet then spaces with margins.
if (!supportsFlexGap()) document.documentElement.classList.add(NO_FLEX_GAP);

// The canvas is 1920×1080. A TV shows it 1:1; a desktop window scales it to fit.
const fit = () => document.documentElement.style.setProperty('--fit', String(Math.min(window.innerWidth / 1920, window.innerHeight / 1080)));
fit();
window.addEventListener('resize', fit);

const root = createRoot(document.getElementById('root')!);
const link = transport();
if (!link) root.render(<NotOnTv />);
else {
  const client = new ServiceClient(link);
  const close = () => {
    void client.release().then(() => {
      exitApp();
      client.resumeIfShown();
    });
  };
  startReport(client);
  client.start();
  root.render(
    <ErrorBoundary onClose={close}>
      <App client={client} />
    </ErrorBoundary>,
  );
}
