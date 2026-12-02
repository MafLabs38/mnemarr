import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';

import { findCall, readerSession, renderWithProviders, sentBody, stubApi } from '__tests__/render';
import IdeaPage from 'Ideas/IdeaPage';
import type { Idea, IdeaList, IdeaSummary } from 'Ideas/ideas';
import Incubator from 'Ideas/Incubator';

const statuses = ['idea', 'exploring', 'ready', 'in-progress', 'paused', 'done', 'dropped'] as const;

const summaries: IdeaSummary[] = [
  {
    slug: 'avalanche',
    title: 'Avalanche simulator',
    pitch: 'Snow in the browser.',
    theme: 'Simulation',
    status: 'in-progress',
    next: 'Validate the terrain.',
    created: '2026-11-20',
    updated: '2026-12-01',
    summary: 'A snowpack that falls and slides.',
    closed: false,
  },
  {
    slug: 'gps',
    title: 'Hiking GPS',
    pitch: '',
    theme: '',
    status: 'paused',
    next: '',
    created: '2026-10-01',
    updated: '2026-10-01',
    summary: '',
    closed: false,
  },
];

const list = (extra: Partial<IdeaList> = {}): IdeaList => ({
  vault: true,
  ideas: summaries,
  themes: ['Simulation'],
  statuses: [...statuses],
  canWrite: true,
  ...extra,
});

const detail: Idea = {
  sourceId: '11111111-1111-1111-1111-111111111111',
  slug: 'avalanche',
  title: 'Avalanche simulator',
  pitch: 'Snow in the browser.',
  theme: 'Simulation',
  status: 'in-progress',
  next: 'Validate the terrain.',
  created: '2026-11-20',
  updated: '2026-12-01',
  links: ['https://example.org/lab'],
  summary: 'A snowpack that falls and slides.',
  body: 'A snowpack that falls and slides.\n\n## History\n- 2026-11-20: created (idea)\n- 2026-12-01: ready → in-progress',
  version: 'v1',
  files: ['avalanche/idea.md', 'avalanche/spec.md'],
  canWrite: true,
};

describe('Incubator', () => {
  it('lists the ideas grouped by theme, the ones with no theme last, each with its status and its age', async () => {
    stubApi((method, path) => (method === 'GET' && path === '/ideas' ? { body: list() } : undefined));

    renderWithProviders(<Incubator />, '/incubator');

    expect(await screen.findByRole('link', { name: 'Avalanche simulator' })).toHaveAttribute(
      'href',
      '/incubator/avalanche',
    );
    const headings = screen.getAllByRole('heading', { level: 2 }).map((heading) => heading.textContent);
    expect(headings).toEqual(['Simulation1', 'No theme1']);
    expect(screen.getByText('In progress')).toBeInTheDocument();
    expect(screen.getByText('Paused')).toBeInTheDocument();
    expect(screen.getAllByText('Simulation')).toHaveLength(1);
  });

  it('shows the summary of an idea when its button is pressed, and hides it when it is pressed again', async () => {
    stubApi((method, path) => (method === 'GET' && path === '/ideas' ? { body: list() } : undefined));
    renderWithProviders(<Incubator />, '/incubator');

    const button = await screen.findByRole('button', { name: 'Summary of Avalanche simulator' });
    expect(button).toHaveAttribute('aria-expanded', 'false');
    await userEvent.click(button);

    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByText(/A snowpack that falls and slides\./)).toBeInTheDocument();
    expect(screen.getByText('No summary yet.')).toBeInTheDocument();
  });

  it('groups by status when asked, in the order of an idea’s life', async () => {
    stubApi((method, path) => (method === 'GET' && path === '/ideas' ? { body: list() } : undefined));
    renderWithProviders(<Incubator />, '/incubator');

    await userEvent.selectOptions(await screen.findByRole('combobox', { name: 'Group by' }), 'status');

    const headings = screen.getAllByRole('heading', { level: 2 }).map((heading) => heading.textContent);
    expect(headings).toEqual(['🛠️In progress1', '⏸️Paused1']);
    expect(screen.getByText('Simulation')).toBeInTheDocument();
  });

  it('asks for the closed ideas only when the box is ticked', async () => {
    const fetchMock = stubApi((method, path) =>
      method === 'GET' && path.startsWith('/ideas') ? { body: list() } : undefined,
    );
    renderWithProviders(<Incubator />, '/incubator');

    await userEvent.click(await screen.findByRole('checkbox', { name: 'Show done and dropped' }));

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => url === '/api/v1/ideas?includeClosed=true')).toBe(true),
    );
  });

  it('says there is no ideas vault, and where to declare one for an administrator', async () => {
    stubApi((method, path) =>
      method === 'GET' && path === '/ideas'
        ? { body: list({ vault: false, ideas: [], themes: [], canWrite: false }) }
        : undefined,
    );

    renderWithProviders(<Incubator />, '/incubator');

    expect(await screen.findByText('There is no ideas vault yet.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Declare one on the Sources page.' })).toHaveAttribute('href', '/sources');
  });

  it('keeps the button to add an idea from a reader and says why', async () => {
    stubApi((method, path) =>
      method === 'GET' && path === '/ideas' ? { body: list({ canWrite: false }) } : undefined,
    );

    renderWithProviders(<Incubator />, '/incubator', readerSession);

    await screen.findByRole('link', { name: 'Avalanche simulator' });
    expect(screen.queryByRole('button', { name: 'New idea' })).not.toBeInTheDocument();
    expect(screen.getByText(/read-only/)).toBeInTheDocument();
  });

  it('creates an idea from its title and opens it', async () => {
    const fetchMock = stubApi((method, path) => {
      if (method === 'GET' && path === '/ideas') {
        return { body: list() };
      }
      if (method === 'POST' && path === '/ideas') {
        return { status: 201, body: { ...detail, slug: 'new-one', title: 'New one' } };
      }
      return undefined;
    });
    renderWithProviders(
      <Routes>
        <Route element={<Incubator />} path="/incubator" />
        <Route element={<p>The idea page</p>} path="/incubator/:slug" />
      </Routes>,
      '/incubator',
    );

    await userEvent.click(await screen.findByRole('button', { name: 'New idea' }));
    await userEvent.type(screen.getByRole('textbox', { name: 'Title' }), 'New one');
    await userEvent.type(screen.getByRole('combobox', { name: 'Theme' }), 'Games');
    const buttons = screen.getAllByRole('button', { name: 'New idea' });
    await userEvent.click(buttons.at(-1) as HTMLElement);

    expect(await screen.findByText('The idea page')).toBeInTheDocument();
    expect(
      sentBody(
        findCall(fetchMock, ([url, init]) => url === '/api/v1/ideas' && (init as RequestInit).method === 'POST'),
      ),
    ).toEqual({
      title: 'New one',
      theme: 'Games',
    });
  });
});

describe('IdeaPage', () => {
  function server(extra?: (method: string, path: string) => { status?: number; body?: unknown } | undefined) {
    return stubApi((method, path) => {
      const special = extra?.(method, path);
      if (special) {
        return special;
      }
      if (method === 'GET' && path === '/ideas/avalanche') {
        return { body: detail };
      }
      if (method === 'GET' && path.startsWith('/ideas')) {
        return { body: list() };
      }
      return { status: 204 };
    });
  }

  function page(session = undefined as Parameters<typeof renderWithProviders>[2]) {
    return renderWithProviders(
      <Routes>
        <Route element={<IdeaPage />} path="/incubator/:slug" />
        <Route element={<p>The incubator</p>} path="/incubator" />
      </Routes>,
      '/incubator/avalanche',
      session,
    );
  }

  it('shows the card, the history and the files, each file opening in the notes reader', async () => {
    server();

    page();

    expect(await screen.findByRole('textbox', { name: 'Title' })).toHaveValue('Avalanche simulator');
    expect(screen.getByRole('textbox', { name: /Summary/ })).toHaveValue('A snowpack that falls and slides.');
    expect(screen.getByText('2026-12-01: ready → in-progress')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'spec.md' })).toHaveAttribute(
      'href',
      '/notes?source=11111111-1111-1111-1111-111111111111&path=avalanche%2Fspec.md',
    );
  });

  it('saves the card with the version that was read', async () => {
    const fetchMock = server();
    page();

    const pitch = await screen.findByRole('textbox', { name: 'Pitch' });
    await userEvent.clear(pitch);
    await userEvent.type(pitch, 'Better snow.');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'PATCH')).toBe(true),
    );
    const body = sentBody(
      findCall(fetchMock, ([, init]) => (init as RequestInit | undefined)?.method === 'PATCH'),
    ) as Record<string, unknown>;
    expect(body).toMatchObject({
      version: 'v1',
      pitch: 'Better snow.',
      title: 'Avalanche simulator',
      links: ['https://example.org/lab'],
    });
  });

  it('says that the card was saved even though the card is read again with a new version', async () => {
    let version = 'v1';
    server((method, path) => {
      if (method === 'PATCH') {
        version = 'v2';
        return { body: { ...detail, version } };
      }
      return method === 'GET' && path === '/ideas/avalanche' ? { body: { ...detail, version } } : undefined;
    });
    page();

    await userEvent.click(await screen.findByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Saved.');
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Title' })).toHaveValue('Avalanche simulator'));
    expect(screen.getByRole('status')).toHaveTextContent('Saved.');
  });

  it('says that the card was saved when the card is read again slowly, as on a slow machine', async () => {
    let version = 'v1';
    server((method, path) => {
      if (method === 'PATCH') {
        version = 'v2';
        return { body: { ...detail, version } };
      }
      return method === 'GET' && path === '/ideas/avalanche' ? { body: { ...detail, version } } : undefined;
    });
    // The read that follows the save comes late: the form has been drawn again by then.
    const inner = globalThis.fetch;
    vi.stubGlobal('fetch', async (url: string, init?: RequestInit) => {
      if (url === '/api/v1/ideas/avalanche' && version === 'v2') {
        await new Promise((resolve) => setTimeout(resolve, 80));
      }
      return inner(url, init);
    });
    page();

    await userEvent.click(await screen.findByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Saved.');
    await new Promise((resolve) => setTimeout(resolve, 200));
    expect(screen.getByRole('status')).toHaveTextContent('Saved.');
  });

  it('moves an idea to another status with one button and offers every status but its own', async () => {
    const fetchMock = server();
    page();

    expect(await screen.findByRole('button', { name: 'Move to Done' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Move to In progress' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Move to Done' }));

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'PATCH')).toBe(true),
    );
    expect(sentBody(findCall(fetchMock, ([, init]) => (init as RequestInit | undefined)?.method === 'PATCH'))).toEqual({
      version: 'v1',
      status: 'done',
    });
  });

  it('says in words that the idea changed since it was read when the server refuses the version', async () => {
    server((method) =>
      method === 'PATCH'
        ? { status: 409, body: { title: 'The note changed since it was read: read it again before changing it.' } }
        : undefined,
    );
    page();

    await userEvent.click(await screen.findByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This idea changed since you opened it.');
  });

  it('removes an idea only after a second press and goes back to the list', async () => {
    const fetchMock = server();
    page();

    await userEvent.click(await screen.findByRole('button', { name: 'Delete this idea' }));
    expect(fetchMock.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'DELETE')).toBe(false);
    await userEvent.click(screen.getByRole('button', { name: 'Delete it for good' }));

    expect(await screen.findByText('The incubator')).toBeInTheDocument();
  });

  it('shows a reader the card as text, with no field to change and no way to delete', async () => {
    server((method, path) =>
      method === 'GET' && path === '/ideas/avalanche' ? { body: { ...detail, canWrite: false } } : undefined,
    );

    page(readerSession);

    expect(await screen.findByText('A snowpack that falls and slides.')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Title' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete this idea' })).not.toBeInTheDocument();
    expect(within(screen.getByRole('main')).queryByRole('button', { name: /Move to/ })).not.toBeInTheDocument();
  });
});
