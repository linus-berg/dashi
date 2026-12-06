import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// The API server (dotnet run --project Dashi.Api) listens on 5070.
const api = process.env.DASHI_API ?? 'http://127.0.0.1:5070';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': api,
      '/ca': api,
      '/icons': api,
      '/health': api,
    },
  },
  build: {
    outDir: 'dist',
    assetsDir: 'assets',
    // Never inline assets as data: URIs: fonts would then violate the
    // Content-Security-Policy's font-src 'self'.
    assetsInlineLimit: 0,
    sourcemap: false,
    chunkSizeWarningLimit: 1500,
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['src/test/setup.ts'],
    css: false,
  },
});
