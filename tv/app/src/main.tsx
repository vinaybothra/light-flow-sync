import { createRoot } from 'react-dom/client';
import { App } from './App';
import { onTv } from './platform';
import { ServiceClient } from './service/client';
import { MockTransport, SCENARIOS, type Scenario } from './service/mock';
import { TizenTransport } from './service/transport';
import { startReport } from './dev/report';
import './design/tokens.css';
import './design/app.css';

// On a TV the launcher talks to the service in its own package. Anywhere else it runs
// against the mock: ?state=setup|idle|syncing|error|busy-area|resting|lost-light|no-picture|no-service
const wanted = new URLSearchParams(window.location.search).get('state') as Scenario | null;
const scenario: Scenario = wanted && SCENARIOS.includes(wanted) ? wanted : 'idle';
const client = new ServiceClient(onTv ? new TizenTransport() : new MockTransport(scenario));

// The canvas is 1920×1080. A TV shows it 1:1; a desktop window scales it to fit.
const fit = () => document.documentElement.style.setProperty('--fit', String(Math.min(window.innerWidth / 1920, window.innerHeight / 1080)));
fit();
window.addEventListener('resize', fit);

startReport(client);
client.start();
createRoot(document.getElementById('root')!).render(<App client={client} />);
