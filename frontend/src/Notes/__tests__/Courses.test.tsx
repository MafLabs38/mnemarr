import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';

import { readerSession, renderWithProviders, stubApi } from '__tests__/render';
import Courses from 'Notes/Courses';
import type { Note, NoteEntry, NoteSource } from 'Notes/notes';

vi.mock('Notes/mermaid', () => ({ drawDiagram: () => Promise.resolve(''), MAX_DIAGRAM_CHARS: 20_000 }));

const S1 = '11111111-1111-4111-8111-111111111111';
const S2 = '22222222-2222-4222-8222-222222222222';

const entries: NoteEntry[] = [
  { sourceId: S1, sourceName: 'cours', path: 'devops/docker.md', title: 'Docker', topic: 'devops' },
  { sourceId: S1, sourceName: 'cours', path: 'devops/kubernetes.md', title: 'Kubernetes', topic: 'devops' },
  { sourceId: S2, sourceName: 'memoire', path: 'decisions/reseau.md', title: 'Choix du réseau', topic: 'decisions' },
];

const rights = { canWrite: false, reason: 'source-read-only', role: 'Admin' } as const;
const courseSource: NoteSource = { id: S1, name: 'cours', kind: 'Knowledge', mode: 'ReadOnly', rights };
const memorySource: NoteSource = { id: S2, name: 'memoire', kind: 'Memory', mode: 'ReadOnly', rights };

function noteWith(markdown: string, extra: Partial<Note> = {}): Note {
  return {
    sourceId: S1,
    sourceName: 'cours',
    path: 'devops/docker.md',
    title: 'Docker',
    markdown,
    rendered: markdown,
    tags: [],
    links: [],
    backlinks: [],
    backlinksTotal: 0,
    raw: markdown,
    version: 'v1',
    writable: false,
    sourceKind: 'Knowledge',
    sourceMode: 'ReadOnly',
    rights,
    cut: false,
    page: 0,
    pages: 1,
    ...extra,
  };
}

function server(note: Note, sources: NoteSource[] = [courseSource, memorySource]) {
  return stubApi((method, path) => {
    if (method === 'GET' && (path === '/notes' || path.startsWith('/notes?'))) {
      const shown = entries.filter((entry) => sources.some((source) => source.id === entry.sourceId));
      return { body: { notes: shown, total: shown.length, sources } };
    }
    if (method === 'GET' && path.startsWith(`/notes/${S1}/`)) {
      return { body: note };
    }
    if (method === 'GET' && path.startsWith('/search')) {
      return {
        body: [
          {
            sourceId: S1,
            sourceName: 'cours',
            path: 'devops/docker.md',
            topic: 'devops',
            title: 'Docker',
            heading: '',
            snippet: 'une image',
            score: 1,
            match: 'keywords',
          },
          {
            sourceId: S2,
            sourceName: 'memoire',
            path: 'decisions/reseau.md',
            topic: 'decisions',
            title: 'Choix du réseau',
            heading: '',
            snippet: 'une image',
            score: 1,
            match: 'keywords',
          },
        ],
      };
    }
    return undefined;
  });
}

const open = `/courses?source=${S1}&path=devops%2Fdocker.md`;

describe('Courses', () => {
  it('lists the course vaults only, and not the memory or what else holds notes', async () => {
    server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);

    const tree = await screen.findByRole('navigation', { name: 'Notes' });

    expect(await within(tree).findByRole('link', { name: /Kubernetes/ })).toBeInTheDocument();
    expect(within(tree).queryByText(/Choix du réseau/)).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Courses' })).toBeInTheDocument();
  });

  it('shows the outline beside the note, and its backlinks there, not under the text', async () => {
    server(
      noteWith('# Docker\n\n## Les images\n\ntext\n\n### Les couches\n\n```sh\n# not a heading\n```', {
        backlinks: [{ sourceId: S1, sourceName: 'cours', path: 'devops/kubernetes.md', title: 'Kubernetes' }],
        backlinksTotal: 1,
      }),
    );
    renderWithProviders(<Courses />, open, readerSession);

    const side = await screen.findByRole('complementary', { name: 'About the note' });

    const outline = within(side).getByRole('navigation', { name: 'On this page' });
    expect(
      within(outline)
        .getAllByRole('link')
        .map((link) => link.textContent),
    ).toEqual(['Docker', 'Les images', 'Les couches']);
    expect(within(outline).getByRole('link', { name: 'Les images' })).toHaveAttribute(
      'href',
      `/courses?source=${S1}&path=devops%2Fdocker.md#les-images`,
    );
    expect(within(side).getByRole('link', { name: 'Kubernetes' })).toHaveAttribute(
      'href',
      `/courses?source=${S1}&path=devops%2Fkubernetes.md`,
    );
    expect(screen.getAllByRole('region', { name: 'Backlinks' })).toHaveLength(1);
  });

  it('keeps the person in the courses when a note links to another note', async () => {
    server(
      noteWith('See [kubernetes](mnemarr-note:' + S1 + '/devops%2Fkubernetes.md)', {
        rendered: `See [kubernetes](mnemarr-note:${S1}/devops%2Fkubernetes.md)`,
      }),
    );
    renderWithProviders(<Courses />, open, readerSession);

    const body = await screen.findByText(/See/);

    expect(within(body).getByRole('link', { name: 'kubernetes' })).toHaveAttribute(
      'href',
      `/courses?source=${S1}&path=devops%2Fkubernetes.md`,
    );
  });

  it('keeps a search to the course vaults', async () => {
    server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    await user.type(await screen.findByRole('textbox', { name: 'Search the notes' }), 'image');
    await user.click(screen.getByRole('button', { name: 'Search' }));

    // The memory's note holds the same words: only the course's hit is kept.
    expect(await screen.findAllByText('une image')).toHaveLength(1);
    expect(screen.queryByText(/memoire · decisions/)).not.toBeInTheDocument();
  });

  it('folds the files away for a narrow screen, and opens them with a button', async () => {
    server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    const toggle = await screen.findByRole('button', { name: 'Show the files' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');

    await user.click(toggle);

    expect(screen.getByRole('button', { name: 'Hide the files' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('says that there is no course vault yet, and where to add one, when no source is of the knowledge kind', async () => {
    server(noteWith('# Docker'), [memorySource]);
    renderWithProviders(<Courses />, '/courses', readerSession);

    expect(await screen.findByText(/No course vault yet/)).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();
  });
});
