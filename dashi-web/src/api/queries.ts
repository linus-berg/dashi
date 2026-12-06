import { useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { fetchCatalog, fetchResolution, fetchStatus } from './client';
import type { Catalog, Status } from './types';

const DEFAULT_INTERVAL_SECONDS = 20;

export const useCatalog = () =>
  useQuery({
    queryKey: ['catalog'],
    queryFn: ({ signal }) => fetchCatalog(signal),
    staleTime: Infinity,
  });

/** The catalog, once loaded (the app renders nothing before that). */
export const useLoadedCatalog = (): Catalog => {
  const { data } = useCatalog();
  if (!data) {
    throw new Error('useLoadedCatalog used before the catalog loaded');
  }
  return data;
};

/**
 * Health states, refreshed as often as the server checks. When the status
 * reports a newer config revision, the catalog is refetched: an edited
 * config shows up without a reload of the page.
 */
export const useStatus = () => {
  const catalog = useCatalog();
  const interval =
    (catalog.data?.probe.intervalSeconds ?? DEFAULT_INTERVAL_SECONDS) * 1000;
  const status = useQuery<Status>({
    queryKey: ['status'],
    queryFn: ({ signal }) => fetchStatus(signal),
    refetchInterval: interval,
    refetchIntervalInBackground: false,
  });
  const revision = status.data?.config.revision;
  const { refetch } = catalog;
  const current = catalog.data?.revision;
  useEffect(() => {
    if (revision && current && revision !== current) {
      void refetch();
    }
  }, [revision, current, refetch]);
  return status;
};

export const useResolution = (query: string) =>
  useQuery({
    queryKey: ['resolve', query],
    queryFn: ({ signal }) => fetchResolution(query, signal),
    enabled: query.trim().length > 0,
    retry: false,
    staleTime: 30_000,
  });
