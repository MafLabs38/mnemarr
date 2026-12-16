import { screen } from '@testing-library/react';

import { adminSession, readerSession, renderWithProviders, stubApi } from '__tests__/render';
import AppRoutes from 'App/AppRoutes';

describe('AppRoutes', () => {
  it.each(['/accounts', '/accounts/s3/keys', '/system/status', '/sources', '/settings'])(
    'leads nowhere for a person who may not use the page, and asks the API for nothing: %s',
    async (path) => {
      const fetchMock = stubApi(() => ({ status: 403 }));

      renderWithProviders(<AppRoutes />, path, readerSession);

      expect(await screen.findByRole('heading', { level: 1, name: 'Page not found' })).toBeInTheDocument();
      expect(fetchMock).not.toHaveBeenCalled();
    },
  );

  it('leads nowhere to the notes for somebody who may not read them', async () => {
    const fetchMock = stubApi(() => ({ status: 403 }));

    renderWithProviders(<AppRoutes />, '/notes', { ...readerSession, permissions: ['search'] });

    expect(await screen.findByRole('heading', { level: 1, name: 'Page not found' })).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('opens a page that is loaded on demand, through the loading indicator', async () => {
    stubApi((_method, path) => (path.startsWith('/auth/session') ? { body: adminSession } : { body: [] }));

    renderWithProviders(<AppRoutes />, '/sources');

    // While the page is fetched, the landmark that the skip link points to is already there
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main');
    expect(screen.getByRole('status')).toHaveTextContent('Loading…');
    expect(await screen.findByRole('heading', { level: 1, name: 'Sources' })).toBeInTheDocument();
    expect(screen.getAllByRole('main')).toHaveLength(1);
  });
});
