// The launcher's own choices (theme, Reduce motion, the bridge drawing) live in local
// storage. Storage can be full, switched off or refuse access; then a choice lasts until
// the launcher closes, and nothing breaks.

export const STORAGE = {
  calm: 'light-flow-sync.reduce-motion',
  theme: 'light-flow-sync.theme',
  bridgeModel: 'light-flow-sync.bridge-model',
} as const;

export function readSetting(key: string): string | null {
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function writeSetting(key: string, value: string): void {
  try {
    window.localStorage.setItem(key, value);
  } catch {
    // Kept in memory only.
  }
}
