import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';

import { renderWithProviders } from '__tests__/render';
import Page from 'Components/Page/Page';
import PageContent from 'Components/Page/PageContent';

describe('Page', () => {
  const renderPage = (route = '/') =>
    renderWithProviders(
      <Page>
        <PageContent title="Test">content</PageContent>
      </Page>,
      route,
    );

  it('lists every entry of the menu in order, as links', () => {
    renderPage();

    const menu = screen.getByRole('navigation', { name: 'Main menu' });
    expect(menu).toHaveTextContent(/Overview.*Sources.*Machines.*Settings.*System.*Accounts/s);
    expect(screen.getByRole('link', { name: 'Overview' })).toHaveAttribute('href', '/');
    expect(screen.getByRole('link', { name: 'System' })).toHaveAttribute('href', '/system/status');
    expect(screen.getByRole('link', { name: 'Sources' })).toHaveAttribute('href', '/sources');
    expect(screen.getByRole('link', { name: 'Machines' })).toHaveAttribute('href', '/machines');
    expect(screen.getByRole('link', { name: 'Settings' })).toHaveAttribute('href', '/settings');
  });

  it('marks the page being shown as the current one', () => {
    renderPage('/system/status');

    expect(screen.getByRole('link', { name: 'System' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'Overview' })).not.toHaveAttribute('aria-current');
  });

  it('folds the main menu with a button of the header, and opens it again, and remembers it', async () => {
    renderPage();
    const user = userEvent.setup();

    const button = screen.getByRole('button', { name: 'Hide the menu' });
    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(button).toHaveAttribute('aria-controls', 'main-menu');

    await user.click(button);

    expect(screen.getByRole('button', { name: 'Show the menu' })).toHaveAttribute('aria-expanded', 'false');
    expect(JSON.parse(localStorage.getItem('mnemarr.shell') ?? '{}')).toEqual({ menuFolded: true });

    await user.click(screen.getByRole('button', { name: 'Show the menu' }));

    expect(screen.getByRole('button', { name: 'Hide the menu' })).toBeInTheDocument();
  });

  describe('on a narrow window (a tablet held upright)', () => {
    const narrowWindow = () => {
      globalThis.matchMedia = ((query: string) => ({
        matches: query.includes('width <'),
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      })) as unknown as typeof globalThis.matchMedia;
    };
    afterEach(() => {
      // @ts-expect-error -- jsdom has none: put it back as it was
      delete globalThis.matchMedia;
    });

    it('starts with the main menu folded, to leave the room to the page', () => {
      narrowWindow();
      renderPage();

      expect(screen.getByRole('button', { name: 'Show the menu' })).toHaveAttribute('aria-expanded', 'false');
    });

    it('gives way to what the person chose: a menu they opened stays open although the window is narrow', async () => {
      narrowWindow();
      renderPage();

      await userEvent.click(screen.getByRole('button', { name: 'Show the menu' }));

      expect(screen.getByRole('button', { name: 'Hide the menu' })).toHaveAttribute('aria-expanded', 'true');
      expect(JSON.parse(localStorage.getItem('mnemarr.shell') ?? '{}')).toEqual({ menuFolded: false });
    });

    it('shuts the menu that was opened to go somewhere once the page is chosen, and forgets that it was opened', async () => {
      narrowWindow();
      renderPage();
      await userEvent.click(screen.getByRole('button', { name: 'Show the menu' }));

      await userEvent.click(screen.getByRole('link', { name: 'System' }));

      expect(screen.getByRole('button', { name: 'Show the menu' })).toHaveAttribute('aria-expanded', 'false');
      expect(JSON.parse(localStorage.getItem('mnemarr.shell') ?? '{}')).toEqual({ menuFolded: null });
    });
  });

  it('brings back to the overview from the product name', () => {
    renderPage('/system/status');

    expect(screen.getByRole('link', { name: 'Mnemarr' })).toHaveAttribute('href', '/');
  });

  it('starts with a link that skips to the content, which can take the focus', () => {
    renderPage();

    const skip = screen.getByRole('link', { name: 'Skip to content' });
    expect(skip).toHaveAttribute('href', '#main');
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main');
    expect(screen.getByRole('main')).toHaveAttribute('tabindex', '-1');
  });

  it('puts the title of the page in the browser tab', () => {
    renderPage();

    expect(document.title).toBe('Test - Mnemarr');
  });
});
