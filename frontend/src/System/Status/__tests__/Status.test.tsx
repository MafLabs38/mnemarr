import { act, screen, waitFor, within } from '@testing-library/react';

import {
  healthyHealth,
  renderWithProviders,
  rowOf,
  status,
  stubNetworkError,
  stubPending,
  stubStatusHttpError,
  stubStatusOk,
} from '__tests__/render';
import Status from 'System/Status/Status';
import { STATUS_REFRESH_MS } from 'System/Status/useSystemStatus';

describe('Status', () => {
  it('titles the page, names its section, and says it is loading', () => {
    stubPending();

    renderWithProviders(<Status />);

    expect(screen.getByRole('heading', { level: 1, name: 'Status' })).toBeInTheDocument();
    expect(screen.getByText('System')).toBeInTheDocument();
    expect(screen.getAllByRole('status')).toHaveLength(2);
    expect(screen.getAllByRole('status')[0]).toHaveTextContent('Loading…');
  });

  it('shows the version, the runtime, a valid start time and the uptime once loaded', async () => {
    stubStatusOk();

    renderWithProviders(<Status />);

    expect(await screen.findByText('1.2.3')).toBeInTheDocument();
    expect(screen.getByText('.NET 10.0.0')).toBeInTheDocument();
    expect(screen.getByText('2h 10m')).toBeInTheDocument();
    expect(screen.getByText('Started')).toBeInTheDocument();
    expect(screen.queryByText('Invalid Date')).not.toBeInTheDocument();
  });

  it('reads /api/v1/system/status', async () => {
    const fetchMock = stubStatusOk();

    renderWithProviders(<Status />);
    await screen.findByText('1.2.3');

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/system/status',
      expect.objectContaining({ signal: expect.any(AbortSignal) }),
    );
  });

  it('shows an error when the server does not answer well', async () => {
    stubStatusHttpError(503);

    renderWithProviders(<Status />);

    expect(await screen.findByText('Could not read the system status: The server answered 503.')).toBeInTheDocument();
  });

  it('shows an error when the network fails', async () => {
    stubNetworkError('Failed to fetch');

    renderWithProviders(<Status />);

    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Failed to fetch');
  });

  it('refreshes by itself, so the uptime keeps moving', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const fetchMock = stubStatusOk();
      renderWithProviders(<Status />);
      expect(await screen.findByText('2h 10m')).toBeInTheDocument();

      const callsBefore = fetchMock.mock.calls.length;
      fetchMock.mockImplementation((url: string) =>
        Promise.resolve({
          ok: true,
          status: 200,
          json: () =>
            Promise.resolve(url.endsWith('/system/health') ? healthyHealth : { ...status, uptimeSeconds: 7860 }),
        }),
      );
      await act(() => vi.advanceTimersByTimeAsync(STATUS_REFRESH_MS));

      expect(await screen.findByText('2h 11m')).toBeInTheDocument();
      expect(fetchMock.mock.calls.length).toBeGreaterThan(callsBefore);
    } finally {
      vi.useRealTimers();
    }
  });

  it('shows the error and not the data of the last good answer when a refresh fails', async () => {
    stubStatusOk();
    const { client } = renderWithProviders(<Status />);
    expect(await screen.findByText('1.2.3')).toBeInTheDocument();

    stubNetworkError('Failed to fetch');
    await client.refetchQueries();

    expect((await screen.findAllByRole('alert'))[0]).toHaveTextContent('Failed to fetch');
    await waitFor(() => expect(screen.queryByText('1.2.3')).not.toBeInTheDocument());
  });

  it('lists the checks of the health, with the sentence of the one that is not healthy', async () => {
    stubStatusOk(status, {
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

    renderWithProviders(<Status />);

    const row = rowOf(await screen.findByRole('rowheader', { name: 'collectors' }));
    expect(within(row).getByText('Degraded')).toBeInTheDocument();
    expect(within(row).getByText('A machine needs you to sign in again.')).toBeInTheDocument();
    expect(within(rowOf(screen.getByRole('rowheader', { name: 'database' }))).getByText('Healthy')).toBeInTheDocument();
  });

  it('reads /api/v1/system/health', async () => {
    const fetchMock = stubStatusOk();

    renderWithProviders(<Status />);
    await screen.findByRole('rowheader', { name: 'database' });

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/system/health',
      expect.objectContaining({ signal: expect.any(AbortSignal) }),
    );
  });
});
