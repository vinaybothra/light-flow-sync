import { useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { FOCUS_EVENT, focusDefault, focused, moveFocus, type Direction } from './focus/spatial';
import { KEY, exitApp } from './platform';
import { useService, type ServiceClient, type Snapshot } from './service/client';
import type { Status } from './service/protocol';
import { STORAGE, readSetting, writeSetting } from './storage';
import { BackTo } from './design/components';
import { Announce, BackOverride } from './screens/context';
import { Home } from './screens/Home';
import { Setup } from './screens/Setup';
import { BrightnessPicker, ColourPicker, ResponsePicker, RoomPicker, ScenePicker, StillPicker, TvOffPicker } from './screens/Pickers';
import { Lights } from './screens/Lights';
import { Help } from './screens/Help';
import { Boot } from './screens/Boot';
import { Diagnostics, Messages } from './screens/Diagnostics';
import { ResetConfirm } from './screens/ResetConfirm';
import { ActivePicker, Advanced, DarkPicker, FlashPicker, LightLimitPicker, LightLimits, NightPicker, ShapePicker } from './screens/Advanced';
import { reportContext } from './dev/report';
import { PatternScreen } from './dev/Pattern';

export type Route = 'home' | 'room' | 'colour' | 'response' | 'brightness' | 'tvoff' | 'scene' | 'still' | 'lights' | 'help' | 'diagnostics'
  | 'messages' | 'reset' | 'advanced' | 'limits' | 'limit' | 'shape' | 'dark' | 'flash' | 'active' | 'night' | 'pattern';

// The Back hint names the screen Back returns to: the one under the screen on show.
const BACK_TO: Partial<Record<Route, string>> = {
  home: 'Home', help: 'Help', advanced: 'Advanced', diagnostics: 'Diagnostics', limits: 'Light list',
};

const ARROWS: Record<number, Direction> = { [KEY.left]: 'left', [KEY.right]: 'right', [KEY.up]: 'up', [KEY.down]: 'down' };

export type Theme = 'auto' | 'light' | 'dark';
const THEMES: Theme[] = ['auto', 'light', 'dark'];
const storedTheme = (): Theme => THEMES.find((t) => t === readSetting(STORAGE.theme)) ?? 'auto';
// A TV does not tell a web app whether it prefers light or dark, so Auto goes by the clock.
const isDay = () => ((h) => h >= 7 && h < 19)(new Date().getHours());

/** What every screen may need; each takes its own part. */
interface Ctx {
  status: Status;
  snapshot: Snapshot;
  client: ServiceClient;
  go: (r: Route) => void;
  back: () => void;
  pop: (screens: number) => void;
  leave: () => void;
  calm: boolean;
  setCalm: (v: boolean) => void;
  theme: Theme;
  setTheme: (t: Theme) => void;
  limitIndex: number;
  openLimit: (index: number) => void;
}

// One entry per screen. A route without an entry here (or an unknown one) shows Home.
const SCREENS: Partial<Record<Route, (c: Ctx) => ReactNode>> = {
  home: (c) => <Home key="home" status={c.status} client={c.client} go={c.go} leave={c.leave} />,
  room: (c) => <RoomPicker key="room" status={c.status} client={c.client} back={c.back} />,
  colour: (c) => <ColourPicker key="colour" status={c.status} client={c.client} back={c.back} />,
  response: (c) => <ResponsePicker key="response" status={c.status} client={c.client} back={c.back} />,
  brightness: (c) => <BrightnessPicker key="brightness" status={c.status} client={c.client} back={c.back} />,
  tvoff: (c) => <TvOffPicker key="tvoff" status={c.status} client={c.client} back={c.back} chooseScene={() => c.go('scene')} />,
  scene: (c) => <ScenePicker key="scene" status={c.status} client={c.client} done={() => c.pop(2)} />,
  still: (c) => <StillPicker key="still" status={c.status} client={c.client} back={c.back} />,
  lights: (c) => <Lights key="lights" status={c.status} client={c.client} />,
  help: (c) => <Help key="help" status={c.status} go={c.go} />,
  advanced: (c) => <Advanced key="advanced" status={c.status} go={c.go} calm={c.calm} setCalm={c.setCalm} theme={c.theme} setTheme={c.setTheme} />,
  limits: (c) => <LightLimits key="limits" status={c.status} client={c.client} open={c.openLimit} />,
  limit: (c) => <LightLimitPicker key={'limit-' + c.limitIndex} status={c.status} client={c.client} index={c.limitIndex} />,
  shape: (c) => <ShapePicker key="shape" status={c.status} client={c.client} back={c.back} />,
  dark: (c) => <DarkPicker key="dark" status={c.status} client={c.client} back={c.back} />,
  flash: (c) => <FlashPicker key="flash" status={c.status} client={c.client} back={c.back} />,
  active: (c) => <ActivePicker key="active" status={c.status} client={c.client} back={c.back} />,
  night: (c) => <NightPicker key="night" status={c.status} client={c.client} back={c.back} />,
  diagnostics: (c) => <Diagnostics key="diagnostics" snapshot={c.snapshot} go={c.go} />,
  messages: (c) => <Messages key="messages" snapshot={c.snapshot} />,
  reset: (c) => <ResetConfirm key="reset" client={c.client} back={c.back} pending={c.snapshot.setupPending} />,
  // Development builds only: test pictures for checking the lights from a desk.
  ...(import.meta.env.VITE_REPORT_URL ? { pattern: (c: Ctx) => <PatternScreen key="pattern" client={c.client} /> } : {}),
};

/** The screen for a route; each entry keys its own screen, so changing screens starts afresh. */
function Screen({ route, ctx }: { route: Route; ctx: Ctx }) {
  return (SCREENS[route] ?? SCREENS.home)?.(ctx) ?? null;
}

export function App({ client }: { client: ServiceClient }) {
  const snapshot = useService(client);
  const status = snapshot.status;
  const [stack, setStack] = useState<Route[]>(['home']);
  const [calm, setCalmState] = useState(() => readSetting(STORAGE.calm) === '1');
  const [asleep, setAsleep] = useState(document.hidden);
  const [theme, setThemeState] = useState<Theme>(storedTheme);
  const [day, setDay] = useState(isDay);
  const [announcement, setAnnouncement] = useState('');
  const root = useRef<HTMLDivElement>(null);
  /** The last focused control of each screen, so focus can come back to it. */
  const remembered = useRef<Partial<Record<Route, string>>>({});
  const override = useRef<(() => void) | null>(null);
  // The light whose limits the 'limit' screen edits.
  const [limitIndex, setLimitIndex] = useState(0);

  // Lost after first contact: what is on screen may be stale and nothing can be delivered.
  const offline = snapshot.connection === 'lost';
  const inSetup = !!status && status.setup.stage !== 'ready';
  const route = stack[stack.length - 1] ?? 'home';
  const under = stack[stack.length - 2];
  const view = !status || offline ? (offline ? 'lost' : 'boot') : inSetup ? 'setup-' + status.setup.stage + (status.setup.busy ? '-busy' : '') : route;
  /** The screen whose focus is remembered; setup and the boot screens start fresh. */
  const memory: Route | null = !status || offline || inSetup ? null : route;

  const setCalm = useCallback((value: boolean) => {
    writeSetting(STORAGE.calm, value ? '1' : '0');
    setCalmState(value);
  }, []);

  const setTheme = useCallback((value: Theme) => {
    writeSetting(STORAGE.theme, value);
    setThemeState(value);
  }, []);
  useEffect(() => {
    const id = window.setInterval(() => setDay(isDay()), 60000);
    return () => window.clearInterval(id);
  }, []);
  const light = theme === 'light' || (theme === 'auto' && day);
  useEffect(() => {
    document.documentElement.classList.toggle('theme-light', light);
  }, [light]);

  const leave = useCallback(() => {
    void client.release().then(() => {
      exitApp();
      client.resumeIfShown(); // A desktop browser, or a TV that refused to close.
    });
  }, [client]);

  const go = useCallback((next: Route) => {
    delete remembered.current[next];
    setStack((s) => [...s, next]);
  }, []);

  const pop = useCallback((screens: number) => {
    setStack((s) => {
      s.slice(-screens).forEach((r) => delete remembered.current[r]);
      return s.length > screens ? s.slice(0, -screens) : ['home'];
    });
  }, []);

  const back = useCallback(() => {
    if (override.current) override.current();
    else if (!status || offline) leave();
    else if (inSetup) {
      const setup = status.setup;
      if (setup.stage === 'resetting') leave(); // A reset cannot be stopped; it finishes in the service.
      else if (setup.busy || snapshot.setupPending) client.cancelSetup();
      else if (setup.stage === 'button') client.setupAction('discover'); // back to the list of bridges
      else leave();
    } else if (stack.length === 1) leave();
    else pop(1);
  }, [client, inSetup, leave, offline, pop, snapshot.setupPending, stack.length, status]);

  const openLimit = useCallback((index: number) => {
    setLimitIndex(index);
    go('limit');
  }, [go]);

  // Home and Help show how the lights are doing; read it fresh when they open.
  useEffect(() => {
    if (!inSetup && (route === 'home' || route === 'help')) client.command({ health_refresh: 'true' });
  }, [client, inSetup, route]);

  // A reset drops back to setup; start from Home again afterwards.
  const [wasInSetup, setWasInSetup] = useState(inSetup);
  if (inSetup !== wasInSetup) {
    setWasInSetup(inSetup);
    if (inSetup) setStack(['home']);
  }

  useEffect(() => {
    const onVisibility = () => setAsleep(document.hidden);
    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, []);

  // Remember every focus move, so a control that is redrawn gets the focus back.
  const memoryRef = useRef(memory);
  useLayoutEffect(() => {
    memoryRef.current = memory;
  });
  useLayoutEffect(() => {
    const node = root.current;
    if (!node) return;
    const onFocus = (e: Event) => {
      const id = (e.target as HTMLElement).dataset.focusId;
      if (id && memoryRef.current) remembered.current[memoryRef.current] = id;
    };
    node.addEventListener(FOCUS_EVENT, onFocus);
    return () => node.removeEventListener(FOCUS_EVENT, onFocus);
  }, []);

  // Each screen starts on its marked control, or where the user left it.
  useLayoutEffect(() => {
    if (root.current) focusDefault(root.current, memory ? remembered.current[memory] : undefined);
  }, [view, memory]);
  // Never leave the remote without a focused control.
  useEffect(() => {
    const node = root.current;
    if (node && !focused(node)) focusDefault(node, memory ? remembered.current[memory] : undefined);
  });

  const backRef = useRef(back);
  useLayoutEffect(() => {
    backRef.current = back;
  });
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const node = root.current;
      if (!node) return;
      client.poke();
      const direction = ARROWS[e.keyCode];
      if (direction) moveFocus(node, direction);
      else if (e.keyCode === KEY.ok) {
        // A held OK repeats; only the first press acts, so it cannot also press what comes next.
        if (!e.repeat) {
          const active = focused(node);
          if (active) active.click();
          else focusDefault(node);
        }
      } else if (e.keyCode === KEY.back || e.keyCode === KEY.escape) {
        if (!e.repeat) backRef.current();
      } else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [client]);

  const registerBack = useCallback((handler: (() => void) | null) => {
    override.current = handler;
  }, []);

  useEffect(() => reportContext(() => ({
    view,
    focus: ((el) => el?.dataset.focusId || el?.textContent?.slice(0, 30) || '')(root.current && focused(root.current)),
    state: status?.state,
    stage: status?.setup.stage,
    connection: snapshot.connection,
    connectionError: snapshot.connectionError,
    engine: status && [status.enabled, status.sending, status.colourMode, status.responseMode, status.brightness, status.whenTvOff, status.whenStill].join(' '),
    advanced: status && [status.pictureShape, status.activeFrom, status.nightFrom, status.darkScenes, status.flashLimit,
      JSON.stringify(status.lightLimits), 'sunset=' + status.sunsetKnown, 'shape=' + status.shapeDetected, 'starts=' + status.syncStarts,
      'night=' + status.nightActive, 'dimmer=' + status.dimmerLevel + ' ' + (status.switches ?? []).map((d) => (d.on ? 'on' : 'off')).join(',')].join(' '),
    lightColours: status?.lightColours.join(','),
    appearance: theme + ' calm=' + (readSetting(STORAGE.calm) ?? 'unset') + ' stored=' + (readSetting(STORAGE.theme) ?? 'unset'),
    latency: status?.latency,
    health: status?.health ? status.health.lights.map((l) => l.link).join(',') : '',
    stats: status?.stats,
    startup: status?.startup,
    warning: status?.warning,
    error: status?.error,
    captureProblem: status?.captureProblem,
    tv: status?.tv,
    bridge: status?.health?.bridge,
  })));

  const screen = !status || offline
    ? <Boot key={view} lost={offline} error={snapshot.connectionError} leave={leave} />
    : inSetup
      ? <Setup key={'setup-' + status.setup.stage} status={status} client={client} pending={snapshot.setupPending} />
      : <Screen route={route} ctx={{ status, snapshot, client, go, back, pop, leave, calm, setCalm, theme, setTheme, limitIndex, openLimit }} />;

  return (
    <Announce.Provider value={setAnnouncement}>
    <BackOverride.Provider value={registerBack}>
    <BackTo.Provider value={(under && BACK_TO[under]) || 'Back'}>
      <div ref={root} className={'stage' + (calm ? ' calm' : '') + (asleep ? ' asleep' : '')} style={{ position: 'absolute', inset: 0 }}>
        <div className="ambient" aria-hidden />
        {screen}
        <div className="sr-only" aria-live="polite">{announcement}</div>
      </div>
    </BackTo.Provider>
    </BackOverride.Provider>
    </Announce.Provider>
  );
}
