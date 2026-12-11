import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import type { ReactElement } from 'react';
import { type InitialEntry, MemoryRouter } from 'react-router-dom';

import type { Identity } from 'Identity/identity';
import type { Session } from 'Session/session';
import { SessionProvider } from 'Session/SessionContext';
import type { SystemHealth } from 'System/Status/useSystemHealth';
import type { SystemStatus } from 'System/Status/useSystemStatus';

export const adminSession: Session = {
  accountId: 'a1',
  name: 'admin',
  kind: 'User',
  role: 'Admin',
  permissions: [
    'accounts.manage',
    'audit.read',
    'chat.use',
    'collectors.manage',
    'collectors.request',
    'conversations.read',
    'conversations.write',
    'ingest.write',
    'notes.read',
    'notes.write',
    'search',
    'settings.manage',
    'sources.manage',
    'system.read',
  ],
};

export const readerSession: Session = {
  accountId: 'r1',
  name: 'reader',
  kind: 'User',
  role: 'Reader',
  permissions: ['chat.use', 'notes.read', 'search'],
};

/**
 * Renders a component with what the application gives it: a query client (no retry, so errors show at once), a router, and a
 * signed-in session (an administrator unless another is given).
 */
export function renderWithProviders(ui: ReactElement, route: InitialEntry = '/', session: Session = adminSession) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const result = render(
    <QueryClientProvider client={client}>
      <SessionProvider session={session}>
        <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
      </SessionProvider>
    </QueryClientProvider>,
  );
  return { ...result, client };
}

/** The identity a fake server gives when a test says nothing about it: the product's own. */
export const defaultIdentity: Identity = {
  name: 'Mnemarr',
  logoUrl: null,
  version: '1.2.3',
  logoProblem: null,
  colors: { name: 'accent', version: 'accent' },
};

function isIdentity(body: unknown): boolean {
  return typeof body === 'object' && body !== null && 'colors' in body && 'name' in body;
}

/** What a fake answer carries: a status, JSON, and text for the calls that read a document. */
export interface FakeResponse {
  ok: boolean;
  status: number;
  headers?: Headers;
  json: () => Promise<unknown>;
  text?: () => Promise<string>;
}

/** What the fake server answers to a call: a status (200 by default) and a JSON body. */
export interface ApiAnswer {
  status?: number;
  body?: unknown;
}

/**
 * A fake API: `handler` answers by method and path (without `/api/v1`), and a call it does not know is a 404. Returns the mock, to
 * assert on the calls and what they carried.
 */
export function stubApi(handler: (method: string, path: string, init?: RequestInit) => ApiAnswer | undefined) {
  const fetchMock = vi.fn((url: string, init?: RequestInit): Promise<FakeResponse> => {
    const method = init?.method ?? 'GET';
    const path = url.replace('/api/v1', '');
    const given = handler(method, path, init) ?? { status: 404 };
    // The menu draws the identity of the product on every page: a test that does not care about it (and answers every address with the same body) still gets one.
    const answer =
      method === 'GET' && path === '/identity' && !isIdentity(given.body) ? { body: defaultIdentity } : given;
    const code = answer.status ?? 200;
    return Promise.resolve({
      ok: code < 400,
      status: code,
      headers: new Headers(),
      json: () => Promise.resolve(answer.body),
      text: () => Promise.resolve(typeof answer.body === 'string' ? answer.body : JSON.stringify(answer.body)),
    });
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

/** The body that a call sent, as an object. */
export function sentBody(call: unknown[]): unknown {
  return JSON.parse((call[1] as RequestInit).body as string);
}

export const status: SystemStatus = {
  version: '1.2.3',
  runtimeVersion: '.NET 10.0.0',
  startedAt: '2026-11-01T08:00:00Z',
  uptimeSeconds: 7800,
};

export const healthyHealth: SystemHealth = {
  status: 'healthy',
  checks: [
    { name: 'database', status: 'healthy', reason: null, description: null },
    { name: 'sources', status: 'healthy', reason: null, description: null },
  ],
};

/**
 * The status endpoint answers with this status (and the health with `health`), and an administrator is signed in. Returns the mock, to assert on its calls.
 * Any other address answers with the status too, as the tests that do not care about it expect.
 */
export function stubStatusOk(body: SystemStatus = status, health: SystemHealth = healthyHealth) {
  return stubApi((_method, path) => {
    if (path === '/auth/session') {
      return { body: adminSession };
    }
    if (path === '/system/health') {
      return { body: health };
    }
    // The lists that the Overview reads: empty, as a server with nothing in it.
    if (/^\/(sources|collectors|audit)(\?|$)/.test(path)) {
      return { body: [] };
    }
    return { body };
  });
}

/** The status endpoint answers with an HTTP error. */
export function stubStatusHttpError(code: number) {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: code }));
}

/** The request never reaches the server. */
export function stubNetworkError(message = 'Failed to fetch') {
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error(message)));
}

/** The request never completes: the loading state stays. */
export function stubPending() {
  vi.stubGlobal(
    'fetch',
    vi.fn(() => new Promise(() => {})),
  );
}

/** The table row a cell or a row header belongs to. */
export function rowOf(element: HTMLElement): HTMLElement {
  const row = element.closest('tr');
  if (!row) {
    throw new Error('The element is not in a table row');
  }
  return row as HTMLElement;
}

/** The first call of the fake API that the predicate accepts: the test fails with a clear message when there is none. */
export function findCall(mock: { mock: { calls: unknown[][] } }, predicate: (call: unknown[]) => boolean): unknown[] {
  const call = mock.mock.calls.find(predicate);
  if (!call) {
    throw new Error('The API was not called as expected');
  }
  return call;
}
