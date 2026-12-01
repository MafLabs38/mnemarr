import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';

import { readerSession, renderWithProviders, stubApi } from '__tests__/render';
import Notes from 'Notes/Notes';
import type { Note, NoteEntry, NoteSource } from 'Notes/notes';

const MEMORY = '11111111-1111-4111-8111-111111111111';
const TALKS = '22222222-2222-4222-8222-222222222222';
const rights = { canWrite: false, reason: 'source-read-only', role: 'Admin' } as const;

const sources: NoteSource[] = [
  { id: TALKS, name: 'conversations', kind: 'Conversations', mode: 'ReadOnly', rights },
  { id: MEMORY, name: 'memory', kind: 'Memory', mode: 'ReadOnly', rights },
];

const talk = (path: string, title: string): NoteEntry => ({
  sourceId: TALKS,
  sourceName: 'conversations',
  path,
  title,
  topic: '',
});

const entries: NoteEntry[] = [
  { sourceId: MEMORY, sourceName: 'memory', path: 'mnemarr/dictation.md', title: 'Dictation', topic: 'mnemarr' },
  talk('server-1/mnemarr/2026-11-01-a.md', 'First talk'),
  talk('server-1/mnemarr/2026-11-26-b.md', 'Last talk'),
  talk('server-1/portarr/2026-11-10-c.md', 'Portarr talk'),
  talk('laptop/games/2026-10-05-d.md', 'Games talk'),
];

function note(path: string, title: string): Note {
  return {
    sourceId: MEMORY,
    sourceName: 'memory',
    path,
    title,
    markdown: `# ${title}`,
    rendered: `# ${title}`,
    tags: [],
    links: [],
    backlinks: [],
    backlinksTotal: 0,
    raw: `# ${title}`,
    version: 'v1',
    writable: false,
    sourceKind: 'Memory',
    sourceMode: 'ReadOnly',
    rights,
    cut: false,
    page: 0,
    pages: 1,
  };
}

function server() {
  return stubApi((method, path) => {
    if (method === 'GET' && path === '/notes') {
      return { body: { notes: entries, total: entries.length, sources } };
    }
    if (method === 'GET' && path.startsWith(`/notes/${MEMORY}/`)) {
      return { body: note('mnemarr/dictation.md', 'Dictation') };
    }
    return undefined;
  });
}

describe('the conversations in the tree', () => {
  it('opens every machine from the start, with its workspaces under it, and keeps the conversations one click away', async () => {
    server();
    renderWithProviders(<Notes />, '/notes?source=x', readerSession);

    const talks = await screen.findByRole('listitem', { name: 'conversations' });
    expect(within(talks).getByRole('button', { name: /laptop/u })).toHaveAttribute('aria-expanded', 'true');
    expect(within(talks).getByRole('button', { name: /server-1/u })).toHaveAttribute('aria-expanded', 'true');
    expect(within(talks).getByRole('button', { name: /mnemarr 2/u })).toHaveAttribute('aria-expanded', 'false');
    expect(within(talks).queryByRole('link', { name: /talk/u })).not.toBeInTheDocument();
  });

  it('lists the conversations of a workspace newest first, with their day', async () => {
    server();
    renderWithProviders(<Notes />, '/notes?source=x', readerSession);
    const talks = await screen.findByRole('listitem', { name: 'conversations' });

    await userEvent.click(within(talks).getByRole('button', { name: /mnemarr 2/u }));

    expect(
      within(talks)
        .getAllByRole('link', { name: /talk/u })
        .map((link) => link.textContent?.replaceAll(/\s+/gu, ' ').trim()),
    ).toEqual(['Last talk 11-26', 'First talk 11-01']);
  });
});

describe('what the person opens and closes', () => {
  it('is kept for the next visit', async () => {
    server();
    const { unmount } = renderWithProviders(<Notes />, '/notes?source=x', readerSession);
    const talks = await screen.findByRole('listitem', { name: 'conversations' });
    await userEvent.click(within(talks).getByRole('button', { name: /mnemarr 2/u }));
    await userEvent.click(within(talks).getByRole('button', { name: /laptop/u }));
    unmount();

    renderWithProviders(<Notes />, '/notes?source=x', readerSession);

    const again = await screen.findByRole('listitem', { name: 'conversations' });
    expect(within(again).getByRole('button', { name: /mnemarr 2/u })).toHaveAttribute('aria-expanded', 'true');
    expect(within(again).getByRole('button', { name: /laptop/u })).toHaveAttribute('aria-expanded', 'false');
  });

  it('gives way to a note that is opened: the folders on its way open again, even when they were closed by hand', async () => {
    server();
    const { unmount } = renderWithProviders(<Notes />, '/notes?source=x', readerSession);
    const talks = await screen.findByRole('listitem', { name: 'conversations' });
    await userEvent.click(within(talks).getByRole('button', { name: /server-1/u }));
    expect(within(talks).getByRole('button', { name: /server-1/u })).toHaveAttribute('aria-expanded', 'false');
    unmount();

    renderWithProviders(<Notes />, `/notes?source=${TALKS}&path=server-1%2Fportarr%2F2026-11-10-c.md`, readerSession);

    const again = await screen.findByRole('listitem', { name: 'conversations' });
    expect(within(again).getByRole('button', { name: /server-1/u })).toHaveAttribute('aria-expanded', 'true');
    expect(within(again).getByRole('link', { name: /Portarr talk/u })).toHaveAttribute('aria-current', 'page');
  });
});

describe('coming back to the notes', () => {
  it('opens the page on the note read last, when it is still there', async () => {
    server();
    const { unmount } = renderWithProviders(
      <Notes />,
      `/notes?source=${MEMORY}&path=mnemarr%2Fdictation.md`,
      readerSession,
    );
    expect(await screen.findByRole('heading', { level: 1, name: 'Dictation' })).toBeInTheDocument();
    unmount();

    renderWithProviders(<Notes />, '/notes', readerSession);

    expect(await screen.findByRole('heading', { level: 1, name: 'Dictation' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Dictation' })).toHaveAttribute('aria-current', 'page');
  });

  it('stays on the tree after a note was removed, with what the removal said, even when the note read last is still listed', async () => {
    localStorage.setItem('mnemarr.notes.last', `/notes?source=${MEMORY}&path=mnemarr%2Fdictation.md`);
    server();
    renderWithProviders(
      <Notes />,
      { pathname: '/notes', state: { outcome: { git: { pushed: false, error: 'sync-failed' } } } },
      readerSession,
    );

    // The tree is there, so a redirect to the note read last would have been decided by now.
    expect(await screen.findByRole('listitem', { name: 'memory' })).toBeInTheDocument();
    await expect(screen.findByRole('heading', { level: 1, name: 'Dictation' }, { timeout: 300 })).rejects.toThrow();
    expect(screen.getByText(/Saved and committed, but not pushed yet/u)).toBeInTheDocument();
    expect(screen.getByText('Choose a note in the list.')).toBeInTheDocument();
  });

  it('opens on the tree alone when the note read last went away', async () => {
    localStorage.setItem('mnemarr.notes.last', `/notes?source=${MEMORY}&path=gone.md`);
    server();
    renderWithProviders(<Notes />, '/notes', readerSession);

    expect(await screen.findByRole('listitem', { name: 'memory' })).toBeInTheDocument();
    expect(screen.getByText('Choose a note in the list.')).toBeInTheDocument();
  });
});
