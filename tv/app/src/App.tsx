import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { focusDefault, focused, moveFocus, type Direction } from './focus/spatial';
import { KEY, exitApp } from './platform';
import { useService, type ServiceClient } from './service/client';
import { BackTo } from './design/components';
import { Home } from './screens/Home';
import { Setup } from './screens/Setup';
import { BrightnessPicker, ColourPicker, ResponsePicker, RoomPicker, ScenePicker, StillPicker, TvOffPicker } from './screens/Pickers';
import { Lights } from './screens/Lights';
import { Boot, Diagnostics, Help, ResetConfirm } from './screens/Help';
import { ActivePicker, Advanced, DarkPicker, FlashPicker, LightLimitPicker, LightLimits, NightPicker, ShapePicker } from './screens/Advanced';
import { reportContext } from './dev/report';
import { PatternScreen } from './dev/Pattern';

export type Route = 'home' | 'room' | 'colour' | 'response' | 'brightness' | 'tvoff' | 'scene' | 'still' | 'lights' | 'help' | 'diagnostics' | 'reset'
  | 'advanced' | 'limits' | 'limit' | 'shape' | 'dark' | 'flash' | 'active' | 'night' | 'pattern';

// The Back hint names the screen Back returns to.
const BACK_TO: Partial<Record<Route, string>> = {
  home: 'Home', help: 'Help', advanced: 'Advanced', diagnostics: 'Diagnostics', limits: 'Light list', lights: 'Lights',
};

const ARROWS: Record<number, Direction> = { [KEY.left]: 'left', [KEY.right]: 'right', [KEY.up]: 'up', [KEY.down]: 'down' };
const CALM_KEY = 'light-flow-sync.reduce-motion';
const THEME_KEY = 'light-flow-sync.theme';

export type Theme = 'auto' | 'light' | 'dark';
const THEMES: Theme[] = ['auto', 'light', 'dark'];
// A TV does not tell a web app whether it prefers light or dark, so Auto goes by the clock.
const isDay = () => ((h) => h >= 7 && h < 19)(new Date().getHours());

export function App({ client }: { client: ServiceClient }) {
  const snapshot = useService(client);
  const status = snapshot.status;
  const [stack, setStack] = useState<Route[]>(['home']);
  const [calm, setCalmState] = useState(() => window.localStorage.getItem(CALM_KEY) === '1');
  const [asleep, setAsleep] = useState(document.hidden);
  const [theme, setThemeState] = useState<Theme>(() => ((t) => (THEMES.includes(t) ? t : 'auto'))(window.localStorage.getItem(THEME_KEY) as Theme));
  const [day, setDay] = useState(isDay);
  const root = useRef<HTMLDivElement>(null);
  const remembered = useRef<Record<string, string>>({});
  // The light whose limits the 'limit' screen edits.
  const [limitIndex, setLimitIndex] = useState(0);

  const inSetup = !!status && status.setup.stage !== 'ready';
  const route = stack[stack.length - 1];
  const view = !status ? (snapshot.connection === 'lost' ? 'lost' : 'boot') : inSetup ? 'setup-' + status.setup.stage + (status.setup.busy ? '-busy' : '') : route;

  const setCalm = useCallback((value: boolean) => {
    window.localStorage.setItem(CALM_KEY, value ? '1' : '0');
    setCalmState(value);
  }, []);

  const setTheme = useCallback((value: Theme) => {
    window.localStorage.setItem(THEME_KEY, value);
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
      client.start(); // Still here: a desktop browser, or the TV refused to close.
    });
  }, [client]);

  const go = useCallback((next: Route) => {
    const active = root.current && focused(root.current);
    setStack((s) => {
      if (active?.dataset.focusId) remembered.current[s[s.length - 1]] = active.dataset.focusId;
      return [...s, next];
    });
  }, []);

  const back = useCallback(() => {
    if (inSetup && status && (status.setup.busy || snapshot.setupPending)) client.cancelSetup();
    else if (inSetup && status?.setup.stage === 'button') client.setupAction('discover'); // back to the list of bridges
    else if (!status || inSetup || stack.length === 1) leave();
    else setStack((s) => s.slice(0, -1));
  }, [client, inSetup, leave, snapshot.setupPending, stack.length, status]);

  // Home and Help show how the lights are doing; read it fresh when they open.
  useEffect(() => {
    if (!inSetup && (route === 'home' || route === 'help')) client.command({ health_refresh: 'true' });
  }, [client, inSetup, route]);

  // A reset drops back to setup; start from Home again afterwards.
  useEffect(() => {
    if (inSetup) setStack(['home']);
  }, [inSetup]);

  useEffect(() => {
    const onVisibility = () => setAsleep(document.hidden);
    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, []);

  // Each screen starts on its marked control, or where the user left it.
  useLayoutEffect(() => {
    if (root.current) focusDefault(root.current, remembered.current[view]);
  }, [view]);
  // Never leave the remote without a focused control.
  useEffect(() => {
    const node = root.current;
    if (node && !focused(node)) focusDefault(node, remembered.current[view]);
  });

  const backRef = useRef(back);
  backRef.current = back;
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const node = root.current;
      if (!node) return;
      const direction = ARROWS[e.keyCode];
      if (direction) moveFocus(node, direction);
      else if (e.keyCode === KEY.ok) {
        const active = focused(node);
        if (active) active.click();
        else focusDefault(node);
      } else if (e.keyCode === KEY.back || e.keyCode === KEY.escape) backRef.current();
      else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  reportContext(() => ({
    view,
    focus: ((el) => el?.dataset.focusId || el?.textContent?.slice(0, 30) || '')(root.current && focused(root.current)),
    state: status?.state,
    stage: status?.setup.stage,
    connection: snapshot.connection,
    connectionError: snapshot.connectionError,
    engine: status && [status.enabled, status.sending, status.colourMode, status.responseMode, status.brightness, status.whenTvOff, status.whenStill].join(' '),
    advanced: status && [status.pictureShape, status.activeFrom, status.nightFrom, status.darkScenes, status.flashLimit,
      JSON.stringify(status.lightLimits), 'sunset=' + status.sunsetKnown, 'shape=' + status.shapeDetected, 'starts=' + status.syncStarts,
      'night=' + status.nightActive].join(' '),
    lightColours: status?.lightColours.join(','),
    appearance: theme + ' calm=' + (window.localStorage.getItem(CALM_KEY) ?? 'unset') + ' stored=' + (window.localStorage.getItem(THEME_KEY) ?? 'unset'),
    latency: status?.latency,
    health: status?.health ? status.health.lights.map((l) => l.link).join(',') : '',
    stats: status?.stats,
    startup: status?.startup,
    warning: status?.warning,
    error: status?.error,
    captureProblem: status?.captureProblem,
  }));


  return (
    <BackTo.Provider value={BACK_TO[stack[stack.length - 2]] || 'Back'}>
    <div ref={root} className={'stage' + (calm ? ' calm' : '') + (asleep ? ' asleep' : '')} style={{ position: 'absolute', inset: 0 }}>
      <div className="ambient" aria-hidden />
      {!status ? (
        <Boot key={view} lost={snapshot.connection === 'lost'} error={snapshot.connectionError} leave={leave} />
      ) : inSetup ? (
        <Setup key={'setup-' + status.setup.stage} status={status} client={client} pending={snapshot.setupPending} />
      ) : route === 'home' ? (
        <Home key="home" status={status} client={client} go={go} leave={leave} />
      ) : route === 'room' ? (
        <RoomPicker key="room" status={status} client={client} back={back} />
      ) : route === 'colour' ? (
        <ColourPicker key="colour" status={status} client={client} back={back} />
      ) : route === 'response' ? (
        <ResponsePicker key="response" status={status} client={client} back={back} />
      ) : route === 'brightness' ? (
        <BrightnessPicker key="brightness" status={status} client={client} back={back} />
      ) : route === 'tvoff' ? (
        <TvOffPicker key="tvoff" status={status} client={client} back={back} chooseScene={() => go('scene')} />
      ) : route === 'scene' ? (
        <ScenePicker key="scene" status={status} client={client} done={() => setStack((s) => s.slice(0, -2))} />
      ) : route === 'still' ? (
        <StillPicker key="still" status={status} client={client} back={back} />
      ) : route === 'lights' ? (
        <Lights key="lights" status={status} client={client} />
      ) : route === 'help' ? (
        <Help key="help" status={status} go={go} />
      ) : route === 'advanced' ? (
        <Advanced key="advanced" status={status} go={go} calm={calm} setCalm={setCalm} theme={theme} setTheme={setTheme} />
      ) : route === 'limits' ? (
        <LightLimits key="limits" status={status} client={client} open={(i) => { setLimitIndex(i); go('limit'); }} />
      ) : route === 'limit' ? (
        <LightLimitPicker key={'limit-' + limitIndex} status={status} client={client} index={limitIndex} />
      ) : route === 'shape' ? (
        <ShapePicker key="shape" status={status} client={client} back={back} />
      ) : route === 'dark' ? (
        <DarkPicker key="dark" status={status} client={client} back={back} />
      ) : route === 'flash' ? (
        <FlashPicker key="flash" status={status} client={client} back={back} />
      ) : route === 'active' ? (
        <ActivePicker key="active" status={status} client={client} back={back} />
      ) : route === 'night' ? (
        <NightPicker key="night" status={status} client={client} back={back} />
      ) : route === 'pattern' && import.meta.env.VITE_REPORT_URL ? (
        <PatternScreen key="pattern" client={client} />
      ) : route === 'diagnostics' ? (
        <Diagnostics key="diagnostics" snapshot={snapshot} go={go} />
      ) : (
        <ResetConfirm key="reset" client={client} back={back} done={() => setStack(['home'])} />
      )}
    </div>
    </BackTo.Provider>
  );
}
