import { screen, within } from '@testing-library/react';

import {
  adminSession,
  healthyHealth,
  readerSession,
  renderWithProviders,
  rowOf,
  stubApi,
  stubNetworkError,
  stubPending,
} from '__tests__/render';
import Overview from 'Overview/Overview';
import type { SystemHealth } from 'System/Status/useSystemHealth';

const sources = [
  { id: 's1', name: 'memory', notes: 120, kind: 'Memory' },
  { id: 's2', name: 'knowledge', notes: 30, kind: 'Knowledge' },
];

const machines = [
  { machine: 'laptop', state: 'online' },
  { machine: 'server-1', state: 'online' },
  { machine: 'old-pc', state: 'silent' },
];

const audit = [
  {
    id: 2,
    at: '2026-12-10T06:53:36Z',
    actor: 'consolidation (via job:f5055b5c-01b4-4173-968d-986d5a3747b3)',
    action: 'note.updated',
    target: 'memory/app/thread.md',
    detail: '',
  },
];

function server(health: SystemHealth = healthyHealth) {
  return stubApi((_method, path) => {
    switch (path.split('?')[0]) {
      case '/auth/session':
        return { body: adminSession };
      case '/system/health':
        return { body: health };
      case '/sources':
        return { body: sources };
      case '/collectors':
        return { body: machines };
      case '/audit':
        return { body: audit };
      default:
        return undefined;
    }
  });
}

describe('Overview', () => {
  it('titles the page and shows that it is loading while the server has not answered', () => {
    stubPending();

    renderWithProviders(<Overview />);

    expect(screen.getByRole('heading', { level: 1, name: 'Overview' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Loading…');
  });

  it('says that everything works when every check is healthy', async () => {
    server();

    renderWithProviders(<Overview />);

    expect(await screen.findByText('Everything is working.')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Healthy');
    expect(screen.queryByRole('heading', { name: 'Needs attention' })).not.toBeInTheDocument();
  });

  it('says what needs attention, with the sentence of each check that is not healthy', async () => {
    server({
      status: 'degraded',
      checks: [
        { name: 'database', status: 'healthy', reason: null, description: null },
        {
          name: 'collectors',
          status: 'degraded',
          reason: 'collector-needs-login',
          description: 'A machine needs you to sign in again.',
        },
      ],
    });

    renderWithProviders(<Overview />);

    expect(await screen.findByText('Needs attention: 1.')).toBeInTheDocument();
    const card = screen.getByRole('region', { name: 'Needs attention' });
    expect(within(card).getByText('collectors')).toBeInTheDocument();
    expect(within(card).getByText('A machine needs you to sign in again.')).toBeInTheDocument();
    expect(within(card).queryByText('database')).not.toBeInTheDocument();
  });

  it('shows how many notes the memory holds and how many machines answer', async () => {
    server();

    renderWithProviders(<Overview />);

    expect(await screen.findByText('150')).toBeInTheDocument();
    expect(screen.getByText('in 2 sources')).toBeInTheDocument();
    expect(await screen.findByText('2/3')).toBeInTheDocument();
    expect(screen.getByText('2 of 3 online')).toBeInTheDocument();
  });

  it('lists the last events with the job of an agent cut short, the whole actor staying in the title', async () => {
    server();

    renderWithProviders(<Overview />);

    const cell = await screen.findByText('consolidation (job f5055b5c)');
    expect(cell).toHaveAttribute('title', 'consolidation (via job:f5055b5c-01b4-4173-968d-986d5a3747b3)');
    expect(within(rowOf(cell)).getByText('note.updated')).toBeInTheDocument();
  });

  it('says that Mnemarr is unreachable when the server does not answer, and never that everything works', async () => {
    stubNetworkError();

    renderWithProviders(<Overview />);

    expect(await screen.findByText('Unreachable')).toBeInTheDocument();
    expect(screen.queryByText('Everything is working.')).not.toBeInTheDocument();
  });

  it('asks for nothing and shows nothing of the system to somebody who may not read it', () => {
    const fetchMock = server();

    renderWithProviders(<Overview />, '/', readerSession);

    expect(screen.getByText('Welcome to Mnemarr.')).toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    expect(fetchMock.mock.calls.filter(([url]) => /health|sources|collectors|audit/.test(String(url)))).toHaveLength(0);
  });

  it('shows and asks for only what each permission opens: the last events for the audit alone', async () => {
    const fetchMock = server();

    renderWithProviders(<Overview />, '/', { ...adminSession, permissions: ['audit.read'] });

    expect(await screen.findByText('consolidation (job f5055b5c)')).toBeInTheDocument();
    const asked = fetchMock.mock.calls.map(([url]) => String(url));
    expect(asked.some((url) => /\/audit/.test(url))).toBe(true);
    expect(asked.filter((url) => /health|sources|collectors/.test(url))).toHaveLength(0);
    expect(screen.queryByText('Everything is working.')).not.toBeInTheDocument();
    expect(screen.queryByText('2/3')).not.toBeInTheDocument();
  });

  it('shows the machines for the permission that reads them, and not the notes or the health', async () => {
    const fetchMock = server();

    renderWithProviders(<Overview />, '/', { ...adminSession, permissions: ['conversations.read'] });

    expect(await screen.findByText('2/3')).toBeInTheDocument();
    const asked = fetchMock.mock.calls.map(([url]) => String(url));
    expect(asked.filter((url) => /health|sources|audit/.test(url))).toHaveLength(0);
    expect(screen.queryByText('150')).not.toBeInTheDocument();
  });

  it('stops listing problems when the health can no longer be read, instead of showing the last answer as current', async () => {
    let answers = 0;
    stubApi((_method, path) => {
      switch (path.split('?')[0]) {
        case '/auth/session':
          return { body: adminSession };
        case '/system/health':
          answers += 1;
          return answers === 1
            ? {
                body: {
                  status: 'degraded',
                  checks: [
                    { name: 'collectors', status: 'degraded', reason: 'x', description: 'A machine needs you.' },
                  ],
                },
              }
            : { status: 500 };
        default:
          return { body: [] };
      }
    });

    renderWithProviders(<Overview />);
    expect(await screen.findByText('A machine needs you.')).toBeInTheDocument();

    // The tab comes back to the front: the health is asked for again, and the server fails
    globalThis.dispatchEvent(new Event('visibilitychange'));

    expect(await screen.findByText('Unreachable')).toBeInTheDocument();
    expect(screen.queryByText('A machine needs you.')).not.toBeInTheDocument();
  });
});
