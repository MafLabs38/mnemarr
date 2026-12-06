import '@testing-library/jest-dom/vitest';

import { resetPersistedStores } from 'Helpers/Storage/persistedStore';

// PageContent puts its title in the browser tab, which is shared by every test of a file.
afterEach(() => {
  document.title = '';
});

// What a page keeps in the browser (the note read last, the chat) must not leak from one test to the next.
afterEach(() => {
  localStorage.clear();
  resetPersistedStores();
});
