import { render } from '@testing-library/react';
import { QueryClient } from '@tanstack/react-query';
import { vi } from 'vitest';
import type { Catalog, Resolution, Status } from '../api/types';
import { App } from '../App';
import { AppProviders } from '../AppProviders';
import * as fixtures from './fixtures';

interface Api {
  catalog?: Catalog;
  status?: Status;
  resolve?: (query: string) => Resolution | { status: number; error: string };
}

export const urlOf = (input: RequestInfo | URL): string =>
  typeof input === 'string'
    ? input
    : input instanceof URL
      ? input.href
      : input.url;

/** Answers Dashi's API from fixtures; returns the mock to inspect calls. */
export function mockApi(api: Api = {}) {
  const fetchMock = vi.fn((input: RequestInfo | URL) => {
    const url = new URL(urlOf(input), 'http://dashi.test');
    const json = (body: unknown, status = 200) =>
      Promise.resolve(
        new Response(JSON.stringify(body), {
          status,
          headers: { 'Content-Type': 'application/json' },
        }),
      );
    switch (url.pathname) {
      case '/api/catalog':
        return json(api.catalog ?? fixtures.catalog);
      case '/api/status':
        return json(api.status ?? fixtures.status);
      case '/api/resolve': {
        const answer = (api.resolve ?? (() => fixtures.mirrored))(
          url.searchParams.get('q') ?? '',
        );
        return 'error' in answer
          ? json({ error: answer.error }, answer.status)
          : json(answer);
      }
      default:
        return Promise.reject(new TypeError(`unexpected fetch ${url.href}`));
    }
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

export function renderApp(path = '/') {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <AppProviders client={client} initialPath={path}>
      <App />
    </AppProviders>,
  );
}
