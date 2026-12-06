import { defineConfig, devices } from '@playwright/test';

// Runs against a running Dashi (the container image, usually):
//   DASHI_URL=http://127.0.0.1:8080 npx playwright test
export default defineConfig({
  testDir: 'tests',
  timeout: 60_000,
  fullyParallel: true,
  workers: 4,
  reporter: [['list']],
  use: {
    baseURL: process.env.DASHI_URL ?? 'http://127.0.0.1:5070',
    ignoreHTTPSErrors: false,
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
  ],
});
