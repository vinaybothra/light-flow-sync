// The few things that differ between a TV and a desktop browser.

/** The Tizen web API, or undefined anywhere but on a TV. */
export function tizenApi(): TizenApi | undefined {
  return typeof tizen !== 'undefined' && tizen && tizen.application ? tizen : undefined;
}

export const onTv = !!tizenApi();

export const KEY = { left: 37, up: 38, right: 39, down: 40, ok: 13, back: 10009, escape: 27 } as const;

export function packageId(): string {
  return tizenApi()?.application.getCurrentApplication().appInfo.packageId ?? 'desktop';
}

export function exitApp(): void {
  try {
    tizenApi()?.application.getCurrentApplication().exit();
  } catch {
    // Nothing useful to do: the user can still leave with the Home key.
  }
}

/** Asks the TV to pass the remote's number keys to the launcher. Without the input
 *  device privilege, or off a TV, it does nothing and the arrows still work. */
export function registerNumberKeys(): void {
  const input = tizenApi()?.tvinputdevice;
  if (!input) return;
  for (let digit = 0; digit <= 9; digit++) {
    try {
      input.registerKey(String(digit));
    } catch {
      return;
    }
  }
}

/** Chromium major version, or 0. The TV's user agent has no "Chrome/" token. */
export function engineVersion(): number {
  const ua = navigator.userAgent;
  const match = /Chrom(?:e|ium)\/(\d+)/.exec(ua) || /\s(\d{2,3})\.\d+\.\d+\.\d+\//.exec(ua);
  return match ? Number(match[1]) : 0;
}

/** RFC 4122 version 4, without relying on a secure context. */
export function uuid(): string {
  const b = new Uint8Array(16);
  crypto.getRandomValues(b);
  b[6] = (b[6]! & 0x0f) | 0x40;
  b[8] = (b[8]! & 0x3f) | 0x80;
  const h = Array.from(b, (v) => v.toString(16).padStart(2, '0'));
  return `${h.slice(0, 4).join('')}-${h.slice(4, 6).join('')}-${h.slice(6, 8).join('')}-${h.slice(8, 10).join('')}-${h.slice(10).join('')}`;
}
