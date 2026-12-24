import type { ReactNode } from 'react';

/*
 * The launcher's icons, from Lucide 1.96.0 (https://lucide.dev), ISC license: see
 * licenses/Lucide-ISC.txt. Only the icons the launcher draws are here, copied as the
 * set drew them on its 24 unit grid, so nothing is loaded at run time. The comment on
 * each line is the icon's name in the set.
 *
 * To add one: copy the shapes from the set's SVG file, give it a name that says what it
 * means in this app, and it is ready for <Icon name="…" />.
 */
const ICONS = {
  // house
  room: <><path d="M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8" /><path d="M3 10a2 2 0 0 1 .709-1.528l7-6a2 2 0 0 1 2.582 0l7 6A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" /></>,
  // palette
  colour: <><path d="M12 22a1 1 0 0 1 0-20 10 9 0 0 1 10 9 5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z" /><circle cx="13.5" cy="6.5" r=".5" fill="currentColor" /><circle cx="17.5" cy="10.5" r=".5" fill="currentColor" /><circle cx="6.5" cy="12.5" r=".5" fill="currentColor" /><circle cx="8.5" cy="7.5" r=".5" fill="currentColor" /></>,
  // gauge
  response: <><path d="m12 14 4-4" /><path d="M3.34 19a10 10 0 1 1 17.32 0" /></>,
  // sun
  brightness: <><circle cx="12" cy="12" r="4" /><path d="M12 2v2" /><path d="M12 20v2" /><path d="m4.93 4.93 1.41 1.41" /><path d="m17.66 17.66 1.41 1.41" /><path d="M2 12h2" /><path d="M20 12h2" /><path d="m6.34 17.66-1.41 1.41" /><path d="m19.07 4.93-1.41 1.41" /></>,
  // circle-question-mark
  help: <><circle cx="12" cy="12" r="10" /><path d="M9 9.5a3 2.5 0 0 1 6 0c0 2-2 2-3 3.5" /><path d="M12 17h.01" /></>,
  // play
  play: <path d="M5 5a2 2 0 0 1 3.008-1.728l11.997 6.998a2 2 0 0 1 .003 3.458l-12 7A2 2 0 0 1 5 19z" />,
  // square
  stop: <rect width="18" height="18" x="3" y="3" rx="2" />,
  // check
  check: <path d="M20 6 9 17l-5-5" />,
  // chevron-right
  chevron: <path d="m9 18 6-6-6-6" />,
  // chevron-left
  left: <path d="m15 18-6-6 6-6" />,
  // chevron-up
  up: <path d="m18 15-6-6-6 6" />,
  // chevron-down
  down: <path d="m6 9 6 6 6-6" />,
  // undo-2: the Return key as the remote draws it
  back: <><path d="M9 14 4 9l5-5" /><path d="M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5 5.5 5.5 0 0 1-5.5 5.5H11" /></>,
  // refresh-cw
  cycle: <><path d="M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8" /><path d="M21 3v5h-5" /><path d="M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16" /><path d="M8 16H3v5" /></>,
};

export type IconName = keyof typeof ICONS;
/** s 24 px, m 30 px, l 34 px: the --icon-* tokens. */
export type IconSize = 's' | 'm' | 'l';

/**
 * One icon. Its size and line weight come from the --icon-* tokens and its colour from
 * the text around it. solid fills the shape, for the marks on the main buttons. Icons
 * sit next to words that say the same thing, so they are hidden from assistive technology.
 */
export function Icon({ name, size = 'm', solid = false, className = '' }: { name: IconName; size?: IconSize; solid?: boolean; className?: string }) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      className={'icon ' + size + (solid ? ' solid' : '') + (className ? ' ' + className : '')}
      aria-hidden
      focusable="false"
    >
      {ICONS[name]}
    </svg>
  );
}

const KEY_WORDS: Record<'left' | 'up' | 'down' | 'chevron', string> = { left: 'Left', up: 'Up', down: 'Down', chevron: 'Right' };

const words = (keys: Array<keyof typeof KEY_WORDS>) => keys.map((k, i) => (i ? KEY_WORDS[k].toLowerCase() : KEY_WORDS[k])).join(' and ');

/** Arrow keys of the remote, drawn as icons and spoken as words. */
export function Keys({ of, size = 's' }: { of: Array<keyof typeof KEY_WORDS>; size?: IconSize }): ReactNode {
  return (
    <span className="keys">
      {of.map((k) => <Icon key={k} name={k} size={size} />)}
      <span className="sr-only">{words(of)}</span>
    </span>
  );
}
