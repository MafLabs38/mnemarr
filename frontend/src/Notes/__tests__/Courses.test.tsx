import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useLocation } from 'react-router-dom';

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
      // The server leaves out the sources it is told to (`notSource`), as the real one does.
      const left = new URLSearchParams(path.split('?')[1] ?? '').getAll('notSource');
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
        ].filter((hit) => !left.includes(hit.sourceId)),
      };
    }
    return undefined;
  });
}

const open = `/courses?source=${S1}&path=devops%2Fdocker.md`;

/** The window of the test: its width decides which panels start open, and whether they are drawers (`narrow`). */
function windowOf(width: number, narrow = false) {
  Object.defineProperty(globalThis, 'innerWidth', { configurable: true, value: width });
  globalThis.matchMedia = ((query: string) => ({
    matches: narrow && query.includes('width <'),
    media: query,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  })) as unknown as typeof globalThis.matchMedia;
}

afterEach(() => {
  Object.defineProperty(globalThis, 'innerWidth', { configurable: true, value: 1024 });
  // @ts-expect-error -- jsdom has none: put it back as it was
  delete globalThis.matchMedia;
});

describe('Courses', () => {
  beforeEach(() => {
    windowOf(1600);
    // jsdom does not capture a pointer: the real drag is tried in the browser, by the end-to-end test.
    Element.prototype.setPointerCapture = () => undefined;
  });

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

    const outline = await within(side).findByRole('navigation', { name: 'On this page' });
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

  it('keeps a search to the course vaults, by telling the server which sources to leave out', async () => {
    const fetchMock = server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    await user.type(await screen.findByRole('textbox', { name: 'Search the notes' }), 'image');
    await user.click(screen.getByRole('button', { name: 'Search' }));

    // The memory's note holds the same words: the server is asked to leave its source out, so that it does not take the place of a course.
    expect(await screen.findAllByText('une image')).toHaveLength(1);
    expect(screen.queryByText(/memoire · decisions/)).not.toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes(`notSource=${S2}`))).toBe(true);
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes(`notSource=${S1}`))).toBe(false);
  });

  describe('the note read last', () => {
    function Where() {
      const location = useLocation();
      return <output aria-label="where">{`${location.pathname}${location.search}`}</output>;
    }
    const reopened = `/courses?source=${S1}&path=devops%2Fkubernetes.md`;

    it('reopens the course read last when the page is opened bare', async () => {
      localStorage.setItem('mnemarr.courses.last', reopened);
      server(noteWith('# Docker'));
      renderWithProviders(
        <>
          <Courses />
          <Where />
        </>,
        '/courses',
        readerSession,
      );

      await waitFor(() => expect(screen.getByLabelText('where')).toHaveTextContent(reopened));
    });

    it('does not open a note of the memory that the notes reader saved, nor one outside the course vaults', async () => {
      localStorage.setItem('mnemarr.courses.last', `/notes?source=${S1}&path=devops%2Fdocker.md`);
      server(noteWith('# Docker'));
      renderWithProviders(
        <>
          <Courses />
          <Where />
        </>,
        '/courses',
        readerSession,
      );
      await screen.findByRole('navigation', { name: 'Notes' });
      expect(screen.getByLabelText('where')).toHaveTextContent(/^\/courses$/u);

      // A saved address of a note in a source that is not a course vault is not followed either.
      localStorage.setItem('mnemarr.courses.last', `/courses?source=${S2}&path=decisions%2Freseau.md`);
      renderWithProviders(
        <>
          <Courses />
          <Where />
        </>,
        '/courses',
        readerSession,
      );
      await screen.findAllByRole('navigation', { name: 'Notes' });
      expect(screen.getAllByLabelText('where').every((place) => place.textContent === '/courses')).toBe(true);
    });
  });

  it('stays in the courses when a note is removed', async () => {
    const mine = { canWrite: true, reason: 'writable', role: 'Admin' } as const;
    const fetchMock = stubApi((method, path) => {
      if (method === 'DELETE') {
        return { body: { git: null } };
      }
      if (method === 'GET' && (path === '/notes' || path.startsWith('/notes?'))) {
        return {
          body: {
            notes: entries.slice(0, 2),
            total: 2,
            sources: [{ ...courseSource, mode: 'ReadWrite', rights: mine }],
          },
        };
      }
      if (method === 'GET' && path.startsWith(`/notes/${S1}/`)) {
        return { body: noteWith('# Docker', { writable: true, rights: mine, sourceMode: 'ReadWrite' }) };
      }
      return undefined;
    });
    function Where() {
      const location = useLocation();
      return <output aria-label="where">{`${location.pathname}${location.search}`}</output>;
    }
    renderWithProviders(
      <>
        <Courses />
        <Where />
      </>,
      open,
    );
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Remove' }));
    await user.click(screen.getByRole('button', { name: 'Confirm: remove Docker' }));

    await waitFor(() => expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(true));
    await waitFor(() => expect(screen.getByLabelText('where')).toHaveTextContent(/^\/courses$/u));
  });

  it('has a bar with a button for each panel, which closes and opens it, and remembers it', async () => {
    server(noteWith('# Docker\n\n## Les images'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    const bar = await screen.findByRole('toolbar', { name: 'Panels' });
    const files = within(bar).getByRole('button', { name: 'Files' });
    const outline = within(bar).getByRole('button', { name: 'Outline' });
    expect(files).toHaveAttribute('aria-pressed', 'true');
    expect(outline).toHaveAttribute('aria-pressed', 'true');
    expect(await screen.findByRole('complementary', { name: 'About the note' })).toBeInTheDocument();

    await user.click(outline);

    expect(outline).toHaveAttribute('aria-pressed', 'false');
    expect(screen.queryByRole('complementary', { name: 'About the note' })).not.toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Notes' })).toBeInTheDocument();
    expect(JSON.parse(localStorage.getItem('mnemarr.courses.layout') ?? '{}')).toMatchObject({ outline: false });

    await user.click(files);

    expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();
    await user.click(files);
    expect(await screen.findByRole('navigation', { name: 'Notes' })).toBeInTheDocument();
  });

  it('resizes a panel with the keyboard, within its limits, and goes back to its width on a double click', async () => {
    server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    const splitter = await screen.findByRole('separator', { name: 'Resize the files' });
    expect(splitter).toHaveAttribute('aria-valuenow', '300');

    splitter.focus();
    await user.keyboard('{ArrowRight}');
    expect(splitter).toHaveAttribute('aria-valuenow', '316');
    await user.keyboard('{Shift>}{ArrowRight}{/Shift}');
    expect(splitter).toHaveAttribute('aria-valuenow', '380');
    await user.keyboard('{ArrowLeft}');
    expect(splitter).toHaveAttribute('aria-valuenow', '364');
    await user.keyboard('{End}');
    expect(splitter).toHaveAttribute('aria-valuenow', '520');
    await user.keyboard('{ArrowRight}');
    expect(splitter).toHaveAttribute('aria-valuenow', '520');
    await user.keyboard('{Home}');
    expect(splitter).toHaveAttribute('aria-valuenow', '200');
    await user.dblClick(splitter);
    expect(splitter).toHaveAttribute('aria-valuenow', '300');
  });

  it('widens the outline, which sits at the right, when its edge is pushed to the left', async () => {
    server(noteWith('# Docker'));
    renderWithProviders(<Courses />, open, readerSession);
    const user = userEvent.setup();

    const splitter = await screen.findByRole('separator', { name: 'Resize the outline' });
    splitter.focus();
    await user.keyboard('{ArrowLeft}');

    expect(splitter).toHaveAttribute('aria-valuenow', '256');
  });

  describe('on a narrow screen', () => {
    beforeEach(() => windowOf(834, true));

    it('keeps the panels shut and has no edge to drag, then opens one as a drawer from the bar', async () => {
      server(noteWith('# Docker\n\n## Les images'));
      renderWithProviders(<Courses />, open, readerSession);
      const user = userEvent.setup();

      const files = await screen.findByRole('button', { name: 'Files' });
      expect(files).toHaveAttribute('aria-pressed', 'false');
      expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();

      await user.click(files);

      expect(files).toHaveAttribute('aria-pressed', 'true');
      expect(await screen.findByRole('navigation', { name: 'Notes' })).toBeInTheDocument();
      expect(screen.queryByRole('separator')).not.toBeInTheDocument();
    });

    it('shuts the drawer with a tap on the page behind it, with Escape, and when a note is chosen', async () => {
      server(noteWith('# Docker'));
      renderWithProviders(<Courses />, open, readerSession);
      const user = userEvent.setup();
      const files = await screen.findByRole('button', { name: 'Files' });

      await user.click(files);
      await user.click(screen.getByRole('button', { name: 'Close the panel' }));
      expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();

      await user.click(files);
      await user.keyboard('{Escape}');
      expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();

      await user.click(files);
      const tree = await screen.findByRole('navigation', { name: 'Notes' });
      await user.click(await within(tree).findByRole('link', { name: /Kubernetes/ }));
      expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();
    });

    it('opens one drawer at a time, and shuts the outline when a heading is chosen in it', async () => {
      server(noteWith('# Docker\n\n## Les images'));
      renderWithProviders(<Courses />, open, readerSession);
      const user = userEvent.setup();

      await user.click(await screen.findByRole('button', { name: 'Files' }));
      await user.click(screen.getByRole('button', { name: 'Outline' }));

      expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();
      const outline = await screen.findByRole('navigation', { name: 'On this page' });

      await user.click(within(outline).getByRole('link', { name: 'Les images' }));

      expect(screen.queryByRole('complementary', { name: 'About the note' })).not.toBeInTheDocument();
    });
  });

  it('says that there is no course vault yet, and where to add one, when no source is of the knowledge kind', async () => {
    server(noteWith('# Docker'), [memorySource]);
    renderWithProviders(<Courses />, '/courses', readerSession);

    expect(await screen.findByText(/No course vault yet/)).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Notes' })).not.toBeInTheDocument();
  });
});
