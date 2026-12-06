import { useNarrowerThan } from 'Helpers/Hooks/useMaxWidth';
import { createPersistedStore } from 'Helpers/Storage/persistedStore';

/** Under this width (a tablet held upright) the panels of a page are drawers over it, and the main menu starts folded. */
export const DRAWER_BELOW = 1000;

interface ShellState {
  /** Whether the person folded (true) or opened (false) the main menu by hand; null while they have not, and the width of the window decides. */
  menuFolded: boolean | null;
}

const store = createPersistedStore<ShellState>('mnemarr.shell', { menuFolded: null }, (saved) => ({
  menuFolded:
    typeof (saved as Partial<ShellState> | null)?.menuFolded === 'boolean' ? (saved as ShellState).menuFolded : null,
}));

/** Whether the main menu is folded away (it is a bar on a phone, which this does not change), and the way to fold it or open it. */
export function useMenuFolded(): { folded: boolean; toggle: () => void } {
  const { menuFolded } = store.use();
  const narrow = useNarrowerThan(DRAWER_BELOW);
  const folded = menuFolded ?? narrow;
  return { folded, toggle: () => store.set({ menuFolded: !folded }) };
}
