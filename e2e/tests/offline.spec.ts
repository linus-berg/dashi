import { expect, test, type APIRequestContext } from '@playwright/test';
import { settled, shoot, watch } from './helpers';

// Phases of e2e/offline.sh, which changes the network between them. Run on an
// --internal network: nothing here can reach the internet.
test.skip(!process.env.DASHI_OFFLINE, 'needs e2e/offline.sh');
test.describe.configure({ mode: 'serial' });

interface Status {
  services: Record<string, { state: string; error: string | null } | undefined>;
  links: Record<string, { state: string } | undefined>;
  domains: Record<string, { state: string; error: string | null } | undefined>;
  config: { valid: boolean; revision: string; problems: unknown[] };
}

const status = async (request: APIRequestContext) =>
  (await (await request.get('/api/status')).json()) as Status;

/** Polls the status until `check` holds; returns the seconds it took. */
async function waitFor(
  request: APIRequestContext,
  check: (s: Status) => boolean,
  timeoutSeconds = 90,
) {
  const start = Date.now();
  for (;;) {
    const current = await status(request);
    if (check(current)) {
      return (Date.now() - start) / 1000;
    }
    if (Date.now() - start > timeoutSeconds * 1000) {
      throw new Error(`timed out: ${JSON.stringify(current, null, 1)}`);
    }
    await new Promise(resolve => setTimeout(resolve, 500));
  }
}

const SERVICES = [
  'npm-registry',
  'nuget-server',
  'plugin-repository',
  'container-registry',
  'chart-repository',
  'git-mirror',
  'file-archive',
];
const LINKS = ['cyberchef', 'draw-io', 'excalidraw', 'it-tools'];

test('phase up: everything is up and the UI works offline', async ({
  page,
  request,
}, info) => {
  await waitFor(
    request,
    s =>
      SERVICES.every(id => s.services[id]?.state === 'up') &&
      LINKS.every(id => s.links[id]?.state === 'up'),
  );
  const current = await status(request);
  console.log(
    'services:',
    SERVICES.map(id => `${id}=${current.services[id]?.state}`).join(' '),
  );
  console.log(
    'links:',
    Object.entries(current.links).map(([id, t]) => `${id}=${t?.state}`).join(' '),
  );
  const problems = await watch(page);
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/?q=https://registry.npmjs.org/express');
  await settled(page);
  await expect(page.locator('.dashi-route')).toContainText('npm registry');
  await expect(page.locator('.dashi-route')).toContainText('Up');
  await shoot(page, info, 'offline-home');
  expect(problems).toEqual([]);
});

test('phase machine: check my machine is green for mirrored domains and red for one that is not served', async ({
  page,
  request,
}, info) => {
  const catalog = (await (await request.get('/api/catalog')).json()) as {
    domains: Array<{ id: string; probe: string | null }>;
  };
  const origins = catalog.domains
    .filter(d => d.probe)
    .map(d => new URL(d.probe ?? '').origin);
  // The probes go to the spoofed domains, and nowhere else.
  const problems = await watch(page, origins);
  await page.goto('/setup');
  await settled(page);
  await page.getByRole('button', { name: 'Check my machine' }).click();
  const results = page.locator('.dashi-machine-results li');
  await expect(page.getByText(/of \d+ domains reachable/)).toBeVisible({
    timeout: 60_000,
  });
  await expect(page.locator('.dashi-machine-results')).not.toContainText(
    'Checking…',
    { timeout: 60_000 },
  );
  const rows = await results.allInnerTexts();
  console.log(rows.map(r => r.replace(/\s+/g, ' ')).join('\n'));
  const row = (id: string) => rows.find(r => r.startsWith(id)) ?? '';
  expect(row('registry.npmjs.org')).toContain('Reachable');
  expect(row('api.nuget.org')).toContain('Reachable');
  expect(row('ghcr.io')).toContain('Reachable');
  // dl.k8s.io has no network alias: nothing answers it.
  expect(row('dl.k8s.io')).toContain('Unreachable');
  await shoot(page, info, 'offline-setup-checked');
  await page.goto('/domains');
  await settled(page);
  await shoot(page, info, 'offline-domains');
  expect(problems).toEqual([]);
});

test('phase stopped: a stopped service turns down', async ({ request }) => {
  const seconds = await waitFor(
    request,
    s => s.services['chart-repository']?.state === 'down',
  );
  const current = await status(request);
  // e2e/offline.sh measures how long it took; here the reason is checked.
  console.log(`chart-repository: ${current.services['chart-repository']?.error}`);
  expect(seconds).toBeLessThan(Number(process.env.DASHI_INTERVAL ?? 5) + 6);
  expect(current.services['chart-repository']?.error).toMatch(/^(DNS|connection failed)/);
});

test('phase started: a started service turns up again', async ({ request }) => {
  const seconds = await waitFor(request, s => s.services['chart-repository']?.state === 'up');
  console.log(`chart-repository up (${seconds.toFixed(1)} s after the browser started)`);
  expect(seconds).toBeLessThan(Number(process.env.DASHI_INTERVAL ?? 5) + 6);
});

test('phase alias: a domain whose alias was removed is down from Dashi', async ({
  request,
}) => {
  const seconds = await waitFor(
    request,
    s => s.domains['nodejs.org']?.state === 'down',
  );
  const current = await status(request);
  console.log(
    `nodejs.org (${seconds.toFixed(1)} s): ${current.domains['nodejs.org']?.error}`,
  );
  expect(current.domains['nodejs.org']?.error).toMatch(/^DNS: nodejs.org does not resolve/);
  expect(current.domains['repo.maven.apache.org']?.state).toBe('up');
});

test('phase edit: an edited config shows up without a restart', async ({
  page,
}) => {
  await page.goto('/');
  await settled(page);
  await expect(page.locator('.dashi-brand')).toContainText('Developer services');
  // e2e/offline.sh edits the title a few seconds after this phase starts.
  await expect(page.locator('.dashi-brand')).toContainText(
    'Developer services (edited)',
    { timeout: 60_000 },
  );
});

test('phase invalid: an invalid edit shows on the status page and leaves the old config live', async ({
  page,
  request,
}, info) => {
  await waitFor(request, s => !s.config.valid);
  await page.goto('/status');
  await settled(page);
  await expect(page.getByText(/The last edit has \d+ problems?/)).toBeVisible();
  await expect(page.locator('.dashi-problems')).toContainText('unknown key');
  await expect(page.locator('.dashi-brand')).toContainText(
    'Developer services (edited)',
  );
  await shoot(page, info, 'offline-status-invalid');
});
