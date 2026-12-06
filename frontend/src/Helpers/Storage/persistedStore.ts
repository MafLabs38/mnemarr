import { useSyncExternalStore } from 'react';

const resets: Array<() => void> = [];

/** Forgets what every persisted store holds and goes back to its defaults: for the tests, which share the modules. */
export function resetPersistedStores() {
  resets.forEach((reset) => reset());
}

/**
 * A setting of the screen (which panel is open, how wide) kept on this browser, read defensively: a private window, a full or blocked storage, or an old
 * shape all give the defaults. `parse` turns what was kept (anything) into a whole, valid state.
 */
export function createPersistedStore<T extends object>(key: string, defaults: T, parse: (saved: unknown) => T) {
  const listeners = new Set<() => void>();
  let state = load();

  function load(): T {
    try {
      const saved = localStorage.getItem(key);
      return saved === null ? defaults : parse(JSON.parse(saved));
    } catch {
      return defaults;
    }
  }

  function notify() {
    listeners.forEach((listener) => listener());
  }

  function subscribe(listener: () => void) {
    listeners.add(listener);
    return () => listeners.delete(listener);
  }

  resets.push(() => {
    state = defaults;
    notify();
  });

  return {
    use: (): T => useSyncExternalStore(subscribe, () => state),
    get: (): T => state,
    set(change: Partial<T>) {
      state = { ...state, ...change };
      try {
        localStorage.setItem(key, JSON.stringify(state));
      } catch {
        // Kept for this tab only: the screen works the same.
      }
      notify();
    },
  };
}
