// An IPv4 address entered with a remote: four numbers, each changed with Up and Down or
// typed with the number keys.

export type Octets = [number, number, number, number];

export function parseIpv4(text: string): Octets | null {
  const parts = text.trim().split('.');
  if (parts.length !== 4 || !parts.every((p) => /^\d{1,3}$/.test(p))) return null;
  const [a, b, c, d] = parts.map(Number) as Octets;
  return [a, b, c, d].every((n) => n <= 255) ? [a, b, c, d] : null;
}

export const formatIpv4 = (octets: readonly number[]) => octets.join('.');

/** An address a bridge can have: four numbers from 0 to 255, starting 1 to 223 but not
 *  127, so not "this network", loopback, multicast or reserved. */
export function isValidIpv4(octets: readonly number[]): boolean {
  const [first] = octets;
  return octets.length === 4 && octets.every((n) => Number.isInteger(n) && n >= 0 && n <= 255)
    && first !== undefined && first >= 1 && first <= 223 && first !== 127;
}

/** Up and Down: one more or one less, wrapping round from 255 to 0. */
export const stepOctet = (value: number, delta: number) => (((value + delta) % 256) + 256) % 256;

/**
 * A number key pressed in a field. `typed` is how many digits were typed into it since it
 * took the focus. A digit adds to them while the number stays at most 255, else starts it
 * again. `full` says no further digit could fit, so the focus moves on: after three
 * digits, after one that leaves no room (26 to 99), or after a first 0.
 */
export function typeDigit(value: number, typed: number, digit: number): { value: number; typed: number; full: boolean } {
  const added = value * 10 + digit;
  const next = typed > 0 && typed < 3 && added <= 255 ? { value: added, typed: typed + 1 } : { value: digit, typed: 1 };
  // A first 0 is the whole number: addresses are written without leading zeros.
  return { ...next, full: next.typed === 3 || next.value * 10 > 255 || next.value === 0 };
}
