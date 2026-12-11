import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';

import ChunkErrorBoundary from 'Components/ChunkErrorBoundary';

const chunkFailure = new TypeError(
  'Failed to fetch dynamically imported module: https://mnemarr.example/assets/Sources-3fa9.js',
);

function Broken({ error }: Readonly<{ error: Error }>): never {
  throw error;
}

describe('ChunkErrorBoundary', () => {
  const reload = vi.fn();

  beforeEach(() => {
    reload.mockReset();
    sessionStorage.clear();
    Object.defineProperty(globalThis, 'location', { configurable: true, value: { ...globalThis.location, reload } });
    // React logs a caught render error: what is under test is what the person sees
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('shows its children while nothing fails', () => {
    render(
      <ChunkErrorBoundary>
        <p>The page</p>
      </ChunkErrorBoundary>,
    );

    expect(screen.getByText('The page')).toBeInTheDocument();
  });

  it('reloads the application once when a page of it cannot be fetched, instead of a blank screen', () => {
    render(
      <ChunkErrorBoundary>
        <Broken error={chunkFailure} />
      </ChunkErrorBoundary>,
    );

    expect(reload).toHaveBeenCalledTimes(1);
    expect(Number(sessionStorage.getItem('mnemarr.chunk-reload'))).toBeGreaterThan(0);
  });

  it('says so with a button, and does not loop, when the reload did not help', async () => {
    sessionStorage.setItem('mnemarr.chunk-reload', String(Date.now()));

    render(
      <ChunkErrorBoundary>
        <Broken error={chunkFailure} />
      </ChunkErrorBoundary>,
    );

    expect(reload).not.toHaveBeenCalled();
    expect(screen.getByRole('alert')).toHaveTextContent('could not be loaded');
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }));
    expect(reload).toHaveBeenCalledTimes(1);
    expect(sessionStorage.getItem('mnemarr.chunk-reload')).toBeNull();
  });

  it('reloads again for a second update after a while, so that a tab that stays open keeps up', () => {
    sessionStorage.setItem('mnemarr.chunk-reload', String(Date.now() - 5 * 60_000));

    render(
      <ChunkErrorBoundary>
        <Broken error={chunkFailure} />
      </ChunkErrorBoundary>,
    );

    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('tries another page again after one failed (the caller keys the boundary on the route)', () => {
    sessionStorage.setItem('mnemarr.chunk-reload', String(Date.now()));
    const { rerender } = render(
      <ChunkErrorBoundary key="/sources">
        <Broken error={chunkFailure} />
      </ChunkErrorBoundary>,
    );
    expect(screen.getByRole('alert')).toBeInTheDocument();

    rerender(
      <ChunkErrorBoundary key="/machines">
        <p>The other page</p>
      </ChunkErrorBoundary>,
    );

    expect(screen.getByText('The other page')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('does not reload for an error that is not a page that failed to load', () => {
    render(
      <ChunkErrorBoundary>
        <Broken error={new Error('Cannot read properties of undefined')} />
      </ChunkErrorBoundary>,
    );

    expect(reload).not.toHaveBeenCalled();
    expect(screen.getByRole('alert')).toHaveTextContent('could not be shown');
    expect(screen.getByRole('alert')).not.toHaveTextContent('updated');
  });
});
