import type { Snapshot } from '../service/client';
import type { BridgeInfo, Status, TvDetails } from '../service/protocol';
import { BRIGHTNESS, COLOUR, DARK, FLASH, RESPONSE, SHAPE, STILL, TV_OFF, activeLabel, healthLine, nightLabel, sentence } from './labels';

// What Diagnostics says, kept apart from the screen so it can be tested.

export type Tone = '' | 'good' | 'warn' | 'bad';

/** The one line at the top: the state of sync, or the first problem in plain words. */
export function verdict(snapshot: Snapshot): { text: string; tone: Tone } {
  const s = snapshot.status;
  if (!s) return { text: 'No answer from the sync engine', tone: 'bad' };
  if (snapshot.connectionError) return { text: 'The sync engine stopped answering', tone: 'bad' };
  if (s.state === 'error') return { text: s.error ? firstSentence(s.error) : 'Sync cannot start', tone: 'bad' };
  if (s.setup.stage !== 'ready') return { text: 'Not set up yet', tone: '' };
  if (s.captureProblem === 'unavailable') return { text: 'This TV does not let the app read the picture', tone: 'bad' };
  if (!s.areaId) return { text: 'No entertainment area chosen', tone: 'warn' };
  const lights = s.health ? healthLine(s.health.lights) : '';
  if (lights) return { text: sentence(lights), tone: s.health!.lights.some((l) => l.link === 'lost') ? 'bad' : 'warn' };
  if (s.enabled && s.state === 'retrying') return { text: 'The bridge did not answer', tone: 'bad' };
  if (s.enabled && s.captureProblem) return { text: 'No picture from this source', tone: 'warn' };
  if (s.warning) return { text: firstSentence(s.warning), tone: 'warn' };
  if (!s.enabled) return { text: 'Sync is off', tone: '' };
  if (s.state === 'scheduled') return { text: s.syncStarts ? `Waiting for ${s.syncStarts}` : 'Waiting for the active hours', tone: '' };
  if (s.state === 'busy') return { text: 'Another app is using the lights', tone: 'warn' };
  if (s.state === 'resting') return { text: 'The picture is still, the lights are resting', tone: 'good' };
  if (s.state === 'streaming') return { text: 'Sync is streaming', tone: 'good' };
  return { text: 'Sync is on', tone: 'good' };
}

function firstSentence(text: string): string {
  const line = text.split('\n')[0]!.trim();
  const end = line.search(/[.!?](\s|$)/);
  return end > 0 ? line.slice(0, end) : line;
}

/** The settings that differ from a fresh install, as short "Name: value" parts. */
export function settingsInUse(s: Status): string[] {
  const parts: string[] = [];
  const add = (changed: boolean, name: string, value: string) => { if (changed) parts.push(`${name}: ${value}`); };
  add(s.colourMode !== 'average', 'Colour', COLOUR[s.colourMode].title);
  add(s.responseMode !== 'output-clocked', 'Response', RESPONSE[s.responseMode].title);
  add(s.brightness !== 'standard', 'Brightness', BRIGHTNESS[s.brightness].title);
  add(s.whenTvOff !== 'off', 'TV off', s.whenTvOff === 'scene' && s.tvOffSceneName ? s.tvOffSceneName : TV_OFF[s.whenTvOff].short);
  add(s.whenStill !== 'fire', 'Still picture', STILL[s.whenStill].short);
  add(s.pictureShape !== 'full', 'Picture shape', SHAPE[s.pictureShape].short);
  add(s.activeFrom !== '17:00', 'Active hours', activeLabel(s.activeFrom).short);
  add(s.nightFrom !== '18:00', 'Night comfort', nightLabel(s.nightFrom).short);
  add(s.darkScenes !== 'glow', 'Dark scenes', DARK[s.darkScenes].short);
  add(s.flashLimit !== 'on', 'Flash limit', FLASH[s.flashLimit].short);
  add(s.lightLimits.length > 0, 'Light limits', `${s.lightLimits.length} light${s.lightLimits.length === 1 ? '' : 's'}`);
  add(s.dimmerLevel !== 100, 'Dimmer level', `${s.dimmerLevel} %`);
  return parts;
}

/** "QE55Q60DAUXXU · 2024", or '' when the TV has not said. */
export function tvLine(tv: TvDetails | null): string {
  return tv ? [tv.model, tv.year ? String(tv.year) : ''].filter(Boolean).join(' · ') : '';
}

/** "Hue Bridge Pro (BSB003)". */
export function bridgeLine(bridge: BridgeInfo | undefined): string {
  if (!bridge) return '';
  if (bridge.product && bridge.model) return `${bridge.product} (${bridge.model})`;
  return bridge.product || bridge.model;
}

export const REPO = 'https://github.com/vinaybothra/light-flow-sync';

/**
 * A link that opens a new bug report with the setup filled in. Only models, versions and
 * counts: no light, area or TV names, ids or addresses, since the issue is public.
 */
export function reportUrl(s: Status, engine: number): string {
  // Short, so the QR code stays coarse enough to scan from the sofa: the photo carries the rest.
  const lights = s.health?.lights ?? [];
  const lost = lights.filter((l) => l.link === 'lost').length;
  const diagnostics = [
    s.enabled ? s.state : 'off',
    s.captureProblem ? 'capture ' + s.captureProblem : '',
    lights.length ? `${lights.length} lights` + (lost ? ` (${lost} lost)` : '') : '',
    s.latency ? `${s.latency.totalMs} ms` : '',
    engine ? `Chromium ${engine}` : '',
  ].filter(Boolean).join(', ');
  const fields: [string, string][] = [
    ['template', 'bug_report.yml'],
    ['tv', [s.tv?.model, s.tv?.year].filter(Boolean).join(' ')],
    ['tizen', s.tv?.tizen ?? ''],
    ['bridge', [s.health?.bridge.model, s.health?.bridge.software].filter(Boolean).join(' ')],
    ['version', s.version || __APP_VERSION__],
    ['diagnostics', diagnostics],
  ];
  return REPO + '/issues/new?' + fields.filter(([, v]) => v).map(([k, v]) => `${k}=${encodeURIComponent(v)}`).join('&');
}
