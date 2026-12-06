import type { Catalog, Resolution, Status } from './types';

/** A failed API call, with the server's explanation when it gave one. */
export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

async function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(path, {
    headers: { Accept: 'application/json' },
    signal,
  });
  if (!response.ok) {
    let message = `${path} answered ${response.status}`;
    try {
      const body = (await response.json()) as { error?: string };
      if (body.error) {
        message = body.error;
      }
    } catch {
      // Not JSON: keep the generic message.
    }
    throw new ApiError(response.status, message);
  }
  return (await response.json()) as T;
}

export const fetchCatalog = (signal?: AbortSignal) =>
  getJson<Catalog>('/api/catalog', signal);

export const fetchStatus = (signal?: AbortSignal) =>
  getJson<Status>('/api/status', signal);

export const fetchResolution = (query: string, signal?: AbortSignal) =>
  getJson<Resolution>(
    `/api/resolve?q=${encodeURIComponent(query.trim())}`,
    signal,
  );
