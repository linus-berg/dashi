import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { THEME_STORAGE_KEY } from '../lib/theme';
import * as fixtures from './fixtures';
import { mockApi, renderApp, urlOf } from './render';

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('home', () => {
  it('shows the notice, ecosystems by category with their state, and links', async () => {
    mockApi();
    renderApp('/');
    expect(
      await screen.findByRole('heading', { name: 'Does it work here?' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Maintenance Thursday.',
    );
    expect(
      screen.getByRole('heading', { name: 'Package registries' }),
    ).toBeInTheDocument();
    // One of npm's two domains is down: partly down, written out.
    const npm = await screen.findByRole('link', { name: 'npm, partly down' });
    expect(within(npm).getByText('registry.npmjs.org')).toBeInTheDocument();
    expect(within(npm).getByText('Partly down')).toBeInTheDocument();
    const nuget = screen.getByRole('link', { name: 'NuGet, down' });
    expect(within(nuget).getByText('Down')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'CyberChef, up' })).toHaveAttribute(
      'href',
      'https://cyberchef.corp.example/',
    );
  });

  it('points first-time visitors to setup until dismissed', async () => {
    const user = userEvent.setup();
    mockApi();
    renderApp('/');
    expect(await screen.findByText('New on this network?')).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Dismiss' }));
    expect(screen.queryByText('New on this network?')).toBeNull();
    expect(localStorage.getItem('dashi.setup-hint')).toBe('dismissed');
  });
});

describe('resolver', () => {
  it('shows which service answers a pasted address', async () => {
    const user = userEvent.setup();
    const fetchMock = mockApi();
    renderApp('/');
    const input = await screen.findByRole('textbox', {
      name: 'Address to check',
    });
    await user.type(input, 'https://registry.npmjs.org/express');
    await user.click(screen.getByRole('button', { name: 'Check' }));
    expect(await screen.findByText('npm registry (Noodle)')).toBeVisible();
    expect(screen.getByText('npm setup and limits')).toHaveAttribute(
      'href',
      '/ecosystems/npm',
    );
    expect(
      fetchMock.mock.calls.some(([url]) =>
        urlOf(url).includes(
          '/api/resolve?q=https%3A%2F%2Fregistry.npmjs.org%2Fexpress',
        ),
      ),
    ).toBe(true);
  });

  it('offers the request link for what is not mirrored', async () => {
    const user = userEvent.setup();
    mockApi({ resolve: () => fixtures.notMirrored });
    renderApp('/');
    await user.type(
      await screen.findByRole('textbox', { name: 'Address to check' }),
      'pypi.org/simple/requests{Enter}',
    );
    const answer = (await screen.findByText('Not mirrored here')).closest(
      '.dashi-route',
    ) as HTMLElement;
    expect(
      // Blueprint's AnchorButton is a link styled and announced as a button.
      within(answer).getByRole('button', { name: 'Ask for it to be mirrored' }),
    ).toHaveAttribute('href', 'https://wiki.corp.example/request');
  });

  it('explains garbage', async () => {
    const user = userEvent.setup();
    mockApi({
      resolve: () => ({
        status: 400,
        error: "An address can't contain spaces.",
      }),
    });
    renderApp('/?q=not%20a%20url');
    expect(
      await screen.findByText("An address can't contain spaces."),
    ).toBeVisible();
    await user.clear(screen.getByRole('textbox', { name: 'Address to check' }));
    expect(screen.getByRole('button', { name: 'Check' })).toBeDisabled();
  });
});

describe('omnibar', () => {
  it('opens with Ctrl+K, finds an ecosystem and goes there', async () => {
    const user = userEvent.setup();
    mockApi();
    renderApp('/');
    await screen.findByRole('heading', { name: 'Does it work here?' });
    await user.keyboard('{Control>}k{/Control}');
    const search = await screen.findByRole('textbox', {
      name: 'Search or check an address',
    });
    await user.type(search, 'nuget');
    const option = await screen.findByRole('option', { name: /^NuGet/ });
    expect(option).toBeVisible();
    await user.keyboard('{Enter}');
    expect(
      await screen.findByRole('heading', { level: 1, name: 'NuGet' }),
    ).toBeVisible();
  });

  it('opens with / and answers a pasted address directly', async () => {
    const user = userEvent.setup();
    mockApi();
    renderApp('/links');
    await screen.findByRole('heading', { name: 'Tools & links' });
    await user.keyboard('/');
    const search = await screen.findByRole('textbox', {
      name: 'Search or check an address',
    });
    await user.click(search);
    await user.paste('https://registry.npmjs.org/express');
    expect(await screen.findByText('npm registry (Noodle)')).toBeVisible();
    await user.keyboard('{Enter}');
    expect(
      await screen.findByRole('heading', { level: 1, name: 'npm' }),
    ).toBeVisible();
  });
});

describe('copy buttons', () => {
  it('copy with the Clipboard API in a secure context', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn(() => Promise.resolve());
    vi.stubGlobal('isSecureContext', true);
    Object.defineProperty(navigator, 'clipboard', {
      configurable: true,
      value: { writeText },
    });
    mockApi();
    renderApp('/ecosystems/npm');
    await user.click(
      await screen.findByRole('button', { name: 'Copy registry.npmjs.org' }),
    );
    expect(writeText).toHaveBeenCalledWith('registry.npmjs.org');
    expect(await screen.findByText('Copied registry.npmjs.org')).toBeVisible();
  });

  it('fall back to execCommand over plain http', async () => {
    const user = userEvent.setup();
    vi.stubGlobal('isSecureContext', false);
    const execCommand = vi.fn(() => true);
    Object.defineProperty(document, 'execCommand', {
      configurable: true,
      value: execCommand,
    });
    mockApi();
    renderApp('/domains');
    await user.click(
      await screen.findByRole('button', { name: 'Copy 3 domains' }),
    );
    expect(execCommand).toHaveBeenCalledWith('copy');
    expect(await screen.findByText('Copied 3 domains')).toBeVisible();
  });
});

describe('theme', () => {
  it('toggles, applies to <body> for portals, and is remembered', async () => {
    const user = userEvent.setup();
    mockApi();
    const { unmount } = renderApp('/');
    await user.click(
      await screen.findByRole('button', { name: 'Use the dark theme' }),
    );
    expect(document.body).toHaveClass('bp6-dark');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    unmount();
    document.body.className = '';
    renderApp('/');
    expect(
      await screen.findByRole('button', { name: 'Use the light theme' }),
    ).toBeVisible();
    expect(document.body).toHaveClass('bp6-dark');
  });
});

describe('status page', () => {
  it('shows every check with its state, error and the config load', async () => {
    mockApi();
    renderApp('/status');
    expect(await screen.findByText('Config loaded')).toBeVisible();
    const services = screen.getByRole('heading', { name: 'Services' })
      .parentElement as HTMLElement;
    const nugget = within(services)
      .getByText('NuGet server (Nugget)')
      .closest('tr') as HTMLElement;
    expect(within(nugget).getByText('Down')).toBeVisible();
    expect(
      within(nugget).getByText('DNS: nuget.corp.example does not resolve'),
    ).toBeVisible();
    expect(
      screen.getByText("3 of 6 checks don't answer.", { exact: false }),
    ).toBeVisible();
  });

  it('shows the problems of an invalid edit', async () => {
    mockApi({
      status: {
        ...fixtures.status,
        config: {
          ...fixtures.status.config,
          valid: false,
          problems: [
            {
              path: 'services.noodle.url',
              line: 12,
              column: 10,
              message: "not an absolute http(s) URL: 'nope'",
            },
          ],
        },
      },
    });
    renderApp('/status');
    expect(
      await screen.findByText('The last edit has 1 problem'),
    ).toBeVisible();
    expect(screen.getByText('line 12, services.noodle.url')).toBeVisible();
    expect(screen.getByText(/still serves revision/)).toBeVisible();
  });

  it('refetches the catalog when the config revision changes', async () => {
    const fetchMock = mockApi({
      status: {
        ...fixtures.status,
        config: { ...fixtures.status.config, revision: 'rev2' },
      },
    });
    renderApp('/');
    await waitFor(() => {
      expect(
        fetchMock.mock.calls.filter(([url]) => url === '/api/catalog').length,
      ).toBeGreaterThan(1);
    });
  });
});

describe('check my machine', () => {
  it('requests every probe with no-cors and reports what answered', async () => {
    const user = userEvent.setup();
    const apiFetch = mockApi();
    const probes: RequestInit[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
        const url = urlOf(input);
        if (url.startsWith('https://')) {
          probes.push(init ?? {});
          return url.includes('yarnpkg')
            ? Promise.reject(new TypeError('Failed to fetch'))
            : Promise.resolve(new Response(null, { status: 200 }));
        }
        return apiFetch(input);
      }),
    );
    renderApp('/setup');
    await user.click(
      await screen.findByRole('button', { name: 'Check my machine' }),
    );
    expect(await screen.findByText('2 of 3 domains reachable')).toBeVisible();
    expect(probes).toHaveLength(3);
    expect(
      probes.every(p => p.mode === 'no-cors' && p.cache === 'no-store'),
    ).toBe(true);
    const yarn = screen.getAllByText('registry.yarnpkg.com').at(-1)
      ?.parentElement as HTMLElement;
    expect(within(yarn).getByText('Unreachable')).toBeVisible();
    await act(() => Promise.resolve());
  });
});

describe('ecosystem page', () => {
  it('shows domains, clients, setup, notes, limitations and the service', async () => {
    mockApi();
    renderApp('/ecosystems/npm');
    expect(
      await screen.findByRole('heading', { level: 1, name: 'npm' }),
    ).toBeVisible();
    expect(screen.getByText('Yarn classic')).toBeVisible();
    expect(
      screen.getByText('export NODE_EXTRA_CA_CERTS=/path/to/ca.crt'),
    ).toBeVisible();
    expect(screen.getByText('No accounts.')).toBeVisible();
    expect(
      screen.getByRole('button', { name: 'Request missing artifacts' }),
    ).toHaveAttribute('href', 'https://wiki.corp.example/request-npm');
    expect(screen.getByRole('button', { name: 'Open' })).toHaveAttribute(
      'href',
      'https://npm.corp.example/',
    );
    expect(
      screen.getByRole('textbox', {
        name: 'Package lookup (not available yet)',
      }),
    ).toBeDisabled();
  });

  it('says when an ecosystem does not exist', async () => {
    mockApi();
    renderApp('/ecosystems/pypi');
    expect(await screen.findByText('This bowl is empty')).toBeVisible();
  });
});
