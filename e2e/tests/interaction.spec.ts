import { expect, test } from '@playwright/test';
import { backgroundLuminance, settled, shoot, watch } from './helpers';

test('the omnibar opens with Ctrl+K and /, searches and navigates', async ({
  page,
}) => {
  const problems = await watch(page);
  await page.goto('/');
  await settled(page);
  await page.keyboard.press('ControlOrMeta+k');
  const input = page.getByRole('textbox', {
    name: 'Search or check an address',
  });
  await expect(input).toBeFocused();
  await input.fill('nuget');
  await expect(page.getByRole('option', { name: /^NuGet/ }).first()).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/ecosystems\/nuget$/);
  await expect(page.getByRole('heading', { level: 1, name: 'NuGet' })).toBeVisible();
  // Let the closing transition finish before opening it again.
  await expect(input).toBeHidden();

  await page.keyboard.press('/');
  await expect(input).toBeFocused();
  await input.fill('ghcr.io/org/app:1.2');
  await expect(page.locator('.dashi-omni-resolve')).toContainText('Container registry');
  await page.keyboard.press('Escape');
  await expect(input).toBeHidden();
  expect(problems).toEqual([]);
});

test('keyboard users can skip to content and reach the navigation', async ({
  page,
}) => {
  await page.goto('/');
  await settled(page);
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused();
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Domains' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/domains$/);
});

test('overlays are themed in dark mode', async ({ page }, info) => {
  const problems = await watch(page);
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.goto('/ecosystems/npm');
  await settled(page);
  expect(await backgroundLuminance(page, 'body')).toBeLessThan(0.05);

  // Omnibar.
  await page.keyboard.press('ControlOrMeta+k');
  await page.getByRole('textbox', { name: 'Search or check an address' }).fill('np');
  await expect(page.locator('.bp6-omnibar')).toBeVisible();
  expect(await backgroundLuminance(page, '.bp6-omnibar')).toBeLessThan(0.05);
  await shoot(page, info, 'dark-omnibar');
  await page.keyboard.press('Escape');

  // Toast.
  await page.getByRole('button', { name: 'Copy registry.npmjs.org' }).click();
  const toast = page.locator('.bp6-toast');
  await expect(toast).toBeVisible();
  // An intent toast keeps its colour in both themes; it must still sit
  // under the dark class (portals are attached to <body>).
  expect(
    await toast.evaluate(element => element.closest('.bp6-dark') !== null),
  ).toBe(true);
  expect(await backgroundLuminance(page, '.bp6-toast')).toBeLessThan(0.3);
  await shoot(page, info, 'dark-toast');

  // Popover: the navigation menu at phone width.
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Menu' }).click();
  const menu = page.locator('.bp6-popover .bp6-menu');
  await expect(menu).toBeVisible();
  expect(await backgroundLuminance(page, '.bp6-popover .bp6-menu')).toBeLessThan(0.05);
  await shoot(page, info, 'dark-menu');
  expect(problems).toEqual([]);
});

test('the theme toggle is remembered across visits', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/');
  await settled(page);
  await page.getByRole('button', { name: 'Use the dark theme' }).click();
  await expect(page.locator('body')).toHaveClass(/bp6-dark/);
  await page.reload();
  await settled(page);
  await expect(page.locator('body')).toHaveClass(/bp6-dark/);
  await expect(page.getByRole('button', { name: 'Use the light theme' })).toBeVisible();
});

test('the CSP is strict and lists only the probe origins', async ({
  request,
}) => {
  const response = await request.get('/');
  const policy = response.headers()['content-security-policy'] ?? '';
  expect(policy).toContain("default-src 'self'");
  expect(policy).toContain("script-src 'self'");
  expect(policy).toContain("frame-ancestors 'none'");
  expect(policy).not.toContain('unsafe');
  const catalog = (await (await request.get('/api/catalog')).json()) as {
    domains: Array<{ probe: string | null }>;
  };
  const origins = [
    ...new Set(
      catalog.domains
        .filter(d => d.probe)
        .map(d => new URL(d.probe ?? '').origin),
    ),
  ].sort();
  const connect = /connect-src ([^;]+)/.exec(policy)?.[1]?.split(' ') ?? [];
  expect(connect[0]).toBe("'self'");
  expect(connect.slice(1).sort()).toEqual(origins);
});
