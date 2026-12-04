import { createContext, useContext, useEffect, useLayoutEffect, useRef } from 'react';

// What a screen can ask of the app around it.

/** Says a message to assistive technology, politely, in the app's live region. */
export const Announce = createContext<(message: string) => void>(() => undefined);

/** Announces busy, progress and failure messages as they change. */
export function useAnnounce(message: string) {
  const announce = useContext(Announce);
  useEffect(() => {
    if (message) announce(message);
  }, [announce, message]);
}

/** Lets a screen take Back for itself, for a step inside it. */
export const BackOverride = createContext<(handler: (() => void) | null) => void>(() => undefined);

/** While active, Back runs the handler instead of the app's own Back. */
export function useBackOverride(handler: () => void, active = true) {
  const register = useContext(BackOverride);
  const latest = useRef(handler);
  useLayoutEffect(() => {
    latest.current = handler;
  });
  useEffect(() => {
    if (!active) return;
    register(() => latest.current());
    return () => register(null);
  }, [register, active]);
}
