import { useSyncExternalStore } from 'react';

/** Whether the window is narrower than `pixels` now, and again whenever it crosses that width (a tablet turned over). False where the browser cannot say. */
export function useNarrowerThan(pixels: number): boolean {
  const query = `(width < ${pixels}px)`;
  return useSyncExternalStore(
    (notify) => {
      const media = globalThis.matchMedia?.(query);
      media?.addEventListener('change', notify);
      return () => media?.removeEventListener('change', notify);
    },
    () => globalThis.matchMedia?.(query).matches ?? false,
  );
}
