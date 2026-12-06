import { expect, type Page, type TestInfo } from '@playwright/test';
import { mkdirSync } from 'node:fs';

export const VIEWPORTS = {
  desktop: { width: 1366, height: 900 },
  phone: { width: 390, height: 844 },
} as const;

/**
 * Records everything that would mean the page isn't self-contained: console
 * errors, uncaught exceptions, CSP violations, and requests to anything but
 * Dashi itself (other than the "check my machine" probes, which are allowed
 * per test).
 */
export async function watch(page: Page, allowedOrigins: string[] = []) {
  const problems: string[] = [];
  const base = new URL(process.env.DASHI_URL ?? 'http://127.0.0.1:5070');
  await page.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', event => {
      console.error(
        `CSP violation: ${event.violatedDirective} blocked ${event.blockedURI}`,
      );
    });
  });
  page.on('console', message => {
    if (message.type() !== 'error') {
      return;
    }
    // "Check my machine" requests the probe URLs on purpose; the browser
    // logs every one that answers 4xx (a registry's 401) or fails. Pages
    // can't silence that, and it is no error of Dashi's.
    const source = message.location().url;
    if (
      source &&
      message.text().startsWith('Failed to load resource') &&
      allowedOrigins.includes(new URL(source).origin)
    ) {
      return;
    }
    problems.push(`console: ${message.text()}`);
  });
  page.on('pageerror', error => {
    problems.push(`page error: ${error.message}`);
  });
  page.on('request', request => {
    const url = new URL(request.url());
    if (url.protocol === 'data:' || url.protocol === 'blob:') {
      return;
    }
    if (url.origin !== base.origin && !allowedOrigins.includes(url.origin)) {
      problems.push(`external request: ${request.url()}`);
    }
  });
  return problems;
}

export async function shoot(page: Page, info: TestInfo, name: string) {
  mkdirSync('screenshots', { recursive: true });
  await page.screenshot({
    path: `screenshots/${info.project.name}-${name}.png`,
    fullPage: true,
    animations: 'disabled',
  });
}

/** The page has rendered (catalog loaded, fonts in). */
export async function settled(page: Page) {
  await expect(page.locator('.dashi-header')).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  await page.waitForLoadState('networkidle');
}

/** Relative luminance of an element's background, 0 (black) to 1 (white). */
export async function backgroundLuminance(page: Page, selector: string) {
  return page.locator(selector).first().evaluate(element => {
    let node: Element | null = element;
    let color = 'rgba(0, 0, 0, 0)';
    while (node) {
      color = getComputedStyle(node).backgroundColor;
      if (!/rgba\(.*,\s*0\)$/.test(color) && color !== 'transparent') {
        break;
      }
      node = node.parentElement;
    }
    const [r, g, b] = (color.match(/[\d.]+/g) ?? ['0', '0', '0'])
      .slice(0, 3)
      .map(Number)
      .map(v => v / 255)
      .map(v => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
    return 0.2126 * (r ?? 0) + 0.7152 * (g ?? 0) + 0.0722 * (b ?? 0);
  });
}
