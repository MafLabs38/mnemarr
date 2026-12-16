import AxeBuilder from '@axe-core/playwright';
import { expect, type Page, type PlaywrightWorkerArgs, test } from '@playwright/test';
import { createHash, randomUUID } from 'node:crypto';

/** The administrator of the e2e stack (tests/e2e/stack/docker-compose.yml): a test-only value. */
const ADMIN = { name: 'admin', password: 'e2e-admin-password' };

/** A name that no other run, and no other test, has used: the stack keeps its accounts for the whole run. */
const unique = (prefix: string) => `${prefix}-${randomUUID().slice(0, 8)}`;

/** A request context that has signed in: it keeps the session cookie, and sends the header a write needs. */
async function signedInRequest(playwright: PlaywrightWorkerArgs['playwright'], baseURL: string) {
  const request = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
  const login = await request.post('/api/v1/auth/login', { data: { name: ADMIN.name, password: ADMIN.password } });
  expect(login.status()).toBe(200);
  return request;
}

/** Opens a page and signs in as somebody, through the sign-in form like a person. */
async function signIn(page: Page, path = '/', credentials = ADMIN) {
  await page.goto(path);
  await page.getByLabel('Name').fill(credentials.name);
  await page.getByLabel('Password').fill(credentials.password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('navigation', { name: 'Main menu' })).toBeVisible();
}

/** The status endpoint answers 503, as when the server is unwell. */
async function breakStatusEndpoint(page: Page) {
  await page.route('**/api/v1/system/status', (route) => route.fulfill({ status: 503 }));
}

/** The form that declares a Knowledge source: behind the "Add a source" button when the kind already has one. */
async function openKnowledgeForm(page: Page) {
  const form = page.getByRole('form', { name: 'Declare a source of Knowledge vaults' });
  const add = page.getByRole('region', { name: 'Knowledge vaults' }).getByRole('button', { name: 'Add a source' });
  // The list of sources is read first: the card shows one or the other
  await expect(form.or(add)).toBeVisible();
  if (await add.isVisible()) {
    await add.click();
  }
  return form;
}

/** The health endpoint answers 503: the Overview then says that Mnemarr is unreachable. */
async function breakHealthEndpoint(page: Page) {
  await page.route('**/api/v1/system/health', (route) => route.fulfill({ status: 503 }));
}

/** The one-word state at the top of the Overview, from the health of the checks (whichever it is on a fresh install). */
const OVERVIEW_STATE = /^(Healthy|Degraded|Unhealthy)$/;

test.describe('smoke @smoke', () => {
  test('the application is alive and ready', { tag: '@browserless' }, async ({ request }) => {
    expect((await request.get('/health/live')).status()).toBe(200);
    expect((await request.get('/health/ready')).status()).toBe(200);
  });

  test(
    'on the real image, an unknown API path or file is a 404 and not the HTML shell',
    { tag: '@browserless' },
    async ({ playwright, baseURL }) => {
      const request = await signedInRequest(playwright, baseURL ?? '');
      for (const path of ['/api/v1/nothing-here', '/missing.js']) {
        const response = await request.get(path);

        expect(response.status(), path).toBe(404);
        expect(response.headers()['content-type'] ?? '', path).not.toContain('text/html');
      }
      await request.dispose();
    },
  );

  test(
    'the real server refuses a sign-in body that is larger than a name and a password can be',
    { tag: '@browserless' },
    async ({ request }) => {
      const response = await request.post('/api/v1/auth/login', {
        headers: { 'X-Mnemarr-Request': '1' },
        data: { name: 'admin', password: 'p'.repeat(20_000) },
      });

      expect(response.status()).toBe(413);
    },
  );

  test(
    'the real image applies the closed-by-default rule to an unknown API path and keeps the probes anonymous',
    { tag: '@browserless' },
    async ({ request }) => {
      // The matrix of every endpoint is in the integration tests; here, only that the real image closes the doors it does not know.
      expect((await request.get('/api/v1/nothing-here')).status()).toBe(401);
      expect((await request.get('/health/live')).status()).toBe(200);
    },
  );

  test(
    'the application shell of the real image carries the security headers',
    { tag: '@browserless' },
    async ({ request }) => {
      const response = await request.get('/');
      const headers = response.headers();

      expect(response.status()).toBe(200);
      expect(headers['x-content-type-options']).toBe('nosniff');
      expect(headers['content-security-policy']).toContain("default-src 'self'");
    },
  );

  test('the shell shows the brand, a logo that loaded, the whole menu and the identity of the environment at its bottom', async ({
    page,
  }) => {
    await signIn(page);

    const header = page.getByRole('banner');
    await expect(header.getByRole('link', { name: 'Mnemarr' })).toBeVisible();
    const logo = header.locator('img');
    await expect(logo).toBeVisible();
    expect(await logo.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);

    const menu = page.getByRole('navigation', { name: 'Main menu' });
    await expect(menu.getByRole('link', { name: 'Overview' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'System' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'Notes' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'Sources' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'Machines' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'Settings' })).toBeVisible();

    // The identity of the environment, at the bottom of the menu: the product's own until somebody says another, with the version that runs.
    const badge = page.locator('aside > div').last();
    await expect(badge.getByText(/^v\d/)).toBeVisible();
    await expect(badge.locator('img')).toBeVisible();
  });

  test('the overview says how Mnemarr is, from the health of its checks', async ({ page }) => {
    await signIn(page);

    await expect(page.getByRole('heading', { level: 1, name: 'Overview' })).toBeVisible();
    await expect(page.getByRole('status').filter({ hasText: OVERVIEW_STATE })).toBeVisible();
  });

  test('the menu leads to the system status, which shows real values', async ({ page }) => {
    await signIn(page);
    await page.getByRole('navigation', { name: 'Main menu' }).getByRole('link', { name: 'System' }).click();

    await expect(page).toHaveURL(/\/system\/status$/);
    await expect(page).toHaveTitle('Status - Mnemarr');
    const about = page.getByRole('region', { name: 'About' });
    await expect(about.getByText('Version')).toBeVisible();
    // A label with no value would still show: check that the uptime reads like a duration.
    await expect(about).toContainText(/Uptime\s*\d+[smhd]/);
    // The start time is parsed by the browser from what the API sent: a drift in its format shows as this.
    await expect(about).not.toContainText('Invalid Date');
  });

  test('an address typed in the browser is answered with the application, for a page and for a missing page', async ({
    page,
  }) => {
    await signIn(page);
    const found = await page.goto('/system/status');
    expect(found?.status()).toBe(200);
    await expect(page.getByRole('heading', { level: 1, name: 'Status' })).toBeVisible();

    const missing = await page.goto('/nowhere');
    expect(missing?.status()).toBe(200);
    await expect(page.getByRole('heading', { level: 1, name: 'Page not found' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Back to the overview' })).toBeVisible();
  });

  test('the pages load without any console error or Content-Security-Policy violation', async ({ page }) => {
    const problems: string[] = [];
    page.on('console', (message) => {
      // A person who is not signed in is answered 401 by the session probe: the browser logs it. It is expected, and nothing else is.
      const isSessionProbe = message.location().url.endsWith('/api/v1/auth/session');
      if (message.type() === 'error' && !isSessionProbe) problems.push(message.text());
    });
    // ... and the probe itself may only answer "signed in" or "nobody": any other answer is a real failure, which the filter above must not hide.
    page.on('response', (response) => {
      if (response.url().endsWith('/api/v1/auth/session') && ![200, 401].includes(response.status())) {
        problems.push(`session probe answered ${response.status()}`);
      }
    });
    page.on('pageerror', (error) => problems.push(error.message));

    await signIn(page);
    await expect(page.getByRole('status').filter({ hasText: OVERVIEW_STATE })).toBeVisible();
    await page.goto('/system/status');
    await expect(page.getByRole('region', { name: 'About' }).getByText('Version')).toBeVisible();

    expect(problems).toEqual([]);
  });

  test('the overview has no accessibility violation, online or unreachable', async ({ page }) => {
    await signIn(page);
    await expect(page.getByRole('status').filter({ hasText: OVERVIEW_STATE })).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await breakHealthEndpoint(page);
    await page.reload();
    await expect(page.getByText('Unreachable')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('the system status has no accessibility violation, with its values or with its error', async ({ page }) => {
    await signIn(page, '/system/status');
    await expect(page.getByRole('region', { name: 'About' }).getByText('Version')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await breakStatusEndpoint(page);
    await page.reload();
    await expect(page.getByRole('alert')).toContainText('The server answered 503.');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('somebody who is not signed in sees the sign-in page and nothing else, and it is accessible', async ({
    page,
  }) => {
    await page.goto('/');

    await expect(page.getByRole('heading', { name: 'Sign in to Mnemarr' })).toBeVisible();
    await expect(page.getByRole('navigation', { name: 'Main menu' })).toHaveCount(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('a wrong password is told in one way, and the right one signs in and out', async ({
    page,
    playwright,
    baseURL,
  }) => {
    // A throwaway person: a failed sign-in counts against the name, and every other test relies on the administrator.
    const admin = await signedInRequest(playwright, baseURL ?? '');
    const person = { name: unique('person'), password: 'a long enough password' };
    expect((await admin.post('/api/v1/accounts', { data: { ...person, kind: 'User', role: 'Reader' } })).status()).toBe(
      201,
    );
    await admin.dispose();
    await page.goto('/');
    await page.getByLabel('Name').fill(person.name);
    await page.getByLabel('Password').fill('not the password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('alert')).toHaveText('The name or the password is wrong.');

    await page.getByLabel('Password').fill(person.password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('banner')).toContainText(person.name);
    await page.getByRole('button', { name: 'Sign out' }).click();

    await expect(page.getByRole('heading', { name: 'Sign in to Mnemarr' })).toBeVisible();
  });

  test('a reader does not see the System or Accounts entries of the menu', async ({ page, playwright, baseURL }) => {
    const admin = await signedInRequest(playwright, baseURL ?? '');
    const reader = { name: unique('reader'), password: 'a long enough password' };
    expect((await admin.post('/api/v1/accounts', { data: { ...reader, kind: 'User', role: 'Reader' } })).status()).toBe(
      201,
    );

    await admin.dispose();

    await signIn(page, '/', reader);

    const menu = page.getByRole('navigation', { name: 'Main menu' });
    await expect(menu.getByRole('link', { name: 'Overview' })).toBeVisible();
    await expect(menu.getByRole('link', { name: 'System' })).toHaveCount(0);
    await expect(menu.getByRole('link', { name: 'Accounts' })).toHaveCount(0);
  });

  test('an administrator gives a service a key, which works until it is revoked', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const service = unique('agent');
    await signIn(page, '/accounts');
    const form = page.getByRole('region', { name: 'Create an account' });
    await form.getByLabel('Name').fill(service);
    await form.getByLabel('Kind').selectOption('Service');
    await form.getByLabel('Role').selectOption('Assistant');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await form.getByRole('button', { name: 'Create' }).click();
    await page.getByRole('link', { name: `Keys of ${service}` }).click();
    // The page loads on demand: it is analysed once it is there
    await expect(page.getByRole('heading', { level: 1, name: `Keys of ${service}` })).toBeVisible();

    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await page.getByLabel('Name of the key').fill('laptop');
    await page.getByRole('button', { name: 'Create' }).click();
    const secret = (await page.getByRole('region', { name: 'New key' }).locator('code').textContent()) ?? '';
    expect(secret).toMatch(/^mnm_/);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await page.getByRole('button', { name: 'Done' }).click();
    await expect(page.getByText(secret)).toHaveCount(0);

    const agent = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Api-Key': secret } });
    const session = await agent.get('/api/v1/auth/session');
    expect(session.status()).toBe(200);
    expect((await session.json()) as { kind: string }).toMatchObject({ kind: 'Service', role: 'Assistant' });

    await page.getByRole('button', { name: 'Revoke the key laptop' }).click();
    await expect(page.getByText('Revoked')).toBeVisible();
    expect((await agent.get('/api/v1/auth/session')).status()).toBe(401);
    await agent.dispose();
  });

  test('an operator sees where the consolidation stands, and why it cannot write while the memory vault is read-only', async ({
    page,
  }) => {
    await signIn(page, '/sources');

    const card = page.getByRole('region', { name: 'Consolidation' });
    await expect(card.getByText(/The memory vault is read-only/)).toBeVisible();
    await expect(card.getByText(/conversation\(s\) wait/)).toBeVisible();
    await expect(card.getByRole('button', { name: 'Consolidate what waits now' })).toHaveCount(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('an operator declares a folder of notes, indexes it and finds a note by its words', async ({ page }) => {
    const name = unique('demo');
    await signIn(page, '/sources');
    // The base is on the page whatever its state: the memory vault is required, and there can be only one.
    await expect(
      page.getByRole('region', { name: 'Memory vault' }).getByText(/required, and there can be only one/),
    ).toBeVisible();
    const form = await openKnowledgeForm(page);
    await expect(form.getByText('A source is a folder inside one of: /notes, /config/sources, /work')).toBeVisible();
    await form.getByLabel('Name').fill(name);
    await form.getByLabel('Folder', { exact: true }).fill('/notes/demo');
    await form.getByRole('button', { name: 'Create' }).click();
    const row = page.getByRole('row', { name: new RegExp(name) });
    await expect(row).toBeVisible();

    await row.getByRole('button', { name: `Index now for ${name}` }).click();
    // The timer of the service may have scanned the new source first: either way the pass is done and the note is there.
    await expect(row.getByRole('status')).toContainText(' added, ');

    // The notes are searched in the reader, by anybody who may read them.
    await page.goto('/notes');
    const search = page.getByRole('region', { name: 'Search' });
    await search.getByLabel('Search the notes').fill('layers');
    await search.getByRole('button', { name: 'Search' }).click();
    await expect(search.getByText(`${name} · docker.md · Docker > Images`)).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await page.goto('/sources');
    const declared = page.getByRole('row', { name: new RegExp(name) });
    await declared.getByRole('button', { name: 'Delete' }).click();
    await declared.getByRole('button', { name: `Confirm: delete ${name}` }).click();
    await expect(page.getByRole('row', { name: new RegExp(name) })).toHaveCount(0);
  });

  test('a question asked in other words finds a note by its meaning, once the model has read it', async ({ page }) => {
    test.setTimeout(150_000);
    await signIn(page, '/notes');
    const question = 'how is a container template assembled from stacked parts';
    const search = page.getByRole('region', { name: 'Search' });
    await search.getByLabel('Search the notes').fill(question);
    // The notes of the stack are indexed and read by the model in the background, a few seconds after the start, and other journeys add their own meanwhile: the question
    // is asked of the API until the note comes back by its meaning, and a model that never reads it says where it is.
    await expect(async () => {
      const hits = await (await page.request.get(`/api/v1/search?q=${encodeURIComponent(question)}`)).json();
      const status = await (await page.request.get('/api/v1/search/status')).json();
      expect(
        hits.some((hit: { path: string; match: string }) => hit.path === 'docker.md' && hit.match !== 'keywords'),
        JSON.stringify(status),
      ).toBe(true);
    }).toPass({ timeout: 120_000 });
    await search.getByRole('button', { name: 'Search' }).click();
    // Other journeys of the stack declare the same note under their own names: the note is found in whichever source, not in the first ten by luck.
    await expect(search.getByText(/· docker\.md · Docker > Images/).first()).toBeVisible();
    await expect(search.getByText(/matched by its (words and its )?meaning/).first()).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('a person asks the chat to add a note, sees the change wait for them, approves it, and it is written as them, through the chat', async ({
    page,
    playwright,
    baseURL,
  }, testInfo) => {
    test.setTimeout(90_000);
    const source = unique('chat');
    // One word that no other note has.
    const words = unique('chat').replaceAll('-', '');
    const api = await signedInRequest(playwright, baseURL ?? '');
    const created = await api.post('/api/v1/sources', {
      data: { name: source, kind: 'Knowledge', mode: 'ReadWrite', path: `/work/${testInfo.project.name}-chat` },
    });
    expect(created.status()).toBe(201);
    const id = ((await created.json()) as { id: string }).id;
    await signIn(page, '/notes');

    await page.getByRole('button', { name: 'Chat' }).click();
    const panel = page.getByRole('complementary', { name: 'Chat' });
    await expect(panel.getByText(/Every change waits for your approval/)).toBeVisible();
    await panel.getByLabel('Your message').fill(`add ${words} to ${source}`);
    await panel.getByRole('button', { name: 'Send' }).click();

    // The model reads, then proposes: nothing is written until the person says so.
    const card = panel.getByRole('region', { name: 'Apply this change?' });
    await expect(card).toBeVisible();
    await expect(card.getByText('create_note')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    const note = `/api/v1/notes/${id}/${words}.md`;
    expect((await api.get(note)).status()).toBe(404);

    await card.getByRole('button', { name: 'Approve' }).click();
    await expect(panel.getByText(`Done: I added it to ${source}.`)).toBeVisible();
    expect((await api.get(note)).status()).toBe(200);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // Written as the person, and the log says it was the chat.
    await expect(async () => {
      const found = (await (await api.get('/api/v1/search?q=' + encodeURIComponent(words))).json()) as {
        path: string;
      }[];
      expect(found.length).toBeGreaterThan(0);
    }).toPass({ timeout: 30_000 });
    const audit = (await (await api.get('/api/v1/audit?limit=100')).json()) as { actor: string }[];
    expect(audit.some((entry) => /^admin \(via chat:[0-9a-f-]{36}\)$/.test(entry.actor))).toBe(true);
  });

  test('an operator declares a Git source, is told when the host is not allowed, and sees why a sync failed', async ({
    page,
  }) => {
    const name = unique('git');
    await signIn(page, '/sources');
    const form = await openKnowledgeForm(page);
    await form.getByLabel('Name').fill(name);
    await form.getByLabel('Origin').selectOption('git');
    await form.getByLabel('Folder to clone into').fill(`/config/sources/${name}`);

    // A host the operator did not allow is refused, in words, and nothing is declared.
    await form.getByLabel('Repository address').fill('https://elsewhere.example/team/notes');
    await form.getByRole('button', { name: 'Create' }).click();
    await expect(form.getByRole('alert')).toContainText('does not allow');
    await expect(page.getByRole('row', { name: new RegExp(name) })).toHaveCount(0);

    await form.getByLabel('Repository address').fill('https://git.example/team/notes');
    await form.getByRole('button', { name: 'Create' }).click();
    const row = page.getByRole('row', { name: new RegExp(name) });
    await expect(row).toContainText('Git: https://git.example/team/notes');
    await expect(row).toContainText('Not synchronised yet');

    // The real engine runs in the real image: the host cannot be resolved, which is said as a code and in words, not as a message of the library.
    await row.getByRole('button', { name: `Sync now for ${name}` }).click();
    await expect(row.getByRole('alert')).toContainText('The last sync failed: the host could not be reached');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await row.getByRole('button', { name: 'Delete' }).click();
    await row.getByRole('button', { name: `Confirm: delete ${name}` }).click();
    await expect(page.getByRole('row', { name: new RegExp(name) })).toHaveCount(0);
  });

  test('a machine joins with a code, sends a conversation under its own name, shows online, and the conversation shows in the notes and cannot be edited', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const word = unique('zebra').replaceAll('-', '');
    const machine = unique('pc');

    // A person adds the machine in the interface and is shown its code once.
    await signIn(page, '/machines');
    await page.getByLabel('Name of the machine').fill(machine);
    await page.getByRole('button', { name: 'Add the machine' }).click();
    const notice = page.getByRole('region', { name: 'Code of the new machine' });
    await expect(notice).toContainText('shown only now');
    // One line installs the collector and joins the machine: the person has nothing to install first.
    await expect(notice).toContainText('This Mnemarr is served over plain HTTP');
    // Two ways in: a file to download that already knows this Mnemarr, and one line for a terminal (the one for the system the page guesses).
    const download = notice.getByRole('link', { name: /^Download for / });
    const downloadHref = (await download.getAttribute('href')) ?? '';
    const personal = await (await playwright.request.newContext({ baseURL })).get(downloadHref);
    expect(personal.status()).toBe(200);
    expect((await personal.body()).subarray(-8).toString()).toBe('MNMRCFG1');
    expect(personal.headers()['content-disposition']).toContain(`mnemarr-collector-${machine}.exe`);
    const installLine = (await notice.locator('code').first().innerText()).trim();
    expect(installLine).toContain(`machine=${machine}`);
    const code = /code=([A-Z0-9-]+)/.exec(installLine)?.[1] ?? '';
    expect(code).toMatch(/^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$/);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // The installer is written by the server for this code and machine, and the program it names is served with the checksum it checks.
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    const installer = await anonymous.get(installLine.split("'")[1] ?? '');
    expect(installer.status()).toBe(200);
    const script = await installer.text();
    expect(script).toContain(`--machine '${machine}'`);
    expect(script).toContain('--allow-insecure-http');
    const program = await anonymous.get('/api/v1/ingest/download/windows-x86_64');
    expect(program.status()).toBe(200);

    // The machine exchanges the code, without a session, for a key that belongs to it.
    const enrolled = await anonymous.post('/api/v1/ingest/enrol', { data: { code, machine } });
    expect(enrolled.status()).toBe(200);
    const collector = await playwright.request.newContext({
      baseURL,
      extraHTTPHeaders: { 'X-Api-Key': (await enrolled.json()).key },
    });
    const line = (type: string, text: string, at: string) =>
      JSON.stringify({ type, timestamp: at, cwd: '/work/Mnemarr', message: { role: type, content: text } });
    const batch = (name: string, lines: string[]) => ({
      format: 'claude-code',
      machine: name,
      application: 'Mnemarr',
      session: unique('s'),
      from: 0,
      lines,
    });

    const sent = await collector.post('/api/v1/ingest/conversations', {
      data: batch(machine, [
        line('user', `What did we decide about ${word}?`, '2026-11-04T14:03:00Z'),
        line('assistant', 'We kept the cache in memory.', '2026-11-04T14:04:00Z'),
      ]),
    });
    expect(sent.status()).toBe(200);
    // The key belongs to the machine it was given to, and to no other.
    const other = await collector.post('/api/v1/ingest/conversations', {
      data: batch(unique('other'), [line('user', 'Nothing to see here', '2026-11-04T14:03:00Z')]),
    });
    expect(other.status()).toBe(403);
    const beat = await collector.post('/api/v1/ingest/heartbeat', { data: { version: '0.1.0', pendingLines: 0 } });
    expect(beat.status()).toBe(204);

    // The page tells the machine as online, in words and not by colour alone.
    await page.reload();
    const row = page.getByRole('row', { name: new RegExp(machine) });
    await expect(row).toContainText('Online');
    await expect(row).toContainText('Intermittent');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await page.goto('/notes');
    await page.getByLabel('Filter the notes').fill(word);
    await page.getByRole('link', { name: `What did we decide about ${word}?` }).click();
    await expect(page.getByText('We kept the cache in memory.')).toBeVisible();
    await expect(page.getByText('This note is not edited here')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Edit', exact: true })).toBeDisabled();

    // A person gives the conversation a title of their own, without collecting it again: the note, the tree and the search follow.
    await expect(page.getByText('the first sentence of the conversation')).toBeVisible();
    await page.getByRole('button', { name: 'Change the title' }).click();
    await page.getByRole('textbox', { name: 'Title' }).fill(`Decision about the cache ${word}`);
    await page.getByRole('button', { name: 'Save the title' }).click();
    await expect(page.getByText('typed by a person')).toBeVisible();
    await expect(page.getByRole('heading', { level: 1, name: `Decision about the cache ${word}` })).toBeVisible();
    await expect(page.getByRole('link', { name: `Decision about the cache ${word}` })).toBeVisible();
  });

  test('a call of more than four megabytes to the MCP endpoint is refused by the server', async ({
    playwright,
    baseURL,
  }) => {
    const api = await signedInRequest(playwright, baseURL ?? '');
    const account = await api.post('/api/v1/accounts', {
      data: { name: unique('big'), kind: 'Service', role: 'Assistant' },
    });
    const key = await api.post(`/api/v1/accounts/${(await account.json()).id}/keys`, { data: { name: 'e2e' } });
    const assistant = await playwright.request.newContext({
      baseURL,
      extraHTTPHeaders: { 'X-Api-Key': (await key.json()).secret, Accept: 'application/json, text/event-stream' },
    });

    const refused = await assistant.post('/mcp', {
      data: {
        jsonrpc: '2.0',
        id: 1,
        method: 'tools/call',
        params: { name: 'search', arguments: { query: 'x'.repeat(5 * 1024 * 1024) } },
      },
    });

    // The only bound on the text that a tool may be given (a note is written whole): the real server enforces it, the test server of the integration tests cannot.
    expect(refused.status()).toBe(413);
  });

  test('an assistant asks for a machine over MCP, a person approves the request, and the code then works', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const machine = unique('asked');
    const api = await signedInRequest(playwright, baseURL ?? '');
    const account = await api.post('/api/v1/accounts', {
      data: { name: unique('assistant'), kind: 'Service', role: 'Assistant' },
    });
    expect(account.status()).toBe(201);
    const key = await api.post(`/api/v1/accounts/${(await account.json()).id}/keys`, { data: { name: 'e2e' } });
    // What an MCP client sends: the transport answers as JSON or as an event stream with the answer in it.
    const assistant = await playwright.request.newContext({
      baseURL,
      extraHTTPHeaders: { 'X-Api-Key': (await key.json()).secret, Accept: 'application/json, text/event-stream' },
    });
    const asked = await assistant.post('/mcp', {
      data: {
        jsonrpc: '2.0',
        id: 1,
        method: 'tools/call',
        params: { name: 'request_collector_enrolment', arguments: { machine, kind: 'always-on' } },
      },
    });
    const body = await asked.text();
    const answer = JSON.parse(
      asked.headers()['content-type']?.includes('text/event-stream')
        ? (body
            .split('\n')
            .find((line) => line.startsWith('data:'))
            ?.slice('data:'.length) ?? '')
        : body,
    ) as { result: { content: { text: string }[] } };
    const reply = JSON.parse(answer.result.content[0].text) as { code: string; state: string };
    expect(reply.state).toBe('pending');
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    expect((await anonymous.post('/api/v1/ingest/enrol', { data: { code: reply.code, machine } })).status()).toBe(400);

    // The request waits for a person, who approves it in the interface.
    await signIn(page, '/machines');
    const request = page.getByRole('row', { name: new RegExp(machine) });
    await expect(request).toContainText('Waiting for approval');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await request.getByRole('button', { name: `Approve the request for ${machine}` }).click();
    await expect(request).toContainText('Approved, code not used yet');

    expect((await anonymous.post('/api/v1/ingest/enrol', { data: { code: reply.code, machine } })).status()).toBe(200);
    await page.reload();
    await expect(page.getByRole('row', { name: new RegExp(machine) })).toContainText('Waiting for its first contact');
  });

  test('a computer that asks to be linked is approved by a person who names it, and then gets its key once and shows in the machines', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const machine = unique('linked');
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    const started = await anonymous.post('/api/v1/ingest/pair', { data: { hostname: 'Gaming PC' } });
    expect(started.status()).toBe(201);
    const { userCode, deviceCode, verificationUrl } = (await started.json()) as {
      userCode: string;
      deviceCode: string;
      verificationUrl: string;
    };
    expect(new URL(verificationUrl).pathname).toBe('/link');
    const poll = async () => (await anonymous.post('/api/v1/ingest/pair/poll', { data: { deviceCode } })).json();
    expect((await poll()).state).toBe('pending');

    // The person follows the address the computer shows, signs in, checks the name it gives itself, and names it.
    await signIn(page, `/link?code=${encodeURIComponent(userCode)}`);
    await expect(page.getByText('Gaming PC')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await page.getByLabel(/Code of this request/).fill(userCode);
    await page.getByLabel('Name in this Mnemarr').fill(machine);
    await page.getByLabel('Kind').selectOption('always-on');
    await page.getByRole('button', { name: 'Link this computer' }).click();
    await expect(page.getByText(`Linked as ${machine}`)).toBeVisible();

    const answer = await poll();
    expect(answer).toMatchObject({ state: 'approved', machine, kind: 'always-on' });
    expect(answer.key).toBeTruthy();
    expect((await anonymous.post('/api/v1/ingest/pair/poll', { data: { deviceCode } })).status()).toBe(400);
    const key = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Api-Key': answer.key } });
    expect((await key.post('/api/v1/ingest/heartbeat', { data: { version: '0.0.0', pendingLines: 0 } })).ok()).toBe(
      true,
    );

    await page.getByRole('link', { name: 'See the machines' }).click();
    await expect(page.getByRole('row', { name: new RegExp(machine) })).toContainText('Always on');
  });

  test('a computer that is waiting to be linked shows in the machines, and a person can refuse it', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    const host = unique('refused-pc');
    const { deviceCode } = (await (
      await anonymous.post('/api/v1/ingest/pair', { data: { hostname: host } })
    ).json()) as {
      deviceCode: string;
    };

    await signIn(page, '/machines');
    await page.getByRole('link', { name: `Review the request of ${host}` }).click();
    await page.getByRole('button', { name: 'This is not my computer' }).click();
    await expect(page.getByText('Refused.')).toBeVisible();

    const answer = await (await anonymous.post('/api/v1/ingest/pair/poll', { data: { deviceCode } })).json();
    expect(answer.state).toBe('rejected');
    expect(answer.key).toBeNull();
  });

  test('the same computer that is linked again under another name is the machine it was: renamed, with what it sent, and nothing twice', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const first = unique('typo');
    const second = unique('right');
    const computerId = createHash('sha256').update(randomUUID()).digest('hex');
    const admin = await signedInRequest(playwright, baseURL ?? '');
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    const code = (
      (await (await admin.post('/api/v1/enrolments', { data: { machine: first, kind: 'intermittent' } })).json()) as {
        code: string;
      }
    ).code;
    const joined = (await (
      await anonymous.post('/api/v1/ingest/enrol', { data: { code, machine: first, computerId } })
    ).json()) as { key: string };
    expect(joined.key).toBeTruthy();
    const line = JSON.stringify({
      type: 'user',
      timestamp: '2026-11-04T14:03:00Z',
      message: { role: 'user', content: 'How do I rotate the tokens?' },
    });
    const batch = (machine: string) => ({
      format: 'claude-code',
      machine,
      application: 'Mnemarr',
      session: `s-${first}`,
      from: 0,
      lines: [line],
    });
    // The same computer asks to be linked again, and a person names it differently.
    const started = (await (
      await anonymous.post('/api/v1/ingest/pair', { data: { hostname: 'Gaming PC', computerId } })
    ).json()) as { userCode: string; deviceCode: string };
    await signIn(page, `/link?code=${encodeURIComponent(started.userCode)}`);
    await expect(page.getByText(new RegExp(`says it is the machine ${first}`))).toBeVisible();
    await page.getByLabel(/Code of this request/).fill(started.userCode);
    await page.getByLabel(/To take over the machine/).fill(first);
    await page.getByLabel('Name in this Mnemarr').fill(second);
    await page.getByRole('button', { name: 'Link this computer' }).click();
    await expect(page.getByText(`Linked as ${second}`)).toBeVisible();
    const answer = await (
      await anonymous.post('/api/v1/ingest/pair/poll', { data: { deviceCode: started.deviceCode } })
    ).json();
    expect(answer).toMatchObject({ state: 'approved', machine: second });

    await page.getByRole('link', { name: 'See the machines' }).click();
    await expect(page.getByRole('rowheader', { name: second, exact: true })).toBeVisible();
    await expect(page.getByRole('rowheader', { name: first, exact: true })).toHaveCount(0);
    const renewed = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Api-Key': answer.key } });
    expect((await renewed.post('/api/v1/ingest/conversations', { data: batch(second) })).ok()).toBe(true);
    await page.reload();
    await expect(page.getByRole('row', { name: new RegExp(second) })).toContainText('1');
  });

  test('a person merges a name into a machine without doubling a conversation, then deletes a machine with what it sent, after being asked', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const ghost = unique('ghost');
    const machine = unique('pc');
    const admin = await signedInRequest(playwright, baseURL ?? '');
    const anonymous = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Mnemarr-Request': '1' } });
    const line = JSON.stringify({
      type: 'user',
      timestamp: '2026-11-04T14:03:00Z',
      message: { role: 'user', content: 'How do I rotate the tokens?' },
    });
    async function join(name: string, session: string) {
      const code = (
        (await (await admin.post('/api/v1/enrolments', { data: { machine: name, kind: 'intermittent' } })).json()) as {
          code: string;
        }
      ).code;
      const joined = (await (
        await anonymous.post('/api/v1/ingest/enrol', { data: { code, machine: name } })
      ).json()) as { key: string };
      const key = await playwright.request.newContext({ baseURL, extraHTTPHeaders: { 'X-Api-Key': joined.key } });
      expect(
        (
          await key.post('/api/v1/ingest/conversations', {
            data: { format: 'claude-code', machine: name, application: 'Mnemarr', session, from: 0, lines: [line] },
          })
        ).ok(),
      ).toBe(true);
    }
    await join(ghost, `shared-${ghost}`);
    await join(machine, `shared-${ghost}`);
    expect((await admin.post(`/api/v1/collectors/${ghost}/remove`)).status()).toBe(204);

    await signIn(page, '/machines');
    const row = (name: string) => page.getByRole('row', { name: new RegExp(`^${name}`) });
    await expect(row(ghost)).toContainText('No longer enrolled');
    await page.getByRole('button', { name: `Manage ${ghost}` }).click();
    await page.getByLabel('Merge into').selectOption(machine);
    await page.getByRole('button', { name: 'Merge', exact: true }).click();
    await expect(page.getByRole('rowheader', { name: ghost, exact: true })).toHaveCount(0);
    await expect(row(machine)).toContainText('1');

    await page.getByRole('button', { name: `Manage ${machine}` }).click();
    await page.getByRole('button', { name: `Delete the machine ${machine} with its conversations` }).click();
    await expect(page.getByText(/This cannot be undone/)).toBeVisible();
    await page.getByRole('button', { name: `Delete ${machine} and its conversations now` }).click();
    await expect(page.getByRole('rowheader', { name: machine, exact: true })).toHaveCount(0);
  });

  test('an operator writes notes: creates one, edits it, links to it, renames it and the link follows, removes it', async ({
    page,
    playwright,
    baseURL,
  }, testInfo) => {
    const name = unique('write');
    const api = await signedInRequest(playwright, baseURL ?? '');
    const folder = `/work/${testInfo.project.name}`;
    const created = await api.post('/api/v1/sources', {
      data: { name, kind: 'Knowledge', mode: 'ReadWrite', path: folder },
    });
    expect(created.status()).toBe(201);
    await signIn(page, '/notes');

    // A new note, in a source that is open for writing.
    await page.getByText('New note', { exact: true }).click();
    const form = page.getByRole('form', { name: 'New note' });
    await form.getByLabel('Source').selectOption({ label: name });
    await form.getByLabel('Path').fill(`${name}/First.md`);
    await form.getByRole('button', { name: 'Create note' }).click();
    await expect(page.getByText(`${name} · ${name}/First.md`)).toBeVisible();

    // Edit it: the whole text, with a preview before saving.
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page
      .getByRole('textbox', { name: 'Note text' })
      .fill('# First\n\nBodies of water.\n\n## Part One\n\nDeep words.\n');
    await page.getByRole('button', { name: 'Preview' }).click();
    await expect(page.getByRole('region', { name: 'Preview' }).getByText('Bodies of water.')).toBeVisible();
    await page.getByRole('button', { name: 'Save' }).click();
    await expect(page.getByRole('textbox', { name: 'Note text' })).toHaveCount(0);
    await expect(page.getByText('Bodies of water.')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Part One' })).toHaveAttribute('id', 'part-one');

    // A second note that links to the first one, by a heading.
    await page.getByText('New note', { exact: true }).click();
    const second = page.getByRole('form', { name: 'New note' });
    await second.getByLabel('Source').selectOption({ label: name });
    await second.getByLabel('Path').fill(`${name}/Second.md`);
    await second.getByRole('button', { name: 'Create note' }).click();
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    await page.getByRole('textbox', { name: 'Note text' }).fill('# Second\n\nSee [[First#Part One]].\n');
    await page.getByRole('button', { name: 'Save' }).click();
    await expect(page.getByRole('link', { name: 'First#Part One' })).toBeVisible();

    // Rename the first note: the link in the second follows.
    await page.getByRole('link', { name: 'First', exact: true }).first().click();
    await page.getByRole('button', { name: 'Rename', exact: true }).click();
    await page.getByLabel('New path').fill(`${name}/Renamed.md`);
    await page.getByRole('form', { name: 'Rename' }).getByRole('button', { name: 'Rename' }).click();
    await expect(page.getByText(`${name} · ${name}/Renamed.md`)).toBeVisible();
    // The folder is shared by the sources of the earlier attempts of this test: only the backlink of this attempt's source counts.
    await expect(page.getByRole('region', { name: 'Backlinks' }).locator(`a[href*="${name}"]`)).toHaveText('Second');
    const id = (await created.json()).id as string;
    const link = await api.get(`/api/v1/notes/${id}/${name}/Second.md`);
    expect((await link.json()).raw).toContain('[[Renamed#Part One]]');

    // Remove it: asked twice, then gone.
    await page.getByRole('button', { name: 'Remove', exact: true }).click();
    await page.getByRole('button', { name: /Confirm: remove/ }).click();
    await expect(page.getByText(`${name} · ${name}/Renamed.md`)).toHaveCount(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // Clean up what the test declared.
    await api.delete(`/api/v1/sources/${id}`);
    await api.dispose();
  });

  test('a person keeps an idea: adds it, changes its card, moves it through its life, reads its file, and an assistant adds one that shows on the page', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const title = unique('Idea');
    const api = await signedInRequest(playwright, baseURL ?? '');
    await signIn(page, '/');

    // The Incubator is in the menu; a new idea is made from its title.
    await page.getByRole('navigation', { name: 'Main menu' }).getByRole('link', { name: 'Incubator' }).click();
    await page.getByRole('button', { name: 'New idea' }).click();
    await page.getByRole('textbox', { name: 'Title' }).fill(title);
    await page.getByRole('combobox', { name: 'Theme' }).fill('Journeys');
    await page.getByRole('button', { name: 'New idea' }).last().click();
    await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible();

    // Its card: a pitch and a summary, saved, with the confirmation that stays.
    await page.getByRole('textbox', { name: 'Pitch' }).fill('Said in one sentence.');
    await page.getByRole('textbox', { name: /^Summary/ }).fill('A few lines about it.');
    await page.getByRole('button', { name: 'Save' }).click();
    await expect(page.getByRole('status')).toHaveText('Saved.');

    // Its life: a status moves it on, and the history says so.
    await page.getByRole('button', { name: 'Move to Exploring' }).click();
    await expect(page.getByText(/idea → exploring/)).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // A file of its folder opens in the notes reader.
    const slug = page.url().split('/').pop() ?? '';
    const written = await api.put(`/api/v1/ideas/${slug}/files/spec.md`, {
      data: { content: '# The spec\n\nWhat it will do.\n' },
    });
    expect(written.status()).toBe(200);
    await page.reload();
    await page.getByRole('link', { name: 'spec.md' }).click();
    await expect(page.getByRole('heading', { name: 'The spec' })).toBeVisible();

    // The list shows it with its theme, and its summary is one press away.
    await page.goto('/incubator');
    const line = page.getByRole('listitem').filter({ hasText: title });
    await expect(line.getByText('Exploring')).toBeVisible();
    await line.getByRole('button', { name: `Summary of ${title}` }).click();
    await expect(line.getByText('A few lines about it.')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // An assistant adds one through the tools, with a key: it shows on the page.
    const account = await api.post('/api/v1/accounts', {
      data: { name: unique('ideas-bot'), kind: 'Service', role: 'Assistant' },
    });
    const key = await api.post(`/api/v1/accounts/${(await account.json()).id}/keys`, { data: { name: 'ideas' } });
    const secret = (await key.json()).secret as string;
    const assistantTitle = unique('From an assistant');
    const call = await api.post('/mcp', {
      headers: { 'X-Api-Key': secret, Accept: 'application/json, text/event-stream' },
      data: {
        jsonrpc: '2.0',
        id: 1,
        method: 'tools/call',
        params: { name: 'create_idea', arguments: { title: assistantTitle, theme: 'Journeys' } },
      },
    });
    expect(call.status()).toBe(200);
    await page.goto('/incubator');
    await expect(page.getByRole('link', { name: assistantTitle })).toBeVisible();

    // Clean up what the test made: the ideas, as a person would.
    for (const idea of [
      slug,
      (await (await api.get('/api/v1/ideas')).json()).ideas.find((i: { title: string }) => i.title === assistantTitle)
        .slug as string,
    ]) {
      expect((await api.delete(`/api/v1/ideas/${idea}`)).status()).toBe(204);
    }
    await api.dispose();
  });

  test('a person reads the notes: the tree, a rendered note, a wikilink to another source, and the backlinks', async ({
    page,
  }) => {
    // The sources of the stack come from its configuration file and are scanned on a timer: index them now, as an operator would.
    await signIn(page, '/sources');
    for (const name of ['seeded', 'memory']) {
      const row = page.getByRole('row', { name: new RegExp(name) });
      await row.getByRole('button', { name: `Index now for ${name}` }).click();
      await expect(row.getByRole('status')).toBeVisible();
    }
    await page.goto('/notes');

    // The tree shows every source at once. The folder of this note is also declared by another journey, in parallel: this one reads the source the
    // stack's file describes.
    const tree = page.getByRole('navigation', { name: 'Notes' });
    await tree.getByRole('listitem', { name: 'seeded' }).getByRole('link', { name: 'Docker' }).click();
    await expect(page.getByRole('heading', { name: 'Docker' })).toBeVisible();
    await expect(page.getByText('An image is made of read-only layers')).toBeVisible();
    await expect(
      page.getByRole('region', { name: 'Backlinks' }).getByRole('link', { name: 'A decision' }),
    ).toBeVisible();
    // A Mermaid diagram is drawn in the real browser, under the real Content-Security-Policy, as an image.
    const diagram = page.getByRole('img', { name: 'Diagram' });
    await expect(diagram).toBeVisible();
    expect(await diagram.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);
    expect(await diagram.getAttribute('src')).toMatch(/^data:image\/svg\+xml/);
    // A formula is drawn by KaTeX under the same policy, with its fonts, in the sentence and as a block; a price with dollars stays text.
    const article = page.getByRole('article');
    await expect(article.locator('.katex-display')).toHaveCount(1);
    await expect(article.locator('.katex').first()).toBeVisible();
    await expect(article.getByText('costs $5 or $10 of disk')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    await page.getByRole('article').getByRole('link', { name: 'decision', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'A decision' })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Backlinks' }).getByRole('link', { name: 'Docker' })).toBeVisible();
  });

  test('a person reads a course the way Obsidian shows it: the courses only, panels that open, close and resize like those of an editor, links that stay there, and drawers on a tablet', async ({
    page,
  }) => {
    await signIn(page, '/sources');
    for (const name of ['seeded', 'memory']) {
      const row = page.getByRole('row', { name: new RegExp(name) });
      await row.getByRole('button', { name: `Index now for ${name}` }).click();
      await expect(row.getByRole('status')).toBeVisible();
    }
    await page.getByRole('navigation', { name: 'Main menu' }).getByRole('link', { name: 'Courses' }).click();

    // Only the knowledge vaults are in the tree: the memory is not a course.
    const tree = page.getByRole('navigation', { name: 'Notes' });
    await expect(tree.getByRole('listitem', { name: 'seeded' })).toBeVisible();
    await expect(tree.getByRole('listitem', { name: 'memory' })).toHaveCount(0);
    await tree.getByRole('listitem', { name: 'seeded' }).getByRole('link', { name: 'Docker' }).click();
    await expect(page).toHaveURL(/\/courses\?source=/);

    // The panels are opened and shut from a bar that stays in view; the outline is beside the note, a click leads to the heading, and the backlinks are there too (not under the text).
    const bar = page.getByRole('toolbar', { name: 'Panels' });
    await expect(bar.getByRole('button', { name: 'Files' })).toHaveAttribute('aria-pressed', 'true');
    await bar.getByRole('button', { name: 'Outline' }).click();
    const side = page.getByRole('complementary', { name: 'About the note' });
    await side.getByRole('navigation', { name: 'On this page' }).getByRole('link', { name: 'Images' }).click();
    await expect(page).toHaveURL(/#images$/);
    await expect(
      side.getByRole('region', { name: 'Backlinks' }).getByRole('link', { name: 'A decision' }),
    ).toBeVisible();
    await expect(page.getByRole('article').getByRole('region', { name: 'Backlinks' })).toHaveCount(0);
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // A panel is made wider by dragging its edge, with the mouse as with the keyboard.
    const splitter = page.getByRole('separator', { name: 'Resize the files' });
    const before = Number(await splitter.getAttribute('aria-valuenow'));
    const box = await splitter.boundingBox();
    if (!box) {
      throw new Error('the edge of the panel has no box');
    }
    await page.mouse.move(box.x + box.width / 2, box.y + 40);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width / 2 + 80, box.y + 40, { steps: 5 });
    await page.mouse.up();
    expect(Number(await splitter.getAttribute('aria-valuenow'))).toBeGreaterThan(before + 40);
    await splitter.focus();
    await page.keyboard.press('Home');
    await expect(splitter).toHaveAttribute('aria-valuenow', '200');

    // The main menu folds from the header, and comes back.
    const menu = page.getByRole('navigation', { name: 'Main menu' });
    await page.getByRole('button', { name: 'Hide the menu' }).click();
    await expect(menu).toBeHidden();
    await page.getByRole('button', { name: 'Show the menu' }).click();
    await expect(menu).toBeVisible();

    // A link to another note keeps the person in the courses.
    await page.getByRole('article').getByRole('link', { name: 'decision', exact: true }).click();
    await expect(page).toHaveURL(/\/courses\?source=/);
    await expect(page.getByRole('heading', { name: 'A decision' })).toBeVisible();

    // On a tablet held upright the panels are drawers over the note: shut at first, opened from the bar, and shut by a tap on the page behind.
    await page.setViewportSize({ width: 834, height: 1194 });
    await expect(tree).toBeHidden();
    await bar.getByRole('button', { name: 'Files' }).click();
    await expect(tree).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    await page.getByRole('button', { name: 'Close the panel' }).click();
    await expect(tree).toBeHidden();
    await bar.getByRole('button', { name: 'Files' }).click();
    await tree.getByRole('listitem', { name: 'seeded' }).getByRole('link', { name: 'Docker' }).click();
    await expect(tree).toBeHidden();
    await bar.getByRole('button', { name: 'Outline' }).click();
    await page.getByRole('navigation', { name: 'On this page' }).getByRole('link', { name: 'Images' }).click();
    await expect(page.getByRole('complementary', { name: 'About the note' })).toBeHidden();
    expect(await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)).toBe(
      false,
    );
  });

  test('a person dictates to the chat on a phone: the text lands in the field and is not sent', async ({ page }) => {
    await signIn(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.getByRole('button', { name: 'Chat' }).click();
    const panel = page.getByRole('complementary', { name: 'Chat' });

    // The browser's fake microphone is recorded for a second, sent to Mnemarr, then to the stack's transcription service.
    await panel.getByRole('button', { name: 'Dictate' }).click();
    const stop = panel.getByRole('button', { name: /^Stop \d+:\d\d$/ });
    // A recording must last a moment to hold any sound: the clock of the button reaching a second is that moment.
    await expect(stop).toHaveText(/Stop 0:0[1-9]/, { timeout: 10_000 });
    await stop.click();

    await expect(panel.getByLabel('Your message')).toHaveValue('Put this idea in the incubator.');
    await expect(panel.getByRole('button', { name: 'Dictate' })).toBeEnabled();
    // Nothing was sent: the conversation holds no message.
    await expect(panel.getByRole('log', { name: 'Conversation' })).not.toContainText('Put this idea in the incubator.');
    expect((await new AxeBuilder({ page }).include('aside').analyze()).violations).toEqual([]);
  });

  test('the configuration file given at start is applied: its sources are managed and cannot be changed by hand', async ({
    page,
  }) => {
    await signIn(page, '/sources');

    const memory = page.getByRole('region', { name: 'Memory vault' });
    await expect(memory.getByRole('row', { name: /memory/ }).getByText('Managed by configuration')).toBeVisible();
    await expect(memory.getByRole('button', { name: /Change/ })).toHaveCount(0);
    await expect(memory.getByRole('alert')).toHaveCount(0);
    const seeded = page.getByRole('region', { name: 'Knowledge vaults' }).getByRole('row', { name: /seeded/ });
    await expect(seeded.getByText('Managed by configuration')).toBeVisible();
    await expect(seeded.getByRole('button', { name: 'Delete' })).toHaveCount(0);

    const card = page.getByRole('region', { name: 'Configuration as code' });
    await expect(card.getByLabel('Current configuration (YAML)')).toHaveValue(/seeded/);
    await card.getByLabel('Configuration to apply (YAML)').fill('knowledge: []');
    await card.getByRole('button', { name: 'Preview' }).click();
    await expect(card.getByText('Remove Knowledge seeded')).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  });

  test('an administrator names the lab and gives it a logo and the menu shows them at its bottom, for everyone', async ({
    page,
    playwright,
    baseURL,
  }) => {
    const lab = unique('lab');
    const logo = Buffer.from(
      'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
      'base64',
    );
    const admin = await signedInRequest(playwright, baseURL ?? '');
    try {
      await signIn(page, '/settings');
      const card = page.getByRole('region', { name: 'Identity' });
      await card.getByLabel('Name', { exact: true }).fill(lab);
      await card.getByLabel('Color of the version').fill('#3ee0c5');
      await card.locator('input[type=file]').setInputFiles({ name: 'lab.png', mimeType: 'image/png', buffer: logo });
      await card.getByRole('button', { name: 'Save the identity' }).click();
      await expect(card.getByText('Saved.')).toBeVisible();

      // At the bottom of the menu, with the version, and still there after a reload.
      await page.reload();
      const badge = page.locator('aside').getByTitle(lab);
      await expect(badge.getByText(lab)).toBeVisible();
      await expect(badge.getByText(/^v/)).toHaveCSS('color', 'rgb(62, 224, 197)');
      const image = badge.getByRole('img', { name: lab });
      await expect(image).toBeVisible();
      expect(await image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBe(1);
      const sidebar = await page.locator('aside').boundingBox();
      const place = await badge.boundingBox();
      expect((place?.y ?? 0) + (place?.height ?? 0)).toBeLessThanOrEqual((sidebar?.y ?? 0) + (sidebar?.height ?? 0));

      // A refused image says why, and the logo stays.
      await card
        .locator('input[type=file]')
        .setInputFiles({ name: 'x.png', mimeType: 'image/png', buffer: Buffer.from('not a png') });
      await card.getByRole('button', { name: 'Save the identity' }).click();
      await expect(card.getByRole('alert')).toContainText('not a valid png');
      expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    } finally {
      await admin.delete('/api/v1/identity/logo');
      await admin.put('/api/v1/identity', { data: { name: '', colors: { name: '', version: '' } } });
    }
  });
});
