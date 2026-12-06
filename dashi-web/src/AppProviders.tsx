import { BlueprintProvider } from '@blueprintjs/core';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { BrowserRouter, MemoryRouter } from 'react-router';
import { MachineCheckProvider } from './lib/machineCheck';
import { ThemeProvider } from './lib/theme';
import { ToastProvider } from './lib/toaster';

export const createQueryClient = () =>
  new QueryClient({
    defaultOptions: {
      queries: { retry: 1, refetchOnWindowFocus: true },
    },
  });

interface Props {
  children: ReactNode;
  client?: QueryClient;
  /** Tests render at a given path without a browser history. */
  initialPath?: string;
}

export const AppProviders = ({ children, client, initialPath }: Props) => {
  const content = (
    <QueryClientProvider client={client ?? createQueryClient()}>
      <BlueprintProvider>
        <ThemeProvider>
          <ToastProvider>
            <MachineCheckProvider>{children}</MachineCheckProvider>
          </ToastProvider>
        </ThemeProvider>
      </BlueprintProvider>
    </QueryClientProvider>
  );
  return initialPath !== undefined ? (
    <MemoryRouter initialEntries={[initialPath]}>{content}</MemoryRouter>
  ) : (
    <BrowserRouter>{content}</BrowserRouter>
  );
};
