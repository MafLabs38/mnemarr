import { useState } from 'react';

import { DRAWER_BELOW, useMenuFolded } from 'Components/Page/shellStore';
import { useNarrowerThan } from 'Helpers/Hooks/useMaxWidth';
import { createPersistedStore } from 'Helpers/Storage/persistedStore';

export type Pane = 'files' | 'outline';

/** How wide each panel may be, and how wide it starts. */
export const PANE_WIDTHS: Record<Pane, { min: number; max: number; byDefault: number }> = {
  files: { min: 200, max: 520, byDefault: 300 },
  outline: { min: 180, max: 420, byDefault: 240 },
};

/** The least room the text of a note is given when the panels choose for themselves which of them open, and what the page and the menu take. */
const NOTE_LEAST = 560;
const PAGE_PADDING = 48;
const MENU_WIDTH = 220;

interface LayoutState {
  /** Whether the person opened (true) or closed (false) the panel by hand, on a screen where they sit beside the note; null while they have not. */
  files: boolean | null;
  outline: boolean | null;
  filesWidth: number;
  outlineWidth: number;
}

const clamp = (pane: Pane, width: number) =>
  Math.round(Math.min(PANE_WIDTHS[pane].max, Math.max(PANE_WIDTHS[pane].min, width)));

const flag = (value: unknown) => (typeof value === 'boolean' ? value : null);
const size = (pane: Pane, value: unknown) =>
  typeof value === 'number' ? clamp(pane, value) : PANE_WIDTHS[pane].byDefault;

const store = createPersistedStore<LayoutState>(
  'mnemarr.courses.layout',
  { files: null, outline: null, filesWidth: PANE_WIDTHS.files.byDefault, outlineWidth: PANE_WIDTHS.outline.byDefault },
  (saved) => {
    const state = (saved ?? {}) as Partial<Record<keyof LayoutState, unknown>>;
    return {
      files: flag(state.files),
      outline: flag(state.outline),
      filesWidth: size('files', state.filesWidth),
      outlineWidth: size('outline', state.outlineWidth),
    };
  },
);

/**
 * Which panels start open when the person has not chosen, on a screen where they sit beside the note: the files first, then the outline, as long as the note
 * keeps at least `NOTE_LEAST` pixels. A tablet held across has room for the files; a wide screen for both.
 */
export function defaultPanes(
  windowWidth: number,
  menuFolded: boolean,
  widths: { files: number; outline: number },
): Record<Pane, boolean> {
  const room = windowWidth - PAGE_PADDING - (menuFolded ? 0 : MENU_WIDTH);
  const files = room - widths.files >= NOTE_LEAST;
  return { files, outline: files && room - widths.files - widths.outline >= NOTE_LEAST };
}

/**
 * The panels of the courses' reader: which are open, how wide, and what a person does to them. Beside the note (a wide screen) a choice is kept on this browser;
 * on a narrow screen (a tablet held upright) a panel is a drawer over the note, opens for one note at a time and is never kept open.
 */
export function useCourseLayout(noteKey: string) {
  const saved = store.use();
  const drawers = useNarrowerThan(DRAWER_BELOW);
  const { folded } = useMenuFolded();
  const [drawer, setDrawer] = useState<{ pane: Pane; noteKey: string } | null>(null);
  const defaults = defaultPanes(globalThis.innerWidth, folded, {
    files: saved.filesWidth,
    outline: saved.outlineWidth,
  });
  const docked: Record<Pane, boolean> = {
    files: saved.files ?? defaults.files,
    outline: saved.outline ?? defaults.outline,
  };
  const drawerOpen = drawer?.noteKey === noteKey ? drawer.pane : null;

  return {
    drawers,
    open: drawers ? { files: drawerOpen === 'files', outline: drawerOpen === 'outline' } : docked,
    width: { files: saved.filesWidth, outline: saved.outlineWidth },
    toggle(pane: Pane) {
      if (drawers) {
        setDrawer(drawerOpen === pane ? null : { pane, noteKey });
      } else {
        store.set({ [pane]: !docked[pane] });
      }
    },
    close: () => setDrawer(null),
    resize: (pane: Pane, width: number) =>
      store.set(pane === 'files' ? { filesWidth: clamp(pane, width) } : { outlineWidth: clamp(pane, width) }),
    resetWidth: (pane: Pane) =>
      store.set(
        pane === 'files'
          ? { filesWidth: PANE_WIDTHS.files.byDefault }
          : { outlineWidth: PANE_WIDTHS.outline.byDefault },
      ),
  };
}
